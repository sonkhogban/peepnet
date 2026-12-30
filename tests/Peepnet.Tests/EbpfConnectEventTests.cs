using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class EbpfConnectEventTests
{
    [Fact]
    public void TryParse_ValidIpv4Line_AllFields()
    {
        var ok = EbpfConnectEvent.TryParse(
            "connect tgid=3393 tid=3393 uid=1001 fd=4 af=IPv4 addr=1.2.3.4 port=443 comm=curl",
            out var parsed);

        Assert.True(ok);
        Assert.NotNull(parsed);
        Assert.Equal(3393, parsed!.Pid);
        Assert.Equal(4, parsed.Fd);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), parsed.RemoteAddress);
        Assert.Equal(443, parsed.RemotePort);
        Assert.Equal("curl", parsed.ProcessName);
    }

    [Fact]
    public void TryParse_ValidIpv6Line_AllFields()
    {
        var ok = EbpfConnectEvent.TryParse(
            "connect tgid=42 tid=42 uid=0 fd=3 af=IPv6 addr=2001:db8::1 port=853 comm=systemd-resolve",
            out var parsed);

        Assert.True(ok);
        Assert.NotNull(parsed);
        Assert.Equal(IPAddress.Parse("2001:db8::1"), parsed!.RemoteAddress);
        Assert.Equal(853, parsed.RemotePort);
        Assert.Equal("systemd-resolve", parsed.ProcessName);
    }

    [Fact]
    public void TryParse_NameWithSpaces_KeptWhole()
    {
        var ok = EbpfConnectEvent.TryParse(
            "connect tgid=7 tid=7 uid=0 fd=5 af=IPv4 addr=10.0.0.1 port=22 comm=tmux: server",
            out var parsed);

        Assert.True(ok);
        Assert.Equal("tmux: server", parsed!.ProcessName);
    }

    [Fact]
    public void TryParse_EmptyLine_False()
    {
        Assert.False(EbpfConnectEvent.TryParse("", out var parsed));
        Assert.Null(parsed);
    }

    [Fact]
    public void TryParse_GarbageLine_False()
    {
        Assert.False(EbpfConnectEvent.TryParse("какая-то строка без полей", out var parsed));
        Assert.Null(parsed);
    }

    [Fact]
    public void TryParse_MissingComm_False()
    {
        Assert.False(EbpfConnectEvent.TryParse(
            "connect tgid=3393 tid=3393 uid=1001 fd=4 af=IPv4 addr=1.2.3.4 port=443",
            out var parsed));
        Assert.Null(parsed);
    }

    [Fact]
    public void TryParse_BadAddress_False()
    {
        Assert.False(EbpfConnectEvent.TryParse(
            "connect tgid=3393 tid=3393 uid=1001 fd=4 af=IPv4 addr=не-адрес port=443 comm=curl",
            out var parsed));
        Assert.Null(parsed);
    }

    [Fact]
    public void TryParse_ZeroPort_False()
    {
        Assert.False(EbpfConnectEvent.TryParse(
            "connect tgid=3393 tid=3393 uid=1001 fd=4 af=IPv4 addr=1.2.3.4 port=0 comm=curl",
            out var parsed));
        Assert.Null(parsed);
    }

    [Fact]
    public void TryParse_UnknownFields_Skipped()
    {
        var ok = EbpfConnectEvent.TryParse(
            "connect tgid=3393 tid=3393 uid=1001 fd=4 af=IPv4 addr=1.2.3.4 port=443 extra=1 comm=curl",
            out var parsed);

        Assert.True(ok);
        Assert.Equal("curl", parsed!.ProcessName);
    }
}
