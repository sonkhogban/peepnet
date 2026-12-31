using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class RecordingTrafficCounterTests
{
    private static readonly IPAddress Local = IPAddress.Parse("10.0.0.1");
    private static readonly IPAddress Remote = IPAddress.Parse("93.184.216.34");

    private static IpEndpoint TcpFlow(IPAddress source, int sourcePort, IPAddress destination, int destinationPort, long bytes)
    {
        return new IpEndpoint(ConnectionType.Tcp, source, sourcePort, destination, destinationPort, bytes);
    }

    [Fact]
    public void OutgoingPackets_CountedAsSent()
    {
        var counter = new RecordingTrafficCounter();

        counter.Add(TcpFlow(Local, 5001, Remote, 443, 1000));
        counter.Add(TcpFlow(Local, 5001, Remote, 443, 500));

        var snapshot = counter.Snapshot();
        var traffic = snapshot.Lookup(ConnectionType.Tcp, Remote, 443, localPort: 5001);

        Assert.NotNull(traffic);
        Assert.Equal(1500, traffic.Value.Sent);
        Assert.Equal(0, traffic.Value.Received);
    }

    [Fact]
    public void IncomingPackets_CountedAsReceived()
    {
        var counter = new RecordingTrafficCounter();

        counter.Add(TcpFlow(Remote, 443, Local, 5001, 300));

        var traffic = counter.Snapshot().Lookup(ConnectionType.Tcp, Remote, 443, localPort: 5001);

        Assert.NotNull(traffic);
        Assert.Equal(0, traffic.Value.Sent);
        Assert.Equal(300, traffic.Value.Received);
    }

    [Fact]
    public void UnknownLocalPort_GetsAggregateSum()
    {
        var counter = new RecordingTrafficCounter();

        counter.Add(TcpFlow(Local, 5001, Remote, 443, 100));
        counter.Add(TcpFlow(Local, 5002, Remote, 443, 200));

        var traffic = counter.Snapshot().Lookup(ConnectionType.Tcp, Remote, 443, localPort: null);

        Assert.NotNull(traffic);
        Assert.Equal(300, traffic.Value.Sent);
    }

    [Fact]
    public void SameRemoteDifferentLocalPorts_ExactValuesPerPort()
    {
        var counter = new RecordingTrafficCounter();

        counter.Add(TcpFlow(Local, 5001, Remote, 443, 100));
        counter.Add(TcpFlow(Local, 5002, Remote, 443, 200));

        var snapshot = counter.Snapshot();

        Assert.Equal(100, snapshot.Lookup(ConnectionType.Tcp, Remote, 443, 5001)!.Value.Sent);
        Assert.Equal(200, snapshot.Lookup(ConnectionType.Tcp, Remote, 443, 5002)!.Value.Sent);
    }

    [Fact]
    public void KnownLocalPortWithoutTraffic_ReturnsNull()
    {
        var counter = new RecordingTrafficCounter();

        counter.Add(TcpFlow(Local, 5001, Remote, 443, 100));

        Assert.Null(counter.Snapshot().Lookup(ConnectionType.Tcp, Remote, 443, 6000));
    }

    [Fact]
    public void Icmp_CountedByAddressWithoutPorts()
    {
        var counter = new RecordingTrafficCounter();

        counter.Add(new IpEndpoint(ConnectionType.Icmp, Local, 0, Remote, 0, 64));

        var traffic = counter.Snapshot().Lookup(ConnectionType.Icmp, Remote, 0, localPort: null);

        Assert.NotNull(traffic);
        Assert.Equal(64, traffic.Value.Sent);
    }

    [Fact]
    public void MappedIpv6Remote_MatchesPlainIpv4Lookup()
    {
        var counter = new RecordingTrafficCounter();
        var mapped = IPAddress.Parse("::ffff:93.184.216.34");

        counter.Add(TcpFlow(Local, 5001, mapped, 443, 100));

        var traffic = counter.Snapshot().Lookup(ConnectionType.Tcp, Remote, 443, localPort: 5001);

        Assert.NotNull(traffic);
        Assert.Equal(100, traffic.Value.Sent);
    }

    [Fact]
    public void Reset_ClearsFlows()
    {
        var counter = new RecordingTrafficCounter();
        counter.Add(TcpFlow(Local, 5001, Remote, 443, 100));

        counter.Reset();

        Assert.Null(counter.Snapshot().Lookup(ConnectionType.Tcp, Remote, 443, localPort: null));
    }
}
