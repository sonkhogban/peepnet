using System.Net;
using System.Net.NetworkInformation;
using Peepnet.Core;

namespace Peepnet.App;

/// <summary>
/// Одна сеть одного интерфейса: адрес сети и длина префикса (маска).
/// </summary>
public sealed record InterfaceNetwork(IPAddress Network, int PrefixLength);

/// <summary>
/// Снимок интерфейса: имя, сети, признак loopback, есть ли шлюз по умолчанию.
/// </summary>
public sealed record InterfaceSnapshot(
    string Name,
    bool IsLoopback,
    IReadOnlyList<InterfaceNetwork> Networks,
    bool HasGateway);

/// <summary>
/// Читает снимок интерфейсов из системы. Вызов может занять десятки миллисекунд —
/// запускать в фоне.
/// </summary>
public static class InterfaceSnapshotReader
{
    public static IReadOnlyList<InterfaceSnapshot> ReadAll()
    {
        try
        {
            var snapshots = new List<InterfaceSnapshot>();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }
                var properties = nic.GetIPProperties();
                var networks = properties.UnicastAddresses
                    .Where(unicast => unicast.Address is not null)
                    .Select(unicast => new InterfaceNetwork(
                        NetworkOf(Normalize(unicast.Address), unicast.PrefixLength),
                        unicast.PrefixLength))
                    .Where(network => network.PrefixLength > 0)
                    .ToList();
                snapshots.Add(new InterfaceSnapshot(
                    nic.Name,
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback,
                    networks,
                    properties.GatewayAddresses.Count > 0));
            }
            return snapshots;
        }
        catch (NetworkInformationException)
        {
            return Array.Empty<InterfaceSnapshot>();
        }
    }

    internal static IPAddress NetworkOf(IPAddress address, int prefixLength)
    {
        if (prefixLength < 0)
        {
            return address;
        }
        var bytes = address.GetAddressBytes();
        var fullBytes = prefixLength / 8;
        var remainderBits = prefixLength % 8;
        for (var index = fullBytes + (remainderBits > 0 ? 1 : 0); index < bytes.Length; index++)
        {
            bytes[index] = 0;
        }
        if (remainderBits > 0 && fullBytes < bytes.Length)
        {
            var mask = (byte)(0xFF << (8 - remainderBits));
            bytes[fullBytes] &= mask;
        }
        return new IPAddress(bytes);
    }

    internal static IPAddress Normalize(IPAddress address)
    {
        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }
}

/// <summary>
/// Определяет интерфейс соединения по снимку интерфейсов: локальный адрес,
/// подсети, loopback, маршрут по умолчанию. Оценка, не гарантия: редкие
/// соединения с особыми маршрутами могут попасть не на свой интерфейс.
/// </summary>
public sealed class ConnectionInterfaceResolver
{
    private IReadOnlyList<InterfaceSnapshot> _snapshot = Array.Empty<InterfaceSnapshot>();
    private string? _defaultRoute;

    /// <summary>Заменяет снимок интерфейсов (обновление в фоне).</summary>
    public void Update(IReadOnlyList<InterfaceSnapshot> snapshot)
    {
        _snapshot = snapshot;
        _defaultRoute = snapshot.FirstOrDefault(item => item.HasGateway && !item.IsLoopback)?.Name;
    }

    /// <summary>Возвращает имя интерфейса соединения или null, если не определён.</summary>
    public string? Resolve(ConnectionRecord record)
    {
        var local = InterfaceSnapshotReader.Normalize(record.LocalAddress);
        if (!record.HasRemote)
        {
            if (IsWildcard(local))
            {
                return null;
            }
            return MatchNetwork(local);
        }
        var byLocal = MatchNetwork(local);
        if (byLocal is not null)
        {
            return byLocal;
        }
        var byRemote = MatchNetwork(InterfaceSnapshotReader.Normalize(record.RemoteAddress));
        if (byRemote is not null)
        {
            return byRemote;
        }
        return _defaultRoute;
    }

    public IReadOnlyList<string> InterfaceNames()
    {
        return _snapshot.Select(item => item.Name).ToList();
    }

    private string? MatchNetwork(IPAddress address)
    {
        foreach (var snapshot in _snapshot)
        {
            foreach (var network in snapshot.Networks)
            {
                if (network.Network.AddressFamily != address.AddressFamily)
                {
                    continue;
                }
                var candidate = InterfaceSnapshotReader.NetworkOf(address, network.PrefixLength);
                if (candidate.Equals(network.Network))
                {
                    return snapshot.Name;
                }
            }
        }
        return null;
    }

    private static bool IsWildcard(IPAddress address)
    {
        return address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any);
    }
}
