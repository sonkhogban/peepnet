using System.Net;
using Peepnet.App;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public class LocalDnsFilterTests
{
    private static ConnectionRecord Tcp(string remote, int remotePort) =>
        new(
            42,
            "firefox",
            "/usr/bin/firefox",
            ConnectionType.Tcp,
            IPAddress.Parse("10.0.2.15"),
            1111,
            IPAddress.Parse(remote),
            remotePort,
            TcpState.Established,
            7);

    private static ConnectionRecord Udp(int pid, string remote, int remotePort) =>
        new(
            pid,
            "Peepnet.App",
            string.Empty,
            ConnectionType.Udp,
            IPAddress.Parse("127.0.0.1"),
            40000,
            IPAddress.Parse(remote),
            remotePort,
            null,
            555);

    [Theory]
    [InlineData("127.0.0.53")]
    [InlineData("127.0.0.54")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void IsLocalDns_LoopbackPort53_True(string remote)
    {
        Assert.True(LocalDnsFilter.IsLocalDns(Tcp(remote, 53)));
    }

    [Theory]
    [InlineData("192.168.100.1")]
    [InlineData("8.8.8.8")]
    [InlineData("fe80::1")]
    public void IsLocalDns_NonLoopback_False(string remote)
    {
        Assert.False(LocalDnsFilter.IsLocalDns(Tcp(remote, 53)));
    }

    [Fact]
    public void IsLocalDns_LoopbackOtherPort_False()
    {
        Assert.False(LocalDnsFilter.IsLocalDns(Tcp("127.0.0.53", 8080)));
    }

    [Fact]
    public void IsLocalDns_IcmpWithoutPort_False()
    {
        var record = new ConnectionRecord(
            42,
            "ping",
            "/usr/bin/ping",
            ConnectionType.Icmp,
            IPAddress.Parse("10.0.2.15"),
            0,
            IPAddress.Parse("1.2.3.4"),
            0,
            null,
            9);

        Assert.False(LocalDnsFilter.IsLocalDns(record));
    }

    [Fact]
    public void IsOwnDns_OwnPid_True()
    {
        Assert.True(LocalDnsFilter.IsOwnDns(Udp(Environment.ProcessId, "127.0.0.53", 53), Environment.ProcessId));
    }

    [Fact]
    public void IsOwnDns_OwnPid_NonLoopbackResolver_True()
    {
        Assert.True(LocalDnsFilter.IsOwnDns(Udp(Environment.ProcessId, "192.168.100.1", 53), Environment.ProcessId));
    }

    [Fact]
    public void IsOwnDns_OtherPid_False()
    {
        Assert.False(LocalDnsFilter.IsOwnDns(Udp(999, "127.0.0.53", 53), Environment.ProcessId));
    }

    [Fact]
    public void IsOwnDns_OwnPidNotDns_False()
    {
        Assert.False(LocalDnsFilter.IsOwnDns(Udp(Environment.ProcessId, "93.184.216.34", 443), Environment.ProcessId));
    }
}
