using System.Net;
using System.Text;
using PacketDotNet;
using Peepnet.App;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class DnsPayloadExtractorTests
{
    private const ushort DnsPort = 53;
    private const ushort ClientPort = 40000;

    [Fact]
    public void LinuxSllFrame_WithProtocol_ExtractsDnsPayload()
    {
        var frame = WrapLinuxSll(Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort), protocol: 0x0800);

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.LinuxSll, frame);

        Assert.NotNull(payload);
        Assert.Equal(DnsResponse(), payload);
    }

    [Fact]
    public void LinuxSllFrame_WithoutProtocol_StillExtractsDnsPayload()
    {
        // PacketDotNet не разбивает такой кадр (протокол в SLL-заголовке не заполнен),
        // но наш запасной разбор обязан справиться.
        var frame = WrapLinuxSll(Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort), protocol: 0);

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.LinuxSll, frame);

        Assert.NotNull(payload);
        Assert.Equal(DnsResponse(), payload);
    }

    [Fact]
    public void LinuxSll2Frame_ExtractsDnsPayload()
    {
        var frame = WrapLinuxSll2(Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort));

        var payload = DnsPayloadExtractor.TryExtractUdpPayload((LinkLayers)276, frame);

        Assert.NotNull(payload);
        Assert.Equal(DnsResponse(), payload);
    }

    [Fact]
    public void EthernetFrame_ExtractsDnsPayload()
    {
        var frame = WrapEthernet(Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort));

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.Ethernet, frame);

        Assert.NotNull(payload);
        Assert.Equal(DnsResponse(), payload);
    }

    [Fact]
    public void EthernetFrame_WithVlanTag_ExtractsDnsPayload()
    {
        var frame = WrapEthernetVlan(Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort));

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.Ethernet, frame);

        Assert.NotNull(payload);
        Assert.Equal(DnsResponse(), payload);
    }

    [Fact]
    public void NullLoopbackFrame_ExtractsDnsPayload()
    {
        var frame = WrapNull(Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort));

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.Null, frame);

        Assert.NotNull(payload);
        Assert.Equal(DnsResponse(), payload);
    }

    [Fact]
    public void RawIpFrame_ExtractsDnsPayload()
    {
        var frame = Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort);

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.Raw, frame);

        Assert.NotNull(payload);
        Assert.Equal(DnsResponse(), payload);
    }

    [Fact]
    public void Ipv6OverLinuxSll_ExtractsDnsPayload()
    {
        var frame = WrapLinuxSll(Ipv6Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort), protocol: 0x86DD);

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.LinuxSll, frame);

        Assert.NotNull(payload);
        Assert.Equal(DnsResponse(), payload);
    }

    [Fact]
    public void Ipv6WithExtensionHeaders_ExtractsDnsPayload()
    {
        var ip = Ipv6Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort, withHopByHop: true);
        var frame = WrapEthernet(ip);

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.Ethernet, frame);

        Assert.NotNull(payload);
        Assert.Equal(DnsResponse(), payload);
    }

    [Fact]
    public void UdpNotOnPort53_ReturnsNull()
    {
        var frame = WrapEthernet(Ipv4Udp(DnsResponse(), srcPort: 1234, dstPort: ClientPort));

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.Ethernet, frame);

        Assert.Null(payload);
    }

    [Fact]
    public void TcpPacket_ReturnsNull()
    {
        var frame = WrapEthernet(Ipv4TcpSyn(srcPort: ClientPort, dstPort: DnsPort));

        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.Ethernet, frame);

        Assert.Null(payload);
    }

    [Fact]
    public void GarbageFrame_ReturnsNull()
    {
        Assert.Null(DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.Ethernet, new byte[] { 1, 2, 3 }));
        Assert.Null(DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.LinuxSll, Array.Empty<byte>()));
    }

    [Fact]
    public void FullChain_ExtractedPayloadFillsDnsCache()
    {
        var cache = new SniffedDnsCache();
        var frame = WrapLinuxSll(Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort), protocol: 0);
        var payload = DnsPayloadExtractor.TryExtractUdpPayload(LinkLayers.LinuxSll, frame);

        Assert.NotNull(payload);
        cache.OnMessage(payload!);

        Assert.Equal("example.com", cache.TryGet(IPAddress.Parse("142.250.185.78")));
    }

    [Fact]
    public void TryExtractIpPacket_EthernetFrame_ReturnsIpBytes()
    {
        var ip = Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort);
        var frame = WrapEthernet(ip);

        var extracted = DnsPayloadExtractor.TryExtractIpPacket(LinkLayers.Ethernet, frame);

        Assert.NotNull(extracted);
        Assert.Equal(ip, extracted);
    }

    [Fact]
    public void TryExtractIpPacket_EthernetFrameWithVlan_ReturnsIpBytes()
    {
        var ip = Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort);
        var frame = WrapEthernetVlan(ip);

        var extracted = DnsPayloadExtractor.TryExtractIpPacket(LinkLayers.Ethernet, frame);

        Assert.NotNull(extracted);
        Assert.Equal(ip, extracted);
    }

    [Fact]
    public void TryExtractIpPacket_LinuxSllFrame_ReturnsIpBytes()
    {
        var ip = Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort);
        var frame = WrapLinuxSll(ip, protocol: 0x0800);

        var extracted = DnsPayloadExtractor.TryExtractIpPacket(LinkLayers.LinuxSll, frame);

        Assert.NotNull(extracted);
        Assert.Equal(ip, extracted);
    }

    [Fact]
    public void TryExtractIpPacket_RawFrame_ReturnsSameBytes()
    {
        var ip = Ipv6Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort);

        var extracted = DnsPayloadExtractor.TryExtractIpPacket(LinkLayers.Raw, ip);

        Assert.NotNull(extracted);
        Assert.Equal(ip, extracted);
    }

    [Fact]
    public void TryExtractIpPacket_NonIpEthernetFrame_ReturnsNull()
    {
        // ARP-подобный кадр: ethertype 0x0806, поле версии IP не 4/6.
        var frame = new byte[14 + 8];
        frame[12] = 0x08;
        frame[13] = 0x06;
        frame[14] = 0x00;
        frame[15] = 0x01;

        Assert.Null(DnsPayloadExtractor.TryExtractIpPacket(LinkLayers.Ethernet, frame));
    }

    [Fact]
    public void TryExtractIpPacket_UnknownLinkLayer_ReturnsNull()
    {
        Assert.Null(DnsPayloadExtractor.TryExtractIpPacket((LinkLayers)999, new byte[] { 0x45, 0x00 }));
    }

    [Fact]
    public void TryExtractIpPacket_EmptyFrame_ReturnsNull()
    {
        Assert.Null(DnsPayloadExtractor.TryExtractIpPacket(LinkLayers.LinuxSll, Array.Empty<byte>()));
    }

    private static byte[] ClientHelloBytes()
    {
        return new byte[]
        {
            0x16, 0x03, 0x03, 0x00, 0x2F,
            0x01, 0x00, 0x00, 0x2B,
            0x03, 0x03,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00,
            0x00, 0x02, 0x13, 0x01,
            0x01, 0x00,
            0x00, 0x0C,
            0x00, 0x00, 0x00, 0x0A, 0x00, 0x08, 0x00, 0x00, 0x06, 0x65, 0x78, 0x61, 0x6D
        };
    }

    [Fact]
    public void TryExtractTcpPayload_EthernetHttps_ReturnsDestinationAndData()
    {
        var payload = ClientHelloBytes();
        var frame = WrapEthernet(Ipv4Tcp(payload, srcPort: ClientPort, dstPort: 443));

        var segment = DnsPayloadExtractor.TryExtractTcpPayload(LinkLayers.Ethernet, frame);

        Assert.NotNull(segment);
        Assert.Equal(IPAddress.Parse("8.8.8.8"), segment!.Destination);
        Assert.Equal(payload, segment.Data);
    }

    [Fact]
    public void TryExtractTcpPayload_OtherDestinationPort_Null()
    {
        var frame = WrapEthernet(Ipv4Tcp(ClientHelloBytes(), srcPort: ClientPort, dstPort: 80));

        Assert.Null(DnsPayloadExtractor.TryExtractTcpPayload(LinkLayers.Ethernet, frame));
    }

    [Fact]
    public void TryExtractTcpPayload_IncomingHttps_Null()
    {
        var frame = WrapEthernet(Ipv4Tcp(ClientHelloBytes(), srcPort: 443, dstPort: ClientPort));

        Assert.Null(DnsPayloadExtractor.TryExtractTcpPayload(LinkLayers.Ethernet, frame));
    }

    [Fact]
    public void TryExtractTcpPayload_WithTcpOptions_DataStillExtracted()
    {
        // 24 байта заголовка TCP (5 слов + 4 байта опций)
        var payload = ClientHelloBytes();
        var frame = WrapEthernet(Ipv4Tcp(payload, srcPort: ClientPort, dstPort: 443, dataOffsetWords: 6));

        var segment = DnsPayloadExtractor.TryExtractTcpPayload(LinkLayers.Ethernet, frame);

        Assert.NotNull(segment);
        Assert.Equal(payload, segment!.Data);
    }

    [Fact]
    public void TryExtractTcpPayload_NoTcpData_Null()
    {
        var frame = WrapEthernet(Ipv4Tcp(Array.Empty<byte>(), srcPort: ClientPort, dstPort: 443));

        Assert.Null(DnsPayloadExtractor.TryExtractTcpPayload(LinkLayers.Ethernet, frame));
    }

    [Fact]
    public void TryExtractTcpPayload_UdpPacket_Null()
    {
        var frame = WrapEthernet(Ipv4Udp(DnsResponse(), srcPort: DnsPort, dstPort: ClientPort));

        Assert.Null(DnsPayloadExtractor.TryExtractTcpPayload(LinkLayers.Ethernet, frame));
    }

    [Fact]
    public void TryExtractTcpPayload_Ipv6Https_ReturnsDestinationAndData()
    {
        var payload = ClientHelloBytes();
        var frame = WrapEthernet(Ipv6Tcp(payload, srcPort: ClientPort, dstPort: 443));

        var segment = DnsPayloadExtractor.TryExtractTcpPayload(LinkLayers.Ethernet, frame);

        Assert.NotNull(segment);
        Assert.Equal(IPAddress.IPv6Loopback, segment!.Destination);
        Assert.Equal(payload, segment.Data);
    }

    private static byte[] DnsResponse()
    {
        var message = new List<byte>
        {
            0x12, 0x34, 0x81, 0x80,
            0x00, 0x01, 0x00, 0x01,
            0x00, 0x00, 0x00, 0x00
        };
        WriteName(message, "example.com");
        message.AddRange(new byte[] { 0x00, 0x01, 0x00, 0x01 });
        message.AddRange(new byte[] { 0xC0, 0x0C }); // сжатое имя
        message.AddRange(new byte[] { 0x00, 0x01 }); // A
        message.AddRange(new byte[] { 0x00, 0x01 }); // IN
        message.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x3C }); // TTL
        message.AddRange(new byte[] { 0x00, 0x04 }); // длина
        message.AddRange(new byte[] { 142, 250, 185, 78 });
        return message.ToArray();
    }

    private static void WriteName(List<byte> message, string name)
    {
        foreach (var label in name.Split('.'))
        {
            message.Add((byte)label.Length);
            message.AddRange(Encoding.ASCII.GetBytes(label));
        }
        message.Add(0);
    }

    private static byte[] Ipv4Udp(byte[] payload, ushort srcPort, ushort dstPort)
    {
        var udp = BuildUdp(payload, srcPort, dstPort);
        var totalLength = (ushort)(20 + udp.Length);
        var header = new List<byte>
        {
            0x45, 0x00,
            (byte)(totalLength >> 8), (byte)totalLength,
            0x00, 0x01, 0x00, 0x00, 0x40, 0x11, 0x00, 0x00,
            8, 8, 8, 8,
            10, 0, 0, 5
        };
        header.AddRange(udp);
        return header.ToArray();
    }

    private static byte[] Ipv6Udp(byte[] payload, ushort srcPort, ushort dstPort, bool withHopByHop = false)
    {
        var udp = BuildUdp(payload, srcPort, dstPort);
        var nextHeader = withHopByHop ? (byte)0 : (byte)17;
        var body = new List<byte>();
        if (withHopByHop)
        {
            // hop-by-hop: nextHeader=UDP(17), длина расширения = 8 байт (0 + 1)
            body.AddRange(new byte[] { 17, 0, 0, 0, 0, 0, 0, 0 });
        }
        body.AddRange(udp);
        var payloadLength = (ushort)body.Count;
        var header = new List<byte>
        {
            0x60, 0x00, 0x00, 0x00,
            (byte)(payloadLength >> 8), (byte)payloadLength,
            nextHeader, 0x40
        };
        header.AddRange(new byte[32]); // адреса отправителя и получателя
        header.AddRange(body);
        return header.ToArray();
    }

    private static byte[] BuildUdp(byte[] payload, ushort srcPort, ushort dstPort)
    {
        var length = (ushort)(8 + payload.Length);
        var udp = new List<byte>
        {
            (byte)(srcPort >> 8), (byte)srcPort,
            (byte)(dstPort >> 8), (byte)dstPort,
            (byte)(length >> 8), (byte)length,
            0x00, 0x00
        };
        udp.AddRange(payload);
        return udp.ToArray();
    }

    private static byte[] Ipv4TcpSyn(ushort srcPort, ushort dstPort)
    {
        var totalLength = (ushort)(20 + 20);
        return new List<byte>
        {
            0x45, 0x00,
            (byte)(totalLength >> 8), (byte)totalLength,
            0x00, 0x01, 0x00, 0x00, 0x40, 0x06, 0x00, 0x00,
            10, 0, 0, 5,
            8, 8, 8, 8,
            (byte)(srcPort >> 8), (byte)srcPort,
            (byte)(dstPort >> 8), (byte)dstPort,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x50, 0x02, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00
        }.ToArray();
    }

    private static byte[] Ipv4Tcp(byte[] payload, ushort srcPort, ushort dstPort, int dataOffsetWords = 5)
    {
        var optionsLength = (dataOffsetWords - 5) * 4;
        var tcpLength = dataOffsetWords * 4 + payload.Length;
        var totalLength = (ushort)(20 + tcpLength);
        var packet = new List<byte>
        {
            0x45, 0x00,
            (byte)(totalLength >> 8), (byte)totalLength,
            0x00, 0x01, 0x00, 0x00, 0x40, 0x06, 0x00, 0x00,
            10, 0, 0, 5,
            8, 8, 8, 8
        };
        packet.AddRange(BuildTcp(payload, srcPort, dstPort, dataOffsetWords, optionsLength));
        return packet.ToArray();
    }

    private static byte[] Ipv6Tcp(byte[] payload, ushort srcPort, ushort dstPort)
    {
        var tcp = BuildTcp(payload, srcPort, dstPort, dataOffsetWords: 5, optionsLength: 0);
        var header = new List<byte>
        {
            0x60, 0x00, 0x00, 0x00,
            (byte)(tcp.Count >> 8), (byte)tcp.Count,
            6, 0x40
        };
        // адрес отправителя — нули, получателя — ::1
        header.AddRange(new byte[16]);
        header.AddRange(new byte[15]);
        header.Add(0x01);
        header.AddRange(tcp);
        return header.ToArray();
    }

    private static List<byte> BuildTcp(byte[] payload, ushort srcPort, ushort dstPort, int dataOffsetWords, int optionsLength)
    {
        var tcp = new List<byte>
        {
            (byte)(srcPort >> 8), (byte)srcPort,
            (byte)(dstPort >> 8), (byte)dstPort,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            (byte)(dataOffsetWords << 4), 0x18, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00
        };
        tcp.AddRange(new byte[optionsLength]);
        tcp.AddRange(payload);
        return tcp;
    }

    private static byte[] WrapEthernet(byte[] ip)
    {
        var frame = new byte[14 + ip.Length];
        frame[12] = 0x08;
        frame[13] = 0x00;
        ip.CopyTo(frame, 14);
        return frame;
    }

    private static byte[] WrapEthernetVlan(byte[] ip)
    {
        var frame = new byte[18 + ip.Length];
        frame[12] = 0x81;
        frame[13] = 0x00;
        frame[14] = 0x00;
        frame[15] = 0x64;
        frame[16] = 0x08;
        frame[17] = 0x00;
        ip.CopyTo(frame, 18);
        return frame;
    }

    private static byte[] WrapLinuxSll(byte[] ip, ushort protocol)
    {
        var frame = new byte[16 + ip.Length];
        frame[0] = 0; frame[1] = 0;
        frame[14] = (byte)(protocol >> 8);
        frame[15] = (byte)protocol;
        ip.CopyTo(frame, 16);
        return frame;
    }

    private static byte[] WrapLinuxSll2(byte[] ip)
    {
        var frame = new byte[20 + ip.Length];
        frame[0] = 0x08; frame[1] = 0x00; // protocol = ETH_P_IP
        ip.CopyTo(frame, 20);
        return frame;
    }

    private static byte[] WrapNull(byte[] ip)
    {
        var frame = new byte[4 + ip.Length];
        frame[0] = 2; // AF_INET
        ip.CopyTo(frame, 4);
        return frame;
    }
}
