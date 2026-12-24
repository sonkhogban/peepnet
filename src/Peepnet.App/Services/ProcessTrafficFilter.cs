using System.Net;
using System.Net.NetworkInformation;
using Peepnet.Core;

namespace Peepnet.App;

/// <summary>
/// Решает, принадлежит ли пакет программе: совпадает ли его локальный конец
/// (адрес и порт) с одним из сокетов программы. Набор сокетов обновляет
/// владелец примерно раз в секунду вместе с таблицей соединений. Заголовки
/// IPv4/IPv6 разбираются вручную — как в DnsPayloadExtractor, без PacketDotNet.
/// </summary>
public sealed class ProcessTrafficFilter
{
    private const byte TcpProtocol = 6;
    private const byte UdpProtocol = 17;
    private const int Ipv6HeaderLength = 40;

    private readonly Func<IPAddress[]> _hostAddresses;
    private Endpoint[] _endpoints = Array.Empty<Endpoint>();
    private HashSet<IPAddress> _hostAddressSet = new();

    public ProcessTrafficFilter(Func<IPAddress[]>? hostAddresses = null)
    {
        _hostAddresses = hostAddresses ?? DefaultHostAddresses;
    }

    /// <summary>Заменяет набор сокетов программы и адреса этого компьютера.</summary>
    public void Update(IEnumerable<ConnectionRecord> records)
    {
        _endpoints = records
            .Select(record => new Endpoint(Normalize(record.LocalAddress), record.LocalPort, record.Type == ConnectionType.Tcp))
            .ToArray();
        _hostAddressSet = _hostAddresses().Select(Normalize).ToHashSet();
    }

    /// <summary>Проверяет пакет сетевого уровня (IPv4/IPv6) на принадлежность программе.</summary>
    public bool Matches(byte[] ipPacket)
    {
        if (ipPacket.Length == 0)
        {
            return false;
        }
        var transport = ParseTransport(ipPacket);
        if (transport is null)
        {
            return false;
        }
        var (isTcp, source, destination, sourcePort, destinationPort) = transport.Value;
        foreach (var endpoint in _endpoints)
        {
            if (endpoint.IsTcp != isTcp)
            {
                continue;
            }
            if (IsLocalEnd(endpoint, source, sourcePort) || IsLocalEnd(endpoint, destination, destinationPort))
            {
                return true;
            }
        }
        return false;
    }

    private bool IsLocalEnd(Endpoint endpoint, IPAddress packetAddress, int packetPort)
    {
        if (endpoint.Port != packetPort)
        {
            return false;
        }
        var address = Normalize(packetAddress);
        if (IsWildcard(endpoint.Address))
        {
            return _hostAddressSet.Contains(address);
        }
        return endpoint.Address.Equals(address);
    }

    private static (bool IsTcp, IPAddress Source, IPAddress Destination, int SourcePort, int DestinationPort)? ParseTransport(byte[] packet)
    {
        var version = packet[0] >> 4;
        return version == 4 ? ParseIpv4(packet) : version == 6 ? ParseIpv6(packet) : null;
    }

    private static (bool, IPAddress, IPAddress, int, int)? ParseIpv4(byte[] packet)
    {
        var headerLength = (packet[0] & 0x0F) * 4;
        if (headerLength < 20 || packet.Length < headerLength + 4)
        {
            return null;
        }
        var protocol = packet[9];
        if (protocol is not (TcpProtocol or UdpProtocol))
        {
            return null;
        }
        var source = new IPAddress(packet[12..16]);
        var destination = new IPAddress(packet[16..20]);
        return ReadPorts(packet, headerLength, protocol == TcpProtocol, source, destination);
    }

    private static (bool, IPAddress, IPAddress, int, int)? ParseIpv6(byte[] packet)
    {
        if (packet.Length < Ipv6HeaderLength + 4)
        {
            return null;
        }
        var nextHeader = packet[6];
        var position = Ipv6HeaderLength;
        while (nextHeader is 0 or 43 or 60)
        {
            if (position + 2 > packet.Length)
            {
                return null;
            }
            nextHeader = packet[position];
            position += (packet[position + 1] + 1) * 8;
        }
        if (nextHeader is not (TcpProtocol or UdpProtocol) || position + 4 > packet.Length)
        {
            return null;
        }
        var source = new IPAddress(packet[8..24]);
        var destination = new IPAddress(packet[24..40]);
        return ReadPorts(packet, position, nextHeader == TcpProtocol, source, destination);
    }

    private static (bool, IPAddress, IPAddress, int, int)? ReadPorts(
        byte[] packet, int offset, bool isTcp, IPAddress source, IPAddress destination)
    {
        if (offset + 4 > packet.Length)
        {
            return null;
        }
        var sourcePort = (packet[offset] << 8) | packet[offset + 1];
        var destinationPort = (packet[offset + 2] << 8) | packet[offset + 3];
        return (isTcp, source, destination, sourcePort, destinationPort);
    }

    private static bool IsWildcard(IPAddress address)
    {
        return address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any);
    }

    private static IPAddress Normalize(IPAddress address)
    {
        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }

    private static IPAddress[] DefaultHostAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .SelectMany(network => network.GetIPProperties().UnicastAddresses)
                .Select(unicast => unicast.Address)
                .ToArray();
        }
        catch (NetworkInformationException)
        {
            return Array.Empty<IPAddress>();
        }
    }

    private sealed record Endpoint(IPAddress Address, int Port, bool IsTcp);
}
