using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class ConntrackTableTests
{
    private const string OutgoingFlow =
        "ipv4 2 tcp 6 90 ESTABLISHED src=172.17.0.2 dst=140.82.121.4 sport=45124 dport=443 "
        + "src=140.82.121.4 dst=172.17.0.2 sport=443 dport=45124 [ASSURED] mark=0 use=2";

    [Fact]
    public void Table_ProcFileOnly_UsesProcFile()
    {
        var proc = new FakeProcFileSystem();
        proc.AddFile("/proc/net/nf_conntrack", OutgoingFlow);

        var table = new ConntrackTable(proc);

        Assert.True(table.IsAvailable);
        Assert.Equal(ConntrackTransport.ProcFile, table.Transport);
        Assert.Single(table.Read());
    }

    [Fact]
    public void Table_NoSources_Unavailable()
    {
        var table = new ConntrackTable(new FakeProcFileSystem());

        Assert.False(table.IsAvailable);
        Assert.Equal(ConntrackTransport.None, table.Transport);
        Assert.Empty(table.Read());
    }

    [Fact]
    public void Table_ProcFileEmpty_StillProcFile()
    {
        var proc = new FakeProcFileSystem();
        proc.AddFile("/proc/net/nf_conntrack", Array.Empty<string>());

        var table = new ConntrackTable(proc);

        Assert.Equal(ConntrackTransport.ProcFile, table.Transport);
        Assert.Empty(table.Read());
    }

    [Fact]
    public void Table_ProcFileAvailable_NoUnavailabilityReason()
    {
        var proc = new FakeProcFileSystem();
        proc.AddFile("/proc/net/nf_conntrack", OutgoingFlow);

        var table = new ConntrackTable(proc);

        Assert.Null(table.UnavailabilityReason);
    }

    [Fact]
    public void Table_NoSources_ReasonFromNetlink()
    {
        var reader = new ConntrackNetlinkReader(() => null)
        {
            ReprobeInterval = TimeSpan.FromHours(1)
        };
        var table = new ConntrackTable(new FakeProcFileSystem(), netlink: reader);

        Assert.Equal(ConntrackTransport.None, table.Transport);
        Assert.NotNull(table.UnavailabilityReason);
    }

    [Fact]
    public void Table_NetlinkRecovers_TransportSwitchesToNetlink()
    {
        var failed = true;
        var reader = new ConntrackNetlinkReader(() => failed ? null : new List<ConntrackFlow>())
        {
            ReprobeInterval = TimeSpan.Zero
        };
        var table = new ConntrackTable(new FakeProcFileSystem(), netlink: reader);

        Assert.Equal(ConntrackTransport.None, table.Transport);
        failed = false;
        Assert.Equal(ConntrackTransport.Netlink, table.Transport);
    }
}

public sealed class ConntrackNetlinkReaderTests
{
    [Fact]
    public void Read_WithoutRootOrLinux_ReturnsEmptyAndStaysQuiet()
    {
        var reader = new ConntrackNetlinkReader();

        var flows = reader.Read();

        Assert.NotNull(flows);
        if (!reader.IsAvailable)
        {
            Assert.Empty(flows);
        }
    }

    [Fact]
    public void IsAvailable_IsStableAfterFirstProbe()
    {
        var reader = new ConntrackNetlinkReader();
        var first = reader.IsAvailable;

        Assert.Equal(first, reader.IsAvailable);
    }

    [Fact]
    public void Unavailable_RecordsFailureReason()
    {
        var reader = new ConntrackNetlinkReader();
        if (reader.IsAvailable)
        {
            return;
        }

        Assert.False(reader.IsAvailable);
        Assert.NotNull(reader.LastFailure);
        Assert.NotEmpty(reader.LastFailure);
    }

    [Fact]
    public void Reprobe_AfterInterval_Recovers()
    {
        var attempts = 0;
        var reader = new ConntrackNetlinkReader(() =>
        {
            attempts++;
            return attempts == 1 ? null : new List<ConntrackFlow>();
        })
        {
            ReprobeInterval = TimeSpan.Zero
        };

        Assert.False(reader.IsAvailable);
        Assert.True(reader.IsAvailable);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public void Reprobe_BeforeInterval_Skipped()
    {
        var attempts = 0;
        var reader = new ConntrackNetlinkReader(() =>
        {
            attempts++;
            return null;
        })
        {
            ReprobeInterval = TimeSpan.FromHours(1)
        };

        Assert.False(reader.IsAvailable);
        Assert.False(reader.IsAvailable);
        Assert.Equal(1, attempts);
    }

    [Fact]
    public void Success_IsSticky()
    {
        var attempts = 0;
        var reader = new ConntrackNetlinkReader(() =>
        {
            attempts++;
            return new List<ConntrackFlow>();
        })
        {
            ReprobeInterval = TimeSpan.Zero
        };

        Assert.True(reader.IsAvailable);
        Assert.True(reader.IsAvailable);
        Assert.Equal(1, attempts);
    }

    [Fact]
    public void Read_Failed_ReturnsEmpty()
    {
        var reader = new ConntrackNetlinkReader(() => null)
        {
            ReprobeInterval = TimeSpan.FromHours(1)
        };

        Assert.Empty(reader.Read());
    }
}
