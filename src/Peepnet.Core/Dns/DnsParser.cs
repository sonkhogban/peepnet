using System.Net;
using System.Text;

namespace Peepnet.Core;

public readonly record struct DnsAnswer(IPAddress Address, string Domain);

public static class DnsParser
{
    private const int TypeA = 1;
    private const int TypeCname = 5;
    private const int TypeAaaa = 28;
    private const int MaxJumps = 64;
    private const int MaxCnameHops = 16;

    public static IReadOnlyList<DnsAnswer> ParseAnswers(ReadOnlySpan<byte> message)
    {
        if (message.Length < 12)
        {
            return Array.Empty<DnsAnswer>();
        }
        var questionCount = ReadUInt16(message, 4);
        var answerCount = ReadUInt16(message, 6);
        if (answerCount == 0)
        {
            return Array.Empty<DnsAnswer>();
        }
        var offset = 12;
        var questions = new List<string>();
        for (var i = 0; i < questionCount; i++)
        {
            if (!TryReadName(message, offset, out var question, out var questionEnd)
                || message.Length < questionEnd + 4)
            {
                return Array.Empty<DnsAnswer>();
            }
            questions.Add(Normalize(question));
            offset = questionEnd + 4;
        }
        var cnames = new List<(string Alias, string Target)>();
        var addresses = new List<(string Owner, IPAddress Address)>();
        for (var i = 0; i < answerCount; i++)
        {
            if (!TryReadName(message, offset, out var owner, out var nameEnd)
                || message.Length < nameEnd + 10)
            {
                break;
            }
            var type = ReadUInt16(message, nameEnd);
            var dataLength = ReadUInt16(message, nameEnd + 8);
            var dataStart = nameEnd + 10;
            if (message.Length < dataStart + dataLength)
            {
                break;
            }
            if (type == TypeCname
                && TryReadName(message, dataStart, out var target, out _))
            {
                cnames.Add((Normalize(owner), Normalize(target)));
            }
            else if (type == TypeA && dataLength == 4)
            {
                addresses.Add((Normalize(owner), new IPAddress(message.Slice(dataStart, 4))));
            }
            else if (type == TypeAaaa && dataLength == 16)
            {
                addresses.Add((Normalize(owner), new IPAddress(message.Slice(dataStart, 16))));
            }
            offset = dataStart + dataLength;
        }
        return BuildAnswers(questions, cnames, addresses);
    }

    private static IReadOnlyList<DnsAnswer> BuildAnswers(
        List<string> questions,
        List<(string Alias, string Target)> cnames,
        List<(string Owner, IPAddress Address)> addresses)
    {
        if (addresses.Count == 0)
        {
            return Array.Empty<DnsAnswer>();
        }
        var reverse = new Dictionary<string, string>(cnames.Count, StringComparer.Ordinal);
        foreach (var (alias, target) in cnames)
        {
            reverse[target] = alias;
        }
        var answers = new List<DnsAnswer>(addresses.Count);
        foreach (var (owner, address) in addresses)
        {
            var root = ResolveRoot(questions, reverse, owner);
            if (root.Length > 0)
            {
                answers.Add(new DnsAnswer(address, root));
            }
        }
        return answers;
    }

    private static string ResolveRoot(
        List<string> questions,
        Dictionary<string, string> reverse,
        string owner)
    {
        var current = owner;
        for (var hop = 0; hop < MaxCnameHops; hop++)
        {
            if (questions.Contains(current))
            {
                return current;
            }
            if (!reverse.TryGetValue(current, out var alias))
            {
                return current;
            }
            current = alias;
        }
        return current;
    }

    private static string Normalize(string domain)
    {
        return domain.TrimEnd('.').ToLowerInvariant();
    }

    private static bool TryReadName(
        ReadOnlySpan<byte> message,
        int offset,
        out string name,
        out int end)
    {
        name = string.Empty;
        end = offset;
        var labels = new List<string>();
        var jumps = 0;
        var followedPointer = false;
        var current = offset;
        while (true)
        {
            if (current >= message.Length)
            {
                return false;
            }
            var length = message[current];
            if (length == 0)
            {
                current++;
                break;
            }
            if ((length & 0xC0) == 0xC0)
            {
                if (current + 1 >= message.Length)
                {
                    return false;
                }
                if (!followedPointer)
                {
                    end = current + 2;
                    followedPointer = true;
                }
                current = ((length & 0x3F) << 8) | message[current + 1];
                jumps++;
                if (jumps > MaxJumps)
                {
                    return false;
                }
                continue;
            }
            if (current + 1 + length > message.Length)
            {
                return false;
            }
            labels.Add(Encoding.UTF8.GetString(message.Slice(current + 1, length)));
            current += 1 + length;
        }
        if (!followedPointer)
        {
            end = current;
        }
        name = string.Join(".", labels);
        return true;
    }

    private static int ReadUInt16(ReadOnlySpan<byte> data, int offset)
    {
        return (data[offset] << 8) | data[offset + 1];
    }
}
