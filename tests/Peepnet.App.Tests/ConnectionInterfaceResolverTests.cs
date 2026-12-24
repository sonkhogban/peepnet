using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class ConnectionInterfaceResolverTests
{
    private static InterfaceSnapshot Snapshot(
        string name,
        bool hasGateway = false,
        params (string Address, int Prefix)[] networks)
    {
        return new InterfaceSnapshot(
            name,
            name == "lo",
            networks.Select(network => new InterfaceNetwork(
                InterfaceSnapshotReader.NetworkOf(IPAddress.Parse(network.Address), network.Prefix),
                network.Prefix)).ToList(),
            hasGateway);
    }

    private static ConnectionRecord Record(
        string local, string remote = "0.0.0.0", int remotePort = 0, ConnectionType type = ConnectionType.Tcp)
    {
        return new ConnectionRecord(
            42, "firefox", "/usr/bin/firefox", type,
            IPAddress.Parse(local), 1111, IPAddress.Parse(remote), remotePort,
            type == ConnectionType.Tcp ? TcpState.Established : null, 7);
    }

    private readonly ConnectionInterfaceResolver _resolver = new();

    public ConnectionInterfaceResolverTests()
    {
        _resolver.Update(new[]
        {
            Snapshot("lo", networks: new[] { ("127.0.0.1", 8), ("::1", 128) }),
            Snapshot("eth0", hasGateway: true, networks: ("10.0.2.15", 24)),
            Snapshot("docker0", networks: ("172.17.0.1", 16))
        });
    }

    [Fact]
    public void Resolve_LocalAddressOnInterface()
    {
        Assert.Equal("eth0", _resolver.Resolve(Record("10.0.2.15", "93.184.216.34", 443)));
    }

    [Fact]
    public void Resolve_LoopbackConnection()
    {
        Assert.Equal("lo", _resolver.Resolve(Record("127.0.0.1", "127.0.0.1", 5353)));
        Assert.Equal("lo", _resolver.Resolve(Record("127.0.5.5", "127.0.0.1", 5353)));
    }

    [Fact]
    public void Resolve_RemoteInDockerSubnet()
    {
        Assert.Equal("docker0", _resolver.Resolve(Record("172.17.0.1", "172.17.0.5", 80)));
    }

    [Fact]
    public void Resolve_ExternalRemote_UsesDefaultRoute()
    {
        Assert.Equal("eth0", _resolver.Resolve(Record("0.0.0.0", "93.184.216.34", 443)));
    }

    [Fact]
    public void Resolve_NoDefaultRoute_ReturnsNull()
    {
        _resolver.Update(new[] { Snapshot("eth0", networks: ("10.0.2.15", 24)) });

        Assert.Null(_resolver.Resolve(Record("0.0.0.0", "93.184.216.34", 443)));
    }

    [Fact]
    public void Resolve_WildcardListener_ReturnsNull()
    {
        Assert.Null(_resolver.Resolve(Record("0.0.0.0")));
        Assert.Null(_resolver.Resolve(Record("::")));
    }

    [Fact]
    public void Resolve_SpecificListener()
    {
        Assert.Equal("lo", _resolver.Resolve(Record("127.0.0.1")));
        Assert.Equal("eth0", _resolver.Resolve(Record("10.0.2.15")));
    }

    [Fact]
    public void Resolve_Ipv6Loopback()
    {
        Assert.Equal("lo", _resolver.Resolve(Record("::1", "::1", 53)));
    }

    [Fact]
    public void Resolve_Ipv4MappedLocal()
    {
        var record = new ConnectionRecord(
            42, "firefox", "/usr/bin/firefox", ConnectionType.Tcp,
            IPAddress.Parse("::ffff:10.0.2.15"), 1111, IPAddress.Parse("93.184.216.34"), 443,
            TcpState.Established, 7);

        Assert.Equal("eth0", _resolver.Resolve(record));
    }

    [Fact]
    public void Update_ChangesDefaultRoute()
    {
        _resolver.Update(new[]
        {
            Snapshot("lo", networks: ("127.0.0.1", 8)),
            Snapshot("tun0", hasGateway: true, networks: ("10.8.0.2", 24))
        });

        Assert.Equal("tun0", _resolver.Resolve(Record("0.0.0.0", "93.184.216.34", 443)));
    }
}
