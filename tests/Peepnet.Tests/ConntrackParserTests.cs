using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class ConntrackParserTests
{
    [Fact]
    public void ParseLine_Ipv4TcpEstablished()
    {
        var line = "ipv4 2 tcp 6 90 ESTABLISHED src=172.17.0.3 dst=140.82.121.4 sport=45124 dport=443 "
            + "src=140.82.121.4 dst=172.17.0.3 sport=443 dport=45124 [ASSURED] mark=0 use=2";

        var flow = ConntrackParser.ParseLine(line);

        Assert.NotNull(flow);
        Assert.Equal(ConnectionType.Tcp, flow!.Type);
        Assert.Equal(IPAddress.Parse("172.17.0.3"), flow.OrigSource);
        Assert.Equal(45124, flow.OrigSourcePort);
        Assert.Equal(IPAddress.Parse("140.82.121.4"), flow.OrigDestination);
        Assert.Equal(443, flow.OrigDestinationPort);
        Assert.Equal(IPAddress.Parse("140.82.121.4"), flow.ReplySource);
        Assert.Equal(443, flow.ReplySourcePort);
        Assert.Equal(IPAddress.Parse("172.17.0.3"), flow.ReplyDestination);
        Assert.Equal(45124, flow.ReplyDestinationPort);
        Assert.Equal(TcpState.Established, flow.State);
    }

    [Fact]
    public void ParseLine_Ipv4UdpWithoutState()
    {
        var line = "ipv4 2 udp 17 30 src=172.17.0.2 dst=1.1.1.1 sport=36789 dport=53 "
            + "src=1.1.1.1 dst=172.17.0.2 sport=53 dport=36789 [ASSURED] mark=0 use=1";

        var flow = ConntrackParser.ParseLine(line);

        Assert.NotNull(flow);
        Assert.Equal(ConnectionType.Udp, flow!.Type);
        Assert.Null(flow.State);
        Assert.Equal(IPAddress.Parse("1.1.1.1"), flow.OrigDestination);
        Assert.Equal(53, flow.OrigDestinationPort);
    }

    [Fact]
    public void ParseLine_Ipv6Addresses()
    {
        var line = "ipv6 2 tcp 6 60 TIME_WAIT src=fd00:dead:beef::2 dst=2606:4700:4700::1111 sport=51514 dport=443 "
            + "src=2606:4700:4700::1111 dst=fd00:dead:beef::2 sport=443 dport=51514 mark=0 use=1";

        var flow = ConntrackParser.ParseLine(line);

        Assert.NotNull(flow);
        Assert.Equal(IPAddress.Parse("fd00:dead:beef::2"), flow!.OrigSource);
        Assert.Equal(IPAddress.Parse("2606:4700:4700::1111"), flow.OrigDestination);
        Assert.Equal(TcpState.TimeWait, flow.State);
    }

    [Fact]
    public void ParseLine_UnknownState_ParsedWithoutState()
    {
        var line = "ipv4 2 tcp 6 120 WEIRD_STATE src=10.0.2.15 dst=9.9.9.9 sport=1 dport=2 "
            + "src=9.9.9.9 dst=10.0.2.15 sport=2 dport=1 mark=0 use=1";

        var flow = ConntrackParser.ParseLine(line);

        Assert.NotNull(flow);
        Assert.Null(flow!.State);
    }

    [Fact]
    public void ParseLine_NotNetworkProtocol_ReturnsNull()
    {
        Assert.Null(ConntrackParser.ParseLine("arp 2 arp 3 30 src=… dst=… sport=0 dport=0"));
        Assert.Null(ConntrackParser.ParseLine("мусор"));
        Assert.Null(ConntrackParser.ParseLine(string.Empty));
    }

    [Fact]
    public void ParseLine_WithoutProtocol_ReturnsNull()
    {
        Assert.Null(ConntrackParser.ParseLine("ipv4 2 sctp 7 30 src=1.2.3.4 dst=5.6.7.8 sport=1 dport=2"));
    }

    [Fact]
    public void ParseLine_SingleTuple_ReturnsNull()
    {
        var line = "ipv4 2 tcp 6 90 ESTABLISHED src=1.2.3.4 dst=5.6.7.8 sport=1 dport=2 mark=0 use=1";

        Assert.Null(ConntrackParser.ParseLine(line));
    }

    [Fact]
    public void ParseLine_BrokenAddress_ReturnsNull()
    {
        var line = "ipv4 2 tcp 6 90 ESTABLISHED src=не-адрес dst=5.6.7.8 sport=1 dport=2 "
            + "src=5.6.7.8 dst=1.2.3.4 sport=2 dport=1";

        Assert.Null(ConntrackParser.ParseLine(line));
    }
}

public sealed class ConntrackReaderTests
{
    [Fact]
    public void Read_ParsesEveryValidLine()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddFile("/proc/net/nf_conntrack",
            "ipv4 2 tcp 6 90 ESTABLISHED src=172.17.0.3 dst=1.1.1.1 sport=111 dport=443 "
                + "src=1.1.1.1 dst=172.17.0.3 sport=443 dport=111 mark=0 use=1",
            "мусорная строка",
            "ipv4 2 udp 17 30 src=172.17.0.2 dst=8.8.8.8 sport=222 dport=53 "
                + "src=8.8.8.8 dst=172.17.0.2 sport=53 dport=222 mark=0 use=1");
        var reader = new ConntrackReader(fileSystem);

        var flows = reader.Read();

        Assert.Equal(2, flows.Count);
        Assert.True(reader.IsAvailable);
    }

    [Fact]
    public void Read_FileMissing_EmptyAndUnavailable()
    {
        var fileSystem = new FakeProcFileSystem();
        var reader = new ConntrackReader(fileSystem);

        var flows = reader.Read();

        Assert.Empty(flows);
        Assert.False(reader.IsAvailable);
    }

    [Fact]
    public void Read_CustomProcRoot()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddFile("/fake/net/nf_conntrack",
            "ipv4 2 tcp 6 90 ESTABLISHED src=172.17.0.3 dst=1.1.1.1 sport=111 dport=443 "
                + "src=1.1.1.1 dst=172.17.0.3 sport=443 dport=111 mark=0 use=1");
        var reader = new ConntrackReader(fileSystem, "/fake");

        Assert.Single(reader.Read());
    }
}
