using System.Collections.Concurrent;
using System.Net;

namespace Peepnet.Core;

public sealed class SniffedDnsCache
{
    private readonly ConcurrentDictionary<IPAddress, string> _domains = new();
    private readonly ConcurrentDictionary<IPAddress, string> _sniNames = new();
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
        return TryGetSni(address) ?? TryGetDns(address);
    }

    /// <summary>Точное имя из TLS-рукопожатия; приоритетнее DNS-ответа.</summary>
    public string? TryGetSni(IPAddress address)
    {
        return _sniNames.TryGetValue(address, out var domain) ? domain : null;
    }

    /// <summary>Последнее DNS-имя адреса.</summary>
    public string? TryGetDns(IPAddress address)
    {
        return _domains.TryGetValue(address, out var domain) ? domain : null;
    }

    /// <summary>
    /// Все имена, виденные для адреса, в порядке появления. Один адрес
    /// (общие адреса CDN) может отзываться на несколько имён; точное имя
    /// конкретного HTTPS-соединения даёт SNI, остальные — DNS-угадывание.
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

    /// <summary>Загруженные из прошлых сеансов SNI-имена.</summary>
    public void ImportSni(IEnumerable<KeyValuePair<IPAddress, string>> saved)
    {
        foreach (var pair in saved)
        {
            RememberSni(pair.Key, pair.Value);
        }
    }

    /// <summary>Имя из TLS-рукопожатия: точное имя этого соединения.</summary>
    public void RememberSni(IPAddress address, string domain)
    {
        _sniNames[address] = domain;
        AppendKnownName(address, domain);
    }

    /// <summary>Снимок для сохранения: адрес, имя и признак SNI.</summary>
    public IReadOnlyList<(IPAddress Address, string Domain, bool FromSni)> SnapshotWithSources()
    {
        var result = new List<(IPAddress, string, bool)>();
        foreach (var pair in _domains)
        {
            result.Add((pair.Key, pair.Value, _sniNames.TryGetValue(pair.Key, out var sni) && sni == pair.Value));
        }
        foreach (var pair in _sniNames)
        {
            if (!_domains.ContainsKey(pair.Key))
            {
                result.Add((pair.Key, pair.Value, true));
            }
        }
        return result;
    }

    public IReadOnlyDictionary<IPAddress, string> Snapshot()
    {
        var snapshot = new Dictionary<IPAddress, string>();
        foreach (var pair in _sniNames)
        {
            snapshot[pair.Key] = pair.Value;
        }
        foreach (var pair in _domains)
        {
            snapshot.TryAdd(pair.Key, pair.Value);
        }
        return snapshot;
    }

    private void Remember(IPAddress address, string domain)
    {
        _domains[address] = domain;
        AppendKnownName(address, domain);
    }

    private void AppendKnownName(IPAddress address, string domain)
    {
        _knownNames.AddOrUpdate(
            address,
            _ => new[] { domain },
            (_, existing) => existing.Contains(domain) ? existing : existing.Append(domain).ToArray());
    }
}

