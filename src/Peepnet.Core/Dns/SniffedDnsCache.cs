using System.Collections.Concurrent;
using System.Net;

namespace Peepnet.Core;

public sealed class SniffedDnsCache
{
    private readonly ConcurrentDictionary<IPAddress, string> _domains = new();
    private readonly ConcurrentDictionary<IPAddress, string[]> _knownNames = new();

    public int Count => _domains.Count;

    public int OnMessage(ReadOnlySpan<byte> message)
    {
        var stored = 0;
        foreach (var answer in DnsParser.ParseAnswers(message))
        {
            Remember(answer.Address, answer.Domain);
            stored++;
        }
        return stored;
    }

    public string? TryGet(IPAddress address)
    {
        return _domains.TryGetValue(address, out var domain) ? domain : null;
    }

    /// <summary>
    /// Все имена, виденные для адреса, в порядке появления. Один адрес
    /// (общие адреса CDN) может отзываться на несколько имён; точное имя
    /// конкретного соединения по адресу определить нельзя.
    /// </summary>
    public IReadOnlyList<string> TryGetAll(IPAddress address)
    {
        return _knownNames.TryGetValue(address, out var names) ? names : Array.Empty<string>();
    }

    public void Import(IEnumerable<KeyValuePair<IPAddress, string>> saved)
    {
        foreach (var pair in saved)
        {
            Remember(pair.Key, pair.Value);
        }
    }

    public IReadOnlyDictionary<IPAddress, string> Snapshot()
    {
        return new Dictionary<IPAddress, string>(_domains);
    }

    private void Remember(IPAddress address, string domain)
    {
        _domains[address] = domain;
        _knownNames.AddOrUpdate(
            address,
            _ => new[] { domain },
            (_, existing) => existing.Contains(domain) ? existing : existing.Append(domain).ToArray());
    }
}
