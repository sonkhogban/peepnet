using System.Net;
using Peepnet.Core;

namespace Peepnet.App;

/// <summary>
/// Строки таблицы для контейнеров. Потоки читаются из таблицы conntrack
/// (netlink, запасной путь — файл /proc/net/nf_conntrack);
/// контейнерной стороной считается адрес из подсети интерфейса
/// docker0 или br-* (мосты Docker). Имя контейнера даёт Docker API;
/// строки помечаются «Docker: имя», имени нет — «Docker: ?».
/// </summary>
public sealed class ContainerFlowSource
{
    private readonly ConntrackTable _table;
    private IReadOnlyList<InterfaceSnapshot> _interfaces = Array.Empty<InterfaceSnapshot>();
    private IReadOnlyDictionary<IPAddress, string> _names = new Dictionary<IPAddress, string>();

    public ContainerFlowSource(
        IProcFileSystem fileSystem,
        string procRoot = "/proc",
        ConntrackNetlinkReader? netlink = null)
    {
        _table = new ConntrackTable(fileSystem, procRoot, netlink);
    }

    public bool IsConntrackAvailable => _table.IsAvailable;

    public ConntrackTransport Transport => _table.Transport;

    /// <summary>Причина, по которой таблица conntrack недоступна. null — таблица доступна.</summary>
    public string? UnavailabilityReason => _table.UnavailabilityReason;

    /// <summary>Заменяет снимок интерфейсов (обновление в фоне).</summary>
    public void UpdateInterfaces(IReadOnlyList<InterfaceSnapshot> snapshot)
    {
        _interfaces = snapshot;
    }

    /// <summary>Заменяет карту «адрес контейнера → имя» (обновление в фоне).</summary>
    public void UpdateNames(IReadOnlyDictionary<IPAddress, string> names)
    {
        _names = names;
    }

    public IReadOnlyList<ConnectionRecord> Scan()
    {
        var records = new List<ConnectionRecord>();
        foreach (var flow in _table.Read())
        {
            if (ToRecord(flow) is { } record)
            {
                records.Add(record);
            }
        }
        return records;
    }

    private ConnectionRecord? ToRecord(ConntrackFlow flow)
    {
        if (ContainerSide(flow.OrigSource) is { } source)
        {
            return ToRecord(flow, flow.OrigSource, flow.OrigSourcePort, flow.OrigDestination, flow.OrigDestinationPort, source);
        }
        if (ContainerSide(flow.OrigDestination) is { } destination)
        {
            return ToRecord(flow, flow.OrigDestination, flow.OrigDestinationPort, flow.OrigSource, flow.OrigSourcePort, destination);
        }
        if (ContainerSide(flow.ReplySource) is { } replySource)
        {
            return ToRecord(flow, flow.ReplySource, flow.ReplySourcePort, flow.ReplyDestination, flow.ReplyDestinationPort, replySource);
        }
        if (ContainerSide(flow.ReplyDestination) is { } replyDestination)
        {
            return ToRecord(flow, flow.ReplyDestination, flow.ReplyDestinationPort, flow.ReplySource, flow.ReplySourcePort, replyDestination);
        }
        return null;
    }

    private ConnectionRecord ToRecord(
        ConntrackFlow flow,
        IPAddress localAddress,
        int localPort,
        IPAddress remoteAddress,
        int remotePort,
        IPAddress containerAddress)
    {
        var processName = _names.TryGetValue(containerAddress, out var name)
            ? $"Docker: {name}"
            : "Docker: ?";
        return new ConnectionRecord(
            0,
            processName,
            string.Empty,
            flow.Type,
            localAddress,
            localPort,
            remoteAddress,
            remotePort,
            flow.State,
            0,
            FlowKey(flow));
    }

    private static string FlowKey(ConntrackFlow flow)
    {
        return string.Join('|',
            flow.Type,
            $"{flow.OrigSource}:{flow.OrigSourcePort}>{flow.OrigDestination}:{flow.OrigDestinationPort}",
            $"{flow.ReplySource}:{flow.ReplySourcePort}>{flow.ReplyDestination}:{flow.ReplyDestinationPort}");
    }

    private IPAddress? ContainerSide(IPAddress address)
    {
        var normalized = InterfaceSnapshotReader.Normalize(address);
        foreach (var snapshot in _interfaces)
        {
            if (!IsBridgeName(snapshot.Name))
            {
                continue;
            }
            foreach (var network in snapshot.Networks)
            {
                if (network.Network.AddressFamily != normalized.AddressFamily)
                {
                    continue;
                }
                var candidate = InterfaceSnapshotReader.NetworkOf(normalized, network.PrefixLength);
                if (candidate.Equals(network.Network))
                {
                    return normalized;
                }
            }
        }
        return null;
    }

    private static bool IsBridgeName(string name)
    {
        return name.StartsWith("docker", StringComparison.Ordinal)
            || name.StartsWith("br-", StringComparison.Ordinal);
    }
}
