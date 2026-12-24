using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public class ProcNetParserTests
{
    private static string Line(string local, string remote, string state, string inode) =>
        $"  30: {local} {remote} {state} 00000000:00000000 02:0007C1D8 00000000     0        0 {inode} 1 0000000000000000 0";

    [Fact]
    public void ParseLine_Tcp4_Established()
    {
        var entry = ProcNetParser.ParseLine(
            Line("0100007F:C350", "04030201:01BB", "01", "999"), ConnectionType.Tcp);

        Assert.NotNull(entry);
        Assert.Equal(ConnectionType.Tcp, entry!.Type);
        Assert.Equal(IPAddress.Parse("127.0.0.1"), entry.LocalAddress);
        Assert.Equal(50000, entry.LocalPort);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), entry.RemoteAddress);
        Assert.Equal(443, entry.RemotePort);
        Assert.Equal(TcpState.Established, ProcNetParser.ParseTcpState(entry.State));
        Assert.Equal(999, entry.Inode);
    }

    [Fact]
    public void ParseTcpState_KnownCodes()
    {
        Assert.Equal(TcpState.Established, ProcNetParser.ParseTcpState(0x01));
        Assert.Equal(TcpState.Listen, ProcNetParser.ParseTcpState(0x0A));
        Assert.Equal(TcpState.TimeWait, ProcNetParser.ParseTcpState(0x06));
        Assert.Equal(TcpState.Closing, ProcNetParser.ParseTcpState(0x0B));
        Assert.Null(ProcNetParser.ParseTcpState(0x0C));
        Assert.Null(ProcNetParser.ParseTcpState(0x00));
    }

    [Fact]
    public void ParseLine_Tcp6_Addresses()
    {
        var entry = ProcNetParser.ParseLine(
            Line("00000000000000000000000001000000:14FB", "B80D0120000000000000000001000000:0016", "01", "7"),
            ConnectionType.Tcp);

        Assert.NotNull(entry);
        Assert.Equal(IPAddress.Parse("::1"), entry!.LocalAddress);
        Assert.Equal(5371, entry.LocalPort);
        Assert.Equal(IPAddress.Parse("2001:db8::1"), entry.RemoteAddress);
        Assert.Equal(22, entry.RemotePort);
    }

    [Fact]
    public void ParseLine_Tcp6_Ipv4MappedRemoteBecomesIpv4()
    {
        var entry = ProcNetParser.ParseLine(
            Line("00000000000000000000000001000000:14FB", "0000000000000000FFFF000004030201:01BB", "01", "8"),
            ConnectionType.Tcp);

        Assert.NotNull(entry);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), entry!.RemoteAddress);
        Assert.Equal(443, entry.RemotePort);
    }

    [Fact]
    public void ParseLine_Header_ReturnsNull()
    {
        var header = "sl local_address rem_address st tx_queue:rx_queue tr:tm->when retrnsmt uid timeout inode";

        Assert.Null(ProcNetParser.ParseLine(header, ConnectionType.Tcp));
    }

    [Fact]
    public void ParseLine_ShortLine_ReturnsNull()
    {
        Assert.Null(ProcNetParser.ParseLine("30: 0100007F:1234", ConnectionType.Tcp));
    }

    [Fact]
    public void ParseLine_BadHex_ReturnsNull()
    {
        Assert.Null(ProcNetParser.ParseLine(Line("XX:01BB", "04030201:01BB", "01", "999"), ConnectionType.Tcp));
    }
}
