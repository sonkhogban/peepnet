using System.Net;
using System.Net.Sockets;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class IpEndpointReaderTests
{
    private static byte[] Ipv4Tcp(byte protocol = 6, int totalLength = 60, byte[]? payload = null)
    {
        var packet = new byte[Math.Max(60, 24 + (payload?.Length ?? 0))];
        packet[0] = 0x45;
        packet[2] = (byte)(totalLength >> 8);
        packet[3] = (byte)(totalLength & 0xFF);
        packet[9] = protocol;
        Buffer.BlockCopy(new byte[] { 10, 0, 0, 1 }, 0, packet, 12, 4);
        Buffer.BlockCopy(new byte[] { 93, 184, 216, 34 }, 0, packet, 16, 4);
        packet[20] = 0x13; packet[21] = 0x89; // 5001
        packet[22] = 0x01; packet[23] = 0xBB; // 443
        if (payload is not null)
        {
            Buffer.BlockCopy(payload, 0, packet, 24, payload.Length);
        }
        return packet;
    }

    [Fact]
    public void Ipv4Tcp_ReadsEndpointsAndFullLength()
    {
        var endpoint = IpEndpointReader.TryRead(Ipv4Tcp(totalLength: 1500, payload: new byte[60]));

        Assert.NotNull(endpoint);
        Assert.Equal(ConnectionType.Tcp, endpoint.Protocol);
        Assert.Equal(IPAddress.Parse("10.0.0.1"), endpoint.Source);
        Assert.Equal(5001, endpoint.SourcePort);
        Assert.Equal(IPAddress.Parse("93.184.216.34"), endpoint.Destination);
        Assert.Equal(443, endpoint.DestinationPort);
        Assert.Equal(1500, endpoint.TotalBytes);
    }

    [Fact]
    public void Ipv4Udp_ReadsUdpPorts()
    {
        var endpoint = IpEndpointReader.TryRead(Ipv4Tcp(protocol: 17));

        Assert.Equal(ConnectionType.Udp, endpoint!.Protocol);
        Assert.Equal(5001, endpoint.SourcePort);
        Assert.Equal(443, endpoint.DestinationPort);
    }

    [Fact]
    public void Ipv4Icmp_HasNoPorts()
    {
        var endpoint = IpEndpointReader.TryRead(Ipv4Tcp(protocol: 1));

        Assert.Equal(ConnectionType.Icmp, endpoint!.Protocol);
        Assert.Equal(0, endpoint.SourcePort);
        Assert.Equal(0, endpoint.DestinationPort);
    }

    [Fact]
    public void Ipv4UnknownProtocol_ReturnsNull()
    {
        Assert.Null(IpEndpointReader.TryRead(Ipv4Tcp(protocol: 47)));
    }

    [Fact]
    public void Ipv4TruncatedTransportHeader_ReturnsNull()
    {
        var packet = new byte[21];
        packet[0] = 0x45;
        packet[9] = 6;

        Assert.Null(IpEndpointReader.TryRead(packet));
    }

    [Fact]
    public void Ipv4ZeroTotalLength_UsesPacketLength()
    {
        var packet = Ipv4Tcp(totalLength: 0);

        Assert.Equal(packet.Length, IpEndpointReader.TryRead(packet)!.TotalBytes);
    }

    [Fact]
    public void Ipv6UdpAfterExtension_ReadsPorts()
    {
        // nextHeader = 0 (hop-by-hop), расширение 8 байт, затем UDP.
        var packet = new byte[40 + 8 + 8];
        packet[0] = 0x60;
        packet[4] = 0x00;
        packet[5] = 0x10; // payload 16
        packet[6] = 0;    // hop-by-hop
        packet[40] = 17;  // за расширением — UDP
        packet[41] = 0;
        packet[48] = 0xE0; packet[49] = 0x9F; // 57599
        packet[50] = 0x00; packet[51] = 0x35; // 53

        var endpoint = IpEndpointReader.TryRead(packet);

        Assert.Equal(ConnectionType.Udp, endpoint!.Protocol);
        Assert.Equal(57503, endpoint.SourcePort);
        Assert.Equal(53, endpoint.DestinationPort);
        Assert.Equal(56, endpoint.TotalBytes);
    }

    [Fact]
    public void Ipv6Tcp_ReadsAddresses()
    {
        var packet = new byte[40 + 20];
        packet[0] = 0x60;
        packet[4] = 0x00;
        packet[5] = 0x14;
        packet[6] = 6;
        packet[40] = 0x13; packet[41] = 0x89;
        packet[42] = 0x01; packet[43] = 0xBB;

        var endpoint = IpEndpointReader.TryRead(packet);

        Assert.Equal(ConnectionType.Tcp, endpoint!.Protocol);
        Assert.Equal(AddressFamily.InterNetworkV6, endpoint.Source.AddressFamily);
        Assert.Equal(5001, endpoint.SourcePort);
        Assert.Equal(443, endpoint.DestinationPort);
    }

    [Fact]
    public void Garbage_ReturnsNull()
    {
        Assert.Null(IpEndpointReader.TryRead(null));
        Assert.Null(IpEndpointReader.TryRead(Array.Empty<byte>()));
        Assert.Null(IpEndpointReader.TryRead(new byte[] { 0x50, 0, 0, 0 }));
    }
}
