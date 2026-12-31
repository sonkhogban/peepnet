using System.Net;
using Peepnet.Core;

namespace Peepnet.App;

/// <summary>Конечные точки IP-пакета: протокол, адреса, порты и полная
/// длина пакета на линии (из заголовка IP, не обрезанная снимком).</summary>
public sealed record IpEndpoint(
    ConnectionType Protocol,
    IPAddress Source,
    int SourcePort,
    IPAddress Destination,
    int DestinationPort,
    long TotalBytes);

/// <summary>
/// Разбор заголовков IPv4/IPv6 и портов TCP/UDP из пакета в формате
/// «сырой IP» (без канального заголовка). Разбор ручной, по образцу
/// DnsPayloadExtractor: PacketDotNet для счётчиков не используется.
/// </summary>
public static class IpEndpointReader
{
    private const byte TcpProtocol = 6;
    private const byte UdpProtocol = 17;
    private const byte IcmpProtocol = 1;
    private const int Ipv4HeaderLength = 20;
    private const int Ipv6HeaderLength = 40;

    public static IpEndpoint? TryRead(byte[]? ipPacket)
    {
        if (ipPacket is not { Length: >= 1 })
        {
            return null;
        }
        var version = ipPacket[0] >> 4;
        return version == 4
            ? TryReadIpv4(ipPacket)
            : version == 6 ? TryReadIpv6(ipPacket) : null;
    }

    private static IpEndpoint? TryReadIpv4(byte[] packet)
    {
        if (packet.Length < Ipv4HeaderLength)
        {
            return null;
        }
        var headerLength = (packet[0] & 0x0F) * 4;
        if (headerLength < Ipv4HeaderLength)
        {
            return null;
        }
        var protocol = ProtocolOf(packet[9]);
        if (protocol is null)
        {
            return null;
        }
        var (sourcePort, destinationPort) = PortsOf(packet, headerLength, protocol.Value);
        if (sourcePort < 0)
        {
            return null;
        }
        var totalLength = (packet[2] << 8) | packet[3];
        var totalBytes = totalLength > 0 ? totalLength : packet.Length;
        var source = new IPAddress(packet.AsSpan(12, 4));
        var destination = new IPAddress(packet.AsSpan(16, 4));
        return new IpEndpoint(protocol.Value, source, sourcePort, destination, destinationPort, totalBytes);
    }

    private static IpEndpoint? TryReadIpv6(byte[] packet)
    {
        if (packet.Length < Ipv6HeaderLength)
        {
            return null;
        }
        var position = Ipv6HeaderLength;
        var nextHeader = packet[6];
        while (nextHeader is 0 or 43 or 60)
        {
            if (position + 2 > packet.Length)
            {
                return null;
            }
            nextHeader = packet[position];
            position += (packet[position + 1] + 1) * 8;
        }
        var protocol = ProtocolOf(nextHeader);
        if (protocol is null)
        {
            return null;
        }
        var (sourcePort, destinationPort) = PortsOf(packet, position, protocol.Value);
        if (sourcePort < 0)
        {
            return null;
        }
        var payloadLength = (packet[4] << 8) | packet[5];
        var totalBytes = payloadLength > 0 ? Ipv6HeaderLength + payloadLength : packet.Length;
        var source = new IPAddress(packet.AsSpan(8, 16));
        var destination = new IPAddress(packet.AsSpan(24, 16));
        return new IpEndpoint(protocol.Value, source, sourcePort, destination, destinationPort, totalBytes);
    }

    private static ConnectionType? ProtocolOf(byte protocol)
    {
        return protocol switch
        {
            TcpProtocol => ConnectionType.Tcp,
            UdpProtocol => ConnectionType.Udp,
            IcmpProtocol => ConnectionType.Icmp,
            _ => null
        };
    }

    /// <summary>Порты источника и назначения; для ICMP — нули.
    /// −1 — заголовок транспорта обрезан.</summary>
    private static (int SourcePort, int DestinationPort) PortsOf(byte[] packet, int offset, ConnectionType protocol)
    {
        if (protocol == ConnectionType.Icmp)
        {
            return (0, 0);
        }
        if (offset + 4 > packet.Length)
        {
            return (-1, -1);
        }
        var sourcePort = (packet[offset] << 8) | packet[offset + 1];
        var destinationPort = (packet[offset + 2] << 8) | packet[offset + 3];
        return (sourcePort, destinationPort);
    }
}
