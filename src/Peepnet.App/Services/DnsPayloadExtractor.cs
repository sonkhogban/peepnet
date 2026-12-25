using System.Net;
using PacketDotNet;

namespace Peepnet.App;

/// <summary>
/// Извлекает полезную нагрузку из сырого кадра захвата: UDP-сообщения DNS
/// и TCP-сегменты исходящих HTTPS-соединений (для имени сайта из SNI).
/// Сначала используется штатный разбор PacketDotNet, а при неудаче —
/// собственный разбор заголовков канального и сетевого уровней. Это
/// страхует от случаев, когда PacketDotNet не разбирает конкретный формат
/// канала (например, Linux SLL).
/// </summary>
public static class DnsPayloadExtractor
{
    private const int DnsPort = 53;
    private const int TlsPort = 443;
    private const int UdpHeaderLength = 8;
    private const int TcpHeaderLength = 20;
    private const int EthernetHeaderLength = 14;
    private const int LinuxSllHeaderLength = 16;
    private const int LinuxSll2HeaderLength = 20;
    private const int NullHeaderLength = 4;
    private const int Ipv6HeaderLength = 40;
    private const byte UdpProtocol = 17;
    private const byte TcpProtocol = 6;

    /// <summary>TCP-сегмент исходящего HTTPS: адрес назначения и данные.</summary>
    public sealed record TcpPayload(IPAddress Destination, byte[] Data);

    public static byte[]? TryExtractUdpPayload(LinkLayers linkLayerType, byte[] frame)
    {
        var payload = TryExtractWithPacketDotNet(linkLayerType, frame);
        if (payload is not null)
        {
            return payload;
        }
        var offset = SkipLinkLayerHeader(linkLayerType, frame);
        return offset is null ? null : TryExtractFromIp(frame, offset.Value);
    }

    /// <summary>
    /// Извлекает TCP-данные сегмента, идущего на порт 443. Возвращает адрес
    /// назначения (владельца имени сайта) и данные сегмента; null — не
    /// исходящий HTTPS или кадр не разобран.
    /// </summary>
    public static TcpPayload? TryExtractTcpPayload(LinkLayers linkLayerType, byte[] frame)
    {
        var viaPacketDotNet = TryExtractTcpWithPacketDotNet(linkLayerType, frame);
        if (viaPacketDotNet is not null)
        {
            return viaPacketDotNet;
        }
        var offset = SkipLinkLayerHeader(linkLayerType, frame);
        if (offset is null)
        {
            return null;
        }
        if (offset.Value >= frame.Length)
        {
            return null;
        }
        var version = frame[offset.Value] >> 4;
        return version == 4
            ? TryExtractTcpFromIpv4(frame, offset.Value)
            : version == 6 ? TryExtractTcpFromIpv6(frame, offset.Value) : null;
    }

    private static TcpPayload? TryExtractTcpWithPacketDotNet(LinkLayers linkLayerType, byte[] frame)
    {
        try
        {
            var packet = Packet.ParsePacket(linkLayerType, frame);
            var tcp = packet.Extract<TcpPacket>();
            if (tcp is null || tcp.DestinationPort != TlsPort)
            {
                return null;
            }
            if (tcp.PayloadData is not { Length: > 0 } data)
            {
                return null;
            }
            var ipv4 = packet.Extract<IPv4Packet>();
            if (ipv4 is not null)
            {
                return new TcpPayload(ipv4.DestinationAddress, data);
            }
            var ipv6 = packet.Extract<IPv6Packet>();
            return ipv6 is null ? null : new TcpPayload(ipv6.DestinationAddress, data);
        }
        catch
        {
            return null;
        }
    }

    private static TcpPayload? TryExtractTcpFromIpv4(byte[] frame, int offset)
    {
        var headerLength = (frame[offset] & 0x0F) * 4;
        if (headerLength < 20 || frame[offset + 9] != TcpProtocol)
        {
            return null;
        }
        var totalLength = (frame[offset + 2] << 8) | frame[offset + 3];
        var end = Math.Min(offset + totalLength, frame.Length);
        var destination = new IPAddress(frame[(offset + 16)..(offset + 20)]);
        return TryExtractTcp(frame, offset + headerLength, end, destination);
    }

    private static TcpPayload? TryExtractTcpFromIpv6(byte[] frame, int offset)
    {
        var position = offset + Ipv6HeaderLength;
        var nextHeader = frame[offset + 6];
        while (nextHeader is 0 or 43 or 60)
        {
            if (position + 2 > frame.Length)
            {
                return null;
            }
            nextHeader = frame[position];
            position += (frame[position + 1] + 1) * 8;
        }
        if (nextHeader != TcpProtocol)
        {
            return null;
        }
        var payloadLength = (frame[offset + 4] << 8) | frame[offset + 5];
        var end = Math.Min(offset + Ipv6HeaderLength + payloadLength, frame.Length);
        var destination = new IPAddress(frame[(offset + 24)..(offset + 40)]);
        return TryExtractTcp(frame, position, end, destination);
    }

    private static TcpPayload? TryExtractTcp(byte[] frame, int tcpOffset, int end, IPAddress destination)
    {
        if (tcpOffset + TcpHeaderLength > end)
        {
            return null;
        }
        var destinationPort = (frame[tcpOffset + 2] << 8) | frame[tcpOffset + 3];
        if (destinationPort != TlsPort)
        {
            return null;
        }
        var dataOffset = (frame[tcpOffset + 12] >> 4) * 4;
        var payloadStart = tcpOffset + dataOffset;
        if (dataOffset < 20 || payloadStart >= end)
        {
            return null;
        }
        return new TcpPayload(destination, frame[payloadStart..end]);
    }

    /// <summary>
    /// Извлекает из сырого кадра захвата пакет сетевого уровня (IPv4/IPv6)
    /// для записи в pcap-файл с канальным форматом Raw.
    /// </summary>
    public static byte[]? TryExtractIpPacket(LinkLayers linkLayerType, byte[] frame)
    {
        var offset = SkipLinkLayerHeader(linkLayerType, frame);
        if (offset is null || offset.Value >= frame.Length)
        {
            return null;
        }
        var version = frame[offset.Value] >> 4;
        if (version != 4 && version != 6)
        {
            return null;
        }
        return frame[offset.Value..];
    }

    private static byte[]? TryExtractWithPacketDotNet(LinkLayers linkLayerType, byte[] frame)
    {
        try
        {
            var packet = Packet.ParsePacket(linkLayerType, frame);
            var udp = packet.Extract<UdpPacket>();
            if (udp is null)
            {
                return null;
            }
            return IsDnsPort(udp.SourcePort, udp.DestinationPort) ? udp.PayloadData : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsDnsPort(int sourcePort, int destinationPort)
    {
        return sourcePort == DnsPort || destinationPort == DnsPort;
    }

    private static int? SkipLinkLayerHeader(LinkLayers linkLayerType, byte[] frame)
    {
        switch (linkLayerType)
        {
            case LinkLayers.Ethernet:
                return SkipEthernetHeader(frame);
            case LinkLayers.LinuxSll:
                return LinuxSllHeaderLength;
            case LinkLayers.LinuxSll2:
                return LinuxSll2HeaderLength;
            case LinkLayers.Null:
            case LinkLayers.Loop:
                return NullHeaderLength;
            case LinkLayers.Raw:
            case LinkLayers.RawLegacy:
            case LinkLayers.IPv4:
            case LinkLayers.IPv6:
                return 0;
            default:
                return null;
        }
    }

    private static int? SkipEthernetHeader(byte[] frame)
    {
        var offset = EthernetHeaderLength;
        // Пропускаем VLAN-теги (0x8100, 0x88A8, 0x9100), если они есть.
        while (offset + 4 <= frame.Length)
        {
            var etherType = (frame[offset - 2] << 8) | frame[offset - 1];
            if (etherType != 0x8100 && etherType != 0x88A8 && etherType != 0x9100)
            {
                break;
            }
            offset += 4;
        }
        return offset;
    }

    private static byte[]? TryExtractFromIp(byte[] frame, int offset)
    {
        if (offset >= frame.Length)
        {
            return null;
        }
        var version = frame[offset] >> 4;
        return version == 4 ? TryExtractFromIpv4(frame, offset) : version == 6 ? TryExtractFromIpv6(frame, offset) : null;
    }

    private static byte[]? TryExtractFromIpv4(byte[] frame, int offset)
    {
        var headerLength = (frame[offset] & 0x0F) * 4;
        if (headerLength < 20 || offset + headerLength + UdpHeaderLength > frame.Length)
        {
            return null;
        }
        if (frame[offset + 9] != UdpProtocol)
        {
            return null;
        }
        return TryExtractFromUdp(frame, offset + headerLength);
    }

    private static byte[]? TryExtractFromIpv6(byte[] frame, int offset)
    {
        var position = offset + Ipv6HeaderLength;
        var nextHeader = frame[offset + 6];
        // Пропускаем расширения IPv6, которые идут перед UDP.
        while (nextHeader is 0 or 43 or 60)
        {
            if (position + 2 > frame.Length)
            {
                return null;
            }
            nextHeader = frame[position];
            position += (frame[position + 1] + 1) * 8;
        }
        if (nextHeader != UdpProtocol || position + UdpHeaderLength > frame.Length)
        {
            return null;
        }
        return TryExtractFromUdp(frame, position);
    }

    private static byte[]? TryExtractFromUdp(byte[] frame, int offset)
    {
        if (offset + UdpHeaderLength > frame.Length)
        {
            return null;
        }
        var sourcePort = (frame[offset] << 8) | frame[offset + 1];
        var destinationPort = (frame[offset + 2] << 8) | frame[offset + 3];
        if (!IsDnsPort(sourcePort, destinationPort))
        {
            return null;
        }
        var length = (frame[offset + 4] << 8) | frame[offset + 5];
        var payloadStart = offset + UdpHeaderLength;
        var payloadLength = length > 0 ? Math.Min(length - UdpHeaderLength, frame.Length - payloadStart) : frame.Length - payloadStart;
        if (payloadLength <= 0)
        {
            return null;
        }
        return frame[payloadStart..(payloadStart + payloadLength)];
    }
}
