using System.Collections.Concurrent;
using System.Net;

namespace Peepnet.Core;

public sealed class SniffedDnsCache
{
    private readonly ConcurrentDictionary<IPAddress, string> _domains = new();

    public int Count => _domains.Count;

    public int OnMessage(ReadOnlySpan<byte> message)
    {
        var stored = 0;
        foreach (var answer in DnsParser.ParseAnswers(message))
        {
            _domains[answer.Address] = answer.Domain;
            stored++;
        }
        return stored;
    }

    public string? TryGet(IPAddress address)
    {
        return _domains.TryGetValue(address, out var domain) ? domain : null;
    }

    public void Import(IEnumerable<KeyValuePair<IPAddress, string>> saved)
    {
        foreach (var pair in saved)
        {
            _domains[pair.Key] = pair.Value;
        }
    }

    public IReadOnlyDictionary<IPAddress, string> Snapshot()
    {
        return new Dictionary<IPAddress, string>(_domains);
    }
}
