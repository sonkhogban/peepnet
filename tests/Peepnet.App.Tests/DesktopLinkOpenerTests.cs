using Xunit;

namespace Peepnet.App.Tests;

public sealed class DesktopLinkOpenerTests
{
    [Fact]
    public void ParseDesktopUid_PrefersPkexecUidThenSudoUid()
    {
        Assert.Equal(1000, DesktopLinkOpener.ParseDesktopUid("1000", "2000"));
        Assert.Equal(2000, DesktopLinkOpener.ParseDesktopUid(null, "2000"));
        Assert.Equal(2000, DesktopLinkOpener.ParseDesktopUid("мусор", "2000"));
        Assert.Null(DesktopLinkOpener.ParseDesktopUid(null, null));
        Assert.Null(DesktopLinkOpener.ParseDesktopUid("0", "0"));
        Assert.Null(DesktopLinkOpener.ParseDesktopUid(" ", " "));
    }

    [Fact]
    public void FindUserName_FindsUidInPasswdLines()
    {
        var lines = new[]
        {
            "root:x:0:0:root:/root:/bin/bash",
            "user:x:1000:1000::/home/user:/bin/bash"
        };

        Assert.Equal("user", DesktopLinkOpener.FindUserName(lines, 1000));
        Assert.Equal("root", DesktopLinkOpener.FindUserName(lines, 0));
        Assert.Null(DesktopLinkOpener.FindUserName(lines, 42));
        Assert.Null(DesktopLinkOpener.FindUserName(Array.Empty<string>(), 1000));
    }

    [Fact]
    public void BuildArguments_IncludesSessionBusAndDisplay()
    {
        var arguments = DesktopLinkOpener.BuildArguments("user", 1000, "https://github.com", ":0");

        Assert.Equal(
            new[]
            {
                "-u", "user", "--", "env",
                "DBUS_SESSION_BUS_ADDRESS=unix:path=/run/user/1000/bus",
                "DISPLAY=:0",
                "xdg-open", "https://github.com"
            },
            arguments);
    }

    [Fact]
    public void BuildArguments_WithoutDisplay_OmitsIt()
    {
        var arguments = DesktopLinkOpener.BuildArguments("user", 1000, "https://github.com", null);

        Assert.Equal(
            new[]
            {
                "-u", "user", "--", "env",
                "DBUS_SESSION_BUS_ADDRESS=unix:path=/run/user/1000/bus",
                "xdg-open", "https://github.com"
            },
            arguments);
    }

    [Fact]
    public async Task TryOpenAsync_OpensWhenProcessSucceeds()
    {
        IReadOnlyList<string>? started = null;
        var passwd = new[] { "user:x:1000:1000::/home/user:/bin/bash" };

        var opened = await DesktopLinkOpener.TryOpenAsync(
            new Uri("https://github.com"),
            "1000",
            null,
            () => passwd,
            _ => true,
            arguments =>
            {
                started = arguments;
                return Task.FromResult<int?>(0);
            });

        Assert.True(opened);
        Assert.NotNull(started);
        Assert.Equal("user", started![1]);
        Assert.Equal("xdg-open", started[5]);
    }

    [Fact]
    public async Task TryOpenAsync_FailsOnNonZeroExitCode()
    {
        var passwd = new[] { "user:x:1000:1000::/home/user:/bin/bash" };

        var opened = await DesktopLinkOpener.TryOpenAsync(
            new Uri("https://github.com"),
            "1000",
            null,
            () => passwd,
            _ => true,
            _ => Task.FromResult<int?>(3));

        Assert.False(opened);
    }

    [Fact]
    public async Task TryOpenAsync_FailsOnTimeout()
    {
        var passwd = new[] { "user:x:1000:1000::/home/user:/bin/bash" };

        var opened = await DesktopLinkOpener.TryOpenAsync(
            new Uri("https://github.com"),
            "1000",
            null,
            () => passwd,
            _ => true,
            _ => Task.FromResult<int?>(null));

        Assert.False(opened);
    }

    [Fact]
    public async Task TryOpenAsync_FailsWhenRunnerThrows()
    {
        var passwd = new[] { "user:x:1000:1000::/home/user:/bin/bash" };

        var opened = await DesktopLinkOpener.TryOpenAsync(
            new Uri("https://github.com"),
            "1000",
            null,
            () => passwd,
            _ => true,
            _ => Task.FromException<int?>(new InvalidOperationException("runuser отсутствует")));

        Assert.False(opened);
    }

    [Fact]
    public async Task TryOpenAsync_FailsWithoutUid()
    {
        var opened = await DesktopLinkOpener.TryOpenAsync(
            new Uri("https://github.com"),
            null,
            null,
            () => throw new InvalidOperationException("не должно читаться"),
            _ => true,
            _ => throw new InvalidOperationException("не должно запускаться"));

        Assert.False(opened);
    }

    [Fact]
    public async Task TryOpenAsync_FailsWithoutUserOrSessionBus()
    {
        var passwd = new[] { "user:x:1000:1000::/home/user:/bin/bash" };

        var opened = await DesktopLinkOpener.TryOpenAsync(
            new Uri("https://github.com"),
            "1000",
            null,
            () => Array.Empty<string>(),
            _ => true,
            _ => throw new InvalidOperationException("не должно запускаться"));
        Assert.False(opened);

        opened = await DesktopLinkOpener.TryOpenAsync(
            new Uri("https://github.com"),
            "1000",
            null,
            () => passwd,
            _ => false,
            _ => throw new InvalidOperationException("не должно запускаться"));
        Assert.False(opened);
    }
}
