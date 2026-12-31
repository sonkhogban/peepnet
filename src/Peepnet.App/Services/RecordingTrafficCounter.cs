using System.Collections.Concurrent;
using System.Net;
using Peepnet.Core;

namespace Peepnet.App;

/// <summary>
/// Счётчик байт по соединениям за текущую запись дампа. Ключ — поток
/// «источник:порт → адрес:порт»; направление для строки соединения
/// определяется по удалённому концу: пакеты к удалённому — отправленные,
/// пакеты от удалённого — полученные. Заполняется из потока записи,
/// несколько устройств захвата пишут одновременно.
/// </summary>
public sealed class RecordingTrafficCounter
{
    private const int MaxFlows = 16384;

    private readonly ConcurrentDictionary<TrafficFlow, long> _flows = new();

    private readonly record struct TrafficFlow(
        ConnectionType Protocol,
        IPAddress Source,
        int SourcePort,
        IPAddress Destination,
        int DestinationPort);

    public void Reset()
    {
        _flows.Clear();
    }

    /// <summary>Учитывает пакет. Новые направления сверх лимита не
    /// считаются — защита от разрастания словаря при шторме сканов.</summary>
    public void Add(IpEndpoint endpoint)
    {
        var flow = new TrafficFlow(
            endpoint.Protocol,
            AddressNormalize.WithoutMapping(endpoint.Source),
            endpoint.SourcePort,
            AddressNormalize.WithoutMapping(endpoint.Destination),
            endpoint.DestinationPort);
        if (_flows.Count >= MaxFlows && !_flows.ContainsKey(flow))
        {
            return;
        }
        _flows.AddOrUpdate(flow, endpoint.TotalBytes, (_, bytes) => bytes + endpoint.TotalBytes);
    }

    public TrafficSnapshot Snapshot()
    {
        var aggregate = new Dictionary<TrafficSnapshot.RemoteKey, TrafficAmount>();
        var exact = new Dictionary<TrafficSnapshot.ExactKey, TrafficAmount>();
        foreach (var pair in _flows)
        {
            var flow = pair.Key;
            var bytes = pair.Value;
            Add(aggregate, new TrafficSnapshot.RemoteKey(flow.Protocol, flow.Destination, flow.DestinationPort), bytes, sent: true);
            Add(aggregate, new TrafficSnapshot.RemoteKey(flow.Protocol, flow.Source, flow.SourcePort), bytes, sent: false);
            Add(exact, new TrafficSnapshot.ExactKey(flow.Protocol, flow.Destination, flow.DestinationPort, flow.SourcePort), bytes, sent: true);
            Add(exact, new TrafficSnapshot.ExactKey(flow.Protocol, flow.Source, flow.SourcePort, flow.DestinationPort), bytes, sent: false);
        }
        return new TrafficSnapshot(aggregate, exact);
    }

    private static void Add<TKey>(Dictionary<TKey, TrafficAmount> map, TKey key, long bytes, bool sent)
        where TKey : notnull
    {
        if (map.TryGetValue(key, out var amount))
        {
            map[key] = sent
                ? amount with { Sent = amount.Sent + bytes }
                : amount with { Received = amount.Received + bytes };
        }
        else
        {
            map[key] = sent ? new TrafficAmount(bytes, 0) : new TrafficAmount(0, bytes);
        }
    }
}

/// <summary>Отправлено и получено байт по одному ключу.</summary>
public readonly record struct TrafficAmount(long Sent, long Received);

/// <summary>
/// Снимок счётчиков байт за запись. Строке с известным локальным портом
/// matching идёт по точному ключу; строкам с неизвестным локальным портом
/// (eBPF, контейнеры) — общая сумма по удалённому концу.
/// </summary>
public sealed class TrafficSnapshot
{
    private readonly Dictionary<RemoteKey, TrafficAmount> _aggregate;
    private readonly Dictionary<ExactKey, TrafficAmount> _exact;

    internal TrafficSnapshot(Dictionary<RemoteKey, TrafficAmount> aggregate, Dictionary<ExactKey, TrafficAmount> exact)
    {
        _aggregate = aggregate;
        _exact = exact;
    }

    internal readonly record struct RemoteKey(ConnectionType Protocol, IPAddress Remote, int RemotePort);

    internal readonly record struct ExactKey(ConnectionType Protocol, IPAddress Remote, int RemotePort, int LocalPort);

    public TrafficAmount? Lookup(ConnectionType protocol, IPAddress remote, int remotePort, int? localPort)
    {
        var address = AddressNormalize.WithoutMapping(remote);
        if (localPort is > 0)
        {
            if (_exact.TryGetValue(new ExactKey(protocol, address, remotePort, localPort.Value), out var exactAmount))
            {
                return exactAmount;
            }
            return null;
        }
        return _aggregate.TryGetValue(new RemoteKey(protocol, address, remotePort), out var amount)
            ? amount
            : null;
    }
}
