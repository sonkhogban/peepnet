using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class ProcessTrafficFilterTests
{
    private static readonly IPAddress Host = IPAddress.Parse("192.168.1.5");
    private static readonly IPAddress Remote = IPAddress.Parse("93.184.216.34");

    private static ConnectionRecord Socket(
        ConnectionType type, IPAddress localAddress, int localPort, int pid = 42)
    {
        return new ConnectionRecord(
            pid, "firefox", "/usr/bin/firefox", type,
            localAddress, localPort, Remote, 443,
            type == ConnectionType.Tcp ? TcpState.Established : null, 7);
    }

    private static ProcessTrafficFilter Filter(params ConnectionRecord[] sockets)
    {
        var filter = new ProcessTrafficFilter(() => new[] { Host, IPAddress.Loopback });
        filter.Update(sockets);
        return filter;
    }

    private static void WritePorts(byte[] packet, int offset, int sourcePort, int destinationPort)
    {
        packet[offset] = (byte)(sourcePort >> 8);
        packet[offset + 1] = (byte)sourcePort;
        packet[offset + 2] = (byte)(destinationPort >> 8);
        packet[offset + 3] = (byte)destinationPort;
    }

    private static byte[] Ipv4Tcp(
        IPAddress source, int sourcePort, IPAddress destination, int destinationPort, byte protocol = 6)
    {
        var packet = new byte[24];
        packet[0] = 0x45;
        packet[9] = protocol;
        source.GetAddressBytes().CopyTo(packet, 12);
        destination.GetAddressBytes().CopyTo(packet, 16);
        WritePorts(packet, 20, sourcePort, destinationPort);
        return packet;
    }

    private static byte[] Ipv4Udp(IPAddress source, int sourcePort, IPAddress destination, int destinationPort)
    {
        return Ipv4Tcp(source, sourcePort, destination, destinationPort, protocol: 17);
    }

    private static byte[] Ipv4Icmp(IPAddress source, IPAddress destination)
    {
        var packet = new byte[28];
        packet[0] = 0x45;
        packet[9] = 1;
        source.GetAddressBytes().CopyTo(packet, 12);
        destination.GetAddressBytes().CopyTo(packet, 16);
        return packet;
    }

    private static byte[] Ipv6Tcp(IPAddress source, int sourcePort, IPAddress destination, int destinationPort)
    {
        var packet = new byte[44];
        packet[0] = 0x60;
        packet[6] = 6;
        source.GetAddressBytes().CopyTo(packet, 8);
        destination.GetAddressBytes().CopyTo(packet, 24);
        WritePorts(packet, 40, sourcePort, destinationPort);
        return packet;
    }

    [Fact]
    public void Matches_PacketToProcessSocket()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, Host, 5555));

        var packet = Ipv4Tcp(Remote, 443, Host, 5555);

        Assert.True(filter.Matches(packet));
    }

    [Fact]
    public void Matches_PacketFromProcessSocket()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, Host, 5555));

        var packet = Ipv4Tcp(Host, 5555, Remote, 443);

        Assert.True(filter.Matches(packet));
    }

    [Fact]
    public void DoesNotMatch_OtherProcessTraffic()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, Host, 5555));

        var packet = Ipv4Tcp(Host, 7777, Remote, 443);

        Assert.False(filter.Matches(packet));
    }

    [Fact]
    public void DoesNotMatch_PortOnRemoteSideOnly()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, IPAddress.Loopback, 1111));

        var packet = Ipv4Tcp(IPAddress.Loopback, 5555, Remote, 1111);

        Assert.False(filter.Matches(packet));
    }

    [Fact]
    public void DoesNotMatch_OtherProtocol()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, Host, 5555));

        var packet = Ipv4Tcp(Host, 5555, Remote, 443, protocol: 1);

        Assert.False(filter.Matches(packet));
    }

    [Fact]
    public void Matches_UdpSocket_OnlyUdpPackets()
    {
        var filter = Filter(Socket(ConnectionType.Udp, Host, 5353));

        Assert.True(filter.Matches(Ipv4Udp(Host, 5353, Remote, 53)));
        Assert.False(filter.Matches(Ipv4Tcp(Host, 5353, Remote, 53)));
    }

    [Fact]
    public void Matches_IcmpSocket_IcmpPacketOnHostAddress()
    {
        var filter = Filter(Socket(ConnectionType.Icmp, IPAddress.Any, 0));

        Assert.True(filter.Matches(Ipv4Icmp(Host, Remote)));
        Assert.True(filter.Matches(Ipv4Icmp(Remote, Host)));
    }

    [Fact]
    public void DoesNotMatch_IcmpSocket_TcpPackets()
    {
        var filter = Filter(Socket(ConnectionType.Icmp, IPAddress.Any, 0));

        Assert.False(filter.Matches(Ipv4Tcp(Host, 5555, Remote, 443)));
        Assert.False(filter.Matches(Ipv4Tcp(Remote, 443, Host, 5555)));
    }

    [Fact]
    public void DoesNotMatch_IcmpSocket_IcmpOfOtherAddress()
    {
        var other = IPAddress.Parse("10.0.0.1");
        var filter = Filter(Socket(ConnectionType.Icmp, Host, 0));

        Assert.False(filter.Matches(Ipv4Icmp(other, Remote)));
        Assert.True(filter.Matches(Ipv4Icmp(Host, Remote)));
    }

    [Fact]
    public void DoesNotMatch_IcmpSocket_IcmpWithoutHostAddress()
    {
        var filter = Filter(Socket(ConnectionType.Icmp, IPAddress.Any, 0));

        Assert.False(filter.Matches(Ipv4Icmp(Remote, IPAddress.Parse("1.1.1.1"))));
    }

    [Fact]
    public void Matches_WildcardListener_OnHostAddress()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, IPAddress.Any, 80, pid: 42));

        Assert.True(filter.Matches(Ipv4Tcp(Remote, 40000, Host, 80)));
        Assert.True(filter.Matches(Ipv4Tcp(Host, 80, Remote, 40000)));
    }

    [Fact]
    public void DoesNotMatch_WildcardListener_TrafficOfOtherProgram()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, IPAddress.Any, 80, pid: 42));

        var otherProgramCallsRemoteHttp = Ipv4Tcp(Host, 40000, Remote, 80);

        Assert.False(filter.Matches(otherProgramCallsRemoteHttp));
    }

    [Fact]
    public void Matches_Ipv6Socket()
    {
        var local = IPAddress.Parse("2001:db8::1");
        var remote = IPAddress.Parse("2001:db8::2");
        var filter = Filter(Socket(ConnectionType.Tcp, local, 5555));

        Assert.True(filter.Matches(Ipv6Tcp(remote, 443, local, 5555)));
        Assert.False(filter.Matches(Ipv6Tcp(local, 6666, remote, 4433)));
    }

    [Fact]
    public void Update_ReplacesSocketSet()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, Host, 5555));
        Assert.True(filter.Matches(Ipv4Tcp(Remote, 443, Host, 5555)));

        filter.Update(new[] { Socket(ConnectionType.Tcp, Host, 9999) });

        Assert.False(filter.Matches(Ipv4Tcp(Remote, 443, Host, 5555)));
        Assert.True(filter.Matches(Ipv4Tcp(Remote, 443, Host, 9999)));
    }

    [Fact]
    public void Matches_GarbageInput_ReturnsFalse()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, Host, 5555));

        Assert.False(filter.Matches(Array.Empty<byte>()));
        Assert.False(filter.Matches(new byte[] { 0x45 }));
    }

    [Fact]
    public void Matches_TruncatedTransport_ReturnsFalse()
    {
        var filter = Filter(Socket(ConnectionType.Tcp, Host, 5555));

        var packet = new byte[22];
        packet[0] = 0x45;
        packet[9] = 6;
        Host.GetAddressBytes().CopyTo(packet, 12);
        Remote.GetAddressBytes().CopyTo(packet, 16);

        Assert.False(filter.Matches(packet));
    }
}
