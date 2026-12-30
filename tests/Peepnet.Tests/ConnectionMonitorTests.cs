using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class ConnectionMonitorTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid());
    private static readonly DateTime SessionStarted = new(2026, 12, 10, 14, 0, 0);
    private static readonly DateTime Now = new(2026, 12, 10, 14, 1, 0);

    private static string Line(string local, string remote, string state, string inode) =>
        $"  30: {local} {remote} {state} 00000000:00000000 02:0007C1D8 00000000     0        0 {inode} 1 0000000000000000 0";

    private static FakeProcFileSystem BuildFirefoxProc()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "1234");
        fileSystem.AddFile("/proc/1234/comm", "firefox");
        fileSystem.AddLink("/proc/1234/exe", "/usr/bin/firefox");
        fileSystem.AddDirectory("/proc/1234/fd", "7");
        fileSystem.AddLink("/proc/1234/fd/7", "socket:[999]");
        return fileSystem;
    }

    private ConnectionMonitor BuildMonitor(FakeProcFileSystem fileSystem) =>
        new(fileSystem, "/proc", _directory, SessionStarted, () => Now);

    private static string[] ReadJournal(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }
        return lines.ToArray();
    }

    [Fact]
    public void Poll_NewConnectionWithRemote_WrittenToJournal()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = BuildMonitor(fileSystem);

        var events = monitor.Poll();

        var appeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Appeared, appeared.Change);
        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal(2, lines.Length);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,,,,,", lines[1]);
    }

    [Fact]
    public void Poll_SecondPollWithoutChanges_NoNewJournalRows()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = BuildMonitor(fileSystem);
        monitor.Poll();

        var events = monitor.Poll();

        Assert.Empty(events);
        Assert.Equal(2, ReadJournal(monitor.JournalPath).Length);
    }

    [Fact]
    public void Poll_ListenerWithoutRemote_EventButNoJournalRow()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "00000000:0000", "0A", "999"));
        using var monitor = BuildMonitor(fileSystem);

        var events = monitor.Poll();

        Assert.Single(events);
        Assert.Single(ReadJournal(monitor.JournalPath));
    }

    [Fact]
    public void Poll_ConnectionClosed_DisappearedEvent()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = BuildMonitor(fileSystem);
        monitor.Poll();
        fileSystem.AddFile("/proc/net/tcp");

        var events = monitor.Poll();

        var disappeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Disappeared, disappeared.Change);
        Assert.Equal(999, disappeared.Connection.Inode);
        Assert.Equal(2, ReadJournal(monitor.JournalPath).Length);
    }

    [Fact]
    public void Poll_EventRecordOfShortLivedConnection_WrittenToJournal()
    {
        var pending = new List<ConnectionRecord>();
        using var monitor = new ConnectionMonitor(
            BuildFirefoxProc(),
            "/proc",
            _directory,
            SessionStarted,
            clock: () => Now,
            eventRecords: () => pending.ToList());

        monitor.Poll();
        pending.Add(new ConnectionRecord(
            1234, "curl", "/usr/bin/curl", ConnectionType.Tcp,
            IPAddress.Parse("192.168.1.5"), 40000, IPAddress.Parse("1.2.3.4"), 443,
            TcpState.Established, 777));
        var events = monitor.Poll();
        pending.Clear();

        var appeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Appeared, appeared.Change);
        Assert.Equal(777, appeared.Connection.Inode);
        Assert.Equal("curl", appeared.Connection.ProcessName);
        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal(2, lines.Length);
        Assert.Equal("curl,1234,2026-12-10 14:01:00,TCP,1.2.3.4,,,,,", lines[1]);
    }

    [Fact]
    public void Poll_EventRecordRepeatedByScan_NoDuplicate()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        var pending = new List<ConnectionRecord>
        {
            new(
                1234, "firefox", "/usr/bin/firefox", ConnectionType.Tcp,
                IPAddress.Parse("127.0.0.1"), 50000, IPAddress.Parse("1.2.3.4"), 443,
                TcpState.Established, 999)
        };
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            clock: () => Now,
            eventRecords: () => pending.ToList());

        var events = monitor.Poll();
        pending.Clear();
        var second = monitor.Poll();

        var appeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Appeared, appeared.Change);
        Assert.Empty(second);
        Assert.Equal(2, ReadJournal(monitor.JournalPath).Length);
    }

    [Fact]
    public void Poll_EventRecordDisappears_ClosedNextPoll()
    {
        var pending = new List<ConnectionRecord>
        {
            new(
                1234, "curl", "/usr/bin/curl", ConnectionType.Tcp,
                IPAddress.Parse("192.168.1.5"), 40000, IPAddress.Parse("1.2.3.4"), 443,
                TcpState.Established, 777)
        };
        using var monitor = new ConnectionMonitor(
            BuildFirefoxProc(),
            "/proc",
            _directory,
            SessionStarted,
            clock: () => Now,
            eventRecords: () => pending.ToList());

        monitor.Poll();
        pending.Clear();
        var events = monitor.Poll();

        var disappeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Disappeared, disappeared.Change);
        Assert.Equal(2, ReadJournal(monitor.JournalPath).Length);
    }

    [Fact]
    public void JournalPath_FileNamedWithSessionStart()
    {
        using var monitor = BuildMonitor(BuildFirefoxProc());

        Assert.Equal(
            Path.Combine(_directory, "peepnet-2026-12-10_14-00-00.csv"),
            monitor.JournalPath);
    }

    [Fact]
    public void Poll_TwoNewConnections_BothWrittenToJournal()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "1234");
        fileSystem.AddFile("/proc/1234/comm", "firefox");
        fileSystem.AddLink("/proc/1234/exe", "/usr/bin/firefox");
        fileSystem.AddDirectory("/proc/1234/fd", "7", "8");
        fileSystem.AddLink("/proc/1234/fd/7", "socket:[999]");
        fileSystem.AddLink("/proc/1234/fd/8", "socket:[888]");
        fileSystem.AddFile(
            "/proc/net/tcp",
            Line("0100007F:C350", "04030201:01BB", "01", "999"),
            Line("0100007F:C351", "05060708:01BB", "01", "888"));
        using var monitor = BuildMonitor(fileSystem);

        monitor.Poll();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal(3, lines.Length);
        Assert.Contains("1.2.3.4", lines[1]);
        Assert.Contains("8.7.6.5", lines[2]);
    }

    [Fact]
    public void Poll_DomainLookupKnown_DomainWrittenToJournal()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            domainLookup: _ => new DomainInfo("example.org", DomainSource.Dns));

        monitor.Poll();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,example.org,DNS,,,", lines[1]);
    }

    [Fact]
    public void Poll_SniName_WrittenToJournalWithSniMark()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            domainLookup: _ => new DomainInfo("example.org", DomainSource.Sni));

        monitor.Poll();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,example.org,SNI,,,", lines[1]);
    }

    [Fact]
    public async Task Poll_PtrNameResolved_WrittenToJournalWithMark()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            ptrLookup: _ => Task.FromResult<string?>("host.example.net"));

        monitor.Poll();
        await monitor.FlushAsync();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,host.example.net,PTR,,,", lines[1]);
    }

    [Fact]
    public async Task Poll_GeoLookupKnown_CountryAndOrganizationWritten()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            geoLookup: _ => ("Россия", "Google LLC"));

        monitor.Poll();
        await monitor.FlushAsync();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,,,Россия,Google LLC,", lines[1]);
    }

    [Fact]
    public async Task Poll_GeoLookupThrows_RowWrittenWithoutCountry()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            geoLookup: _ => throw new InvalidOperationException("сбой гео-поиска"));

        monitor.Poll();
        await monitor.FlushAsync();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,,,,,", lines[1]);
        Assert.Null(monitor.JournalError);
    }

    [Fact]
    public async Task Poll_DnsDomainKnown_PtrNotRequested()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            domainLookup: _ => new DomainInfo("example.org", DomainSource.Dns),
            ptrLookup: _ => throw new InvalidOperationException("PTR не должен запрашиваться"));

        monitor.Poll();
        await monitor.FlushAsync();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,example.org,DNS,,,", lines[1]);
    }

    [Fact]
    public async Task Poll_PtrSlow_RowWrittenWithoutDomainAfterTimeout()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        var never = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            ptrLookup: _ => never.Task,
            ptrTimeout: TimeSpan.FromMilliseconds(50));

        monitor.Poll();
        await monitor.FlushAsync();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,,,,,", lines[1]);
    }

    [Fact]
    public async Task Poll_PtrLookupFails_RowWrittenWithoutDomain()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            ptrLookup: _ => Task.FromException<string?>(new InvalidOperationException("сбой резолвера")));

        monitor.Poll();
        await monitor.FlushAsync();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,,,,,", lines[1]);
        Assert.Null(monitor.JournalError);
    }

    [Fact]
    public async Task Poll_FirstPtrSlow_RowsStayInAppearanceOrder()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "1234");
        fileSystem.AddFile("/proc/1234/comm", "firefox");
        fileSystem.AddLink("/proc/1234/exe", "/usr/bin/firefox");
        fileSystem.AddDirectory("/proc/1234/fd", "7", "8");
        fileSystem.AddLink("/proc/1234/fd/7", "socket:[999]");
        fileSystem.AddLink("/proc/1234/fd/8", "socket:[888]");
        fileSystem.AddFile(
            "/proc/net/tcp",
            Line("0100007F:C350", "04030201:01BB", "01", "999"),
            Line("0100007F:C351", "05060708:01BB", "01", "888"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            ptrLookup: async address =>
            {
                if (address.ToString() == "1.2.3.4")
                {
                    await Task.Delay(80);
                    return "slow.example.net";
                }
                return "fast.example.net";
            });

        monitor.Poll();
        await monitor.FlushAsync();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal(3, lines.Length);
        Assert.Contains("1.2.3.4,slow.example.net,PTR", lines[1]);
        Assert.Contains("8.7.6.5,fast.example.net,PTR", lines[2]);
    }

    [Fact]
    public void Dispose_PtrStillPending_WaitsAndWritesRowWithoutDomain()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        var never = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        string path;
        using (var monitor = new ConnectionMonitor(
                   fileSystem,
                   "/proc",
                   _directory,
                   SessionStarted,
                   () => Now,
                   ptrLookup: _ => never.Task))
        {
            monitor.Poll();
            path = monitor.JournalPath;
        }

        var lines = ReadJournal(path);
        Assert.Equal(2, lines.Length);
        Assert.Equal("firefox,1234,2026-12-10 14:01:00,TCP,1.2.3.4,,,,,", lines[1]);
    }

    [Fact]
    public void Poll_CustomHeader_WrittenToJournal()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            journalHeader: "Process,PID,Date and time,Type,IP address,Domain,Domain source,Country,Organization");

        monitor.Poll();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal("Process,PID,Date and time,Type,IP address,Domain,Domain source,Country,Organization", lines[0]);
    }

    private static ConnectionRecord ContainerRecord(string flowKey) =>
        new(
            0,
            "Docker: web",
            string.Empty,
            ConnectionType.Tcp,
            IPAddress.Parse("172.17.0.2"),
            50000,
            IPAddress.Parse("1.2.3.4"),
            443,
            TcpState.Established,
            0,
            flowKey);

    [Fact]
    public void Poll_InnerProcessRecord_JournaledOnceNotTracked()
    {
        var fileSystem = BuildFirefoxProc();
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            eventRecords: () => new List<ConnectionRecord>
            {
                new(
                    15214, "wget", "/usr/bin/wget", ConnectionType.Tcp,
                    IPAddress.Parse("192.168.100.5"), 40000, IPAddress.Parse("8.6.112.5"), 443,
                    TcpState.Established, 777)
                {
                    ProcessName = "Docker: dnstest",
                    Pid = 0,
                    ProcessPath = string.Empty,
                    InnerProcess = "15214: wget"
                }
            });

        monitor.Poll();
        Assert.Empty(monitor.Poll());

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal(2, lines.Length);
        Assert.Contains("Docker: dnstest", lines[1]);
        Assert.Contains("15214: wget", lines[1]);
    }

    [Fact]
    public void Poll_ContainerFlowAfterInnerRow_NoSecondJournalRow()
    {
        var fileSystem = BuildFirefoxProc();
        var inner = new List<ConnectionRecord>
        {
            new(
                15214, "nslookup", "/usr/bin/nslookup", ConnectionType.Udp,
                IPAddress.Parse("172.17.0.2"), 40000, IPAddress.Parse("192.168.100.1"), 53,
                null, 777)
            {
                ProcessName = "Docker: webtest",
                Pid = 0,
                ProcessPath = string.Empty,
                InnerProcess = "15214: nslookup"
            }
        };
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            eventRecords: () => inner.ToList(),
            containerScanner: () => new[] { DockerFlowRecord("flow:1") });

        monitor.Poll();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal(2, lines.Length);
        Assert.Contains("15214: nslookup", lines[1]);
    }

    [Fact]
    public void Poll_ContainerFlowBeforeInnerRow_NoSecondJournalRow()
    {
        var fileSystem = BuildFirefoxProc();
        var inner = new List<ConnectionRecord>();
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            eventRecords: () => inner.ToList(),
            containerScanner: () => new[] { DockerFlowRecord("flow:1") });

        monitor.Poll();

        inner.Add(new ConnectionRecord(
            15214, "nslookup", "/usr/bin/nslookup", ConnectionType.Udp,
            IPAddress.Parse("172.17.0.2"), 40000, IPAddress.Parse("192.168.100.1"), 53,
            null, 777)
        {
            ProcessName = "Docker: webtest",
            Pid = 0,
            ProcessPath = string.Empty,
            InnerProcess = "15214: nslookup"
        });
        monitor.Poll();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal(2, lines.Length);
    }

    [Fact]
    public void Poll_TwoContainersSameRemote_BothJournaled()
    {
        var fileSystem = BuildFirefoxProc();
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            eventRecords: () => new List<ConnectionRecord>
            {
                DockerInnerRecord("Docker: webtest", "15214: nslookup"),
                DockerInnerRecord("Docker: dnstest", "2711: nslookup")
            });

        monitor.Poll();

        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal(3, lines.Length);
        Assert.Contains("Docker: webtest", lines[1]);
        Assert.Contains("Docker: dnstest", lines[2]);
    }

    private static ConnectionRecord DockerInnerRecord(string label, string inner) =>
        new(
            0, label, string.Empty, ConnectionType.Udp,
            IPAddress.Parse("172.17.0.2"), 40000, IPAddress.Parse("192.168.100.1"), 53,
            null, 777)
        {
            InnerProcess = inner
        };

    private static ConnectionRecord DockerFlowRecord(string flowKey) =>
        new(
            0,
            "Docker: webtest",
            string.Empty,
            ConnectionType.Udp,
            IPAddress.Parse("172.17.0.2"),
            40000,
            IPAddress.Parse("192.168.100.1"),
            53,
            null,
            0,
            flowKey);

    [Fact]
    public void Poll_EphemeralDuplicateOfSeenConnection_Dropped()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));
        var pending = new List<ConnectionRecord>();
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            clock: () => Now,
            eventRecords: () => pending.ToList());
        monitor.Poll();

        pending.Add(new ConnectionRecord(
            1234, "wget", string.Empty, ConnectionType.Tcp,
            IPAddress.Any, 0, IPAddress.Parse("1.2.3.4"), 443,
            TcpState.SynSent, 0, "ebpf:1"));
        var events = monitor.Poll();

        Assert.Empty(events);
        Assert.Equal(2, ReadJournal(monitor.JournalPath).Length);
    }

    [Fact]
    public void Poll_EphemeralDuplicate_MappedAddressMatches()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "05060708:01BB", "01", "999"));
        var pending = new List<ConnectionRecord>();
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            clock: () => Now,
            eventRecords: () => pending.ToList());
        monitor.Poll();

        pending.Add(new ConnectionRecord(
            1234, "wget", string.Empty, ConnectionType.Tcp,
            IPAddress.Any, 0, IPAddress.Parse("::ffff:8.7.6.5"), 443,
            TcpState.SynSent, 0, "ebpf:1"));
        var events = monitor.Poll();

        Assert.Empty(events);
    }

    [Fact]
    public void Poll_EphemeralWithoutSeenConnection_Kept()
    {
        var pending = new List<ConnectionRecord>
        {
            new(
                4321, "curl", string.Empty, ConnectionType.Tcp,
                IPAddress.Any, 0, IPAddress.Parse("5.6.7.8"), 80,
                TcpState.SynSent, 0, "ebpf:1")
        };
        using var monitor = new ConnectionMonitor(
            BuildFirefoxProc(),
            "/proc",
            _directory,
            SessionStarted,
            clock: () => Now,
            eventRecords: () => pending.ToList());

        var events = monitor.Poll();

        var appeared = Assert.Single(events);
        Assert.Equal("5.6.7.8", appeared.Connection.RemoteAddress.ToString());
    }

    [Fact]
    public void Poll_ContainerFlow_WrittenToJournal()
    {
        var fileSystem = new FakeProcFileSystem();
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            containerScanner: () => new[] { ContainerRecord("flow:1") });

        var events = monitor.Poll();

        var appeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Appeared, appeared.Change);
        Assert.Equal("Docker: web", appeared.Connection.ProcessName);
        var lines = ReadJournal(monitor.JournalPath);
        Assert.Equal(2, lines.Length);
        Assert.Equal("Docker: web,,2026-12-10 14:01:00,TCP,1.2.3.4,,,,,", lines[1]);
    }

    [Fact]
    public void Poll_ContainerFlowGone_DisappearedAndNoNewRows()
    {
        var fileSystem = new FakeProcFileSystem();
        var scan = true;
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            containerScanner: () => scan ? new[] { ContainerRecord("flow:1") } : Array.Empty<ConnectionRecord>());
        monitor.Poll();

        scan = false;
        var events = monitor.Poll();

        var disappeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Disappeared, disappeared.Change);
        Assert.Equal(2, ReadJournal(monitor.JournalPath).Length);
    }

    [Fact]
    public void Poll_RecordFilterHidesConnection_NoEventsNoJournalRows()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile(
            "/proc/net/tcp",
            Line("0100007F:C350", "04030201:01BB", "01", "999"),
            Line("0100007F:C351", "3500007F:0035", "01", "888"));
        using var monitor = new ConnectionMonitor(
            fileSystem,
            "/proc",
            _directory,
            SessionStarted,
            () => Now,
            recordFilter: record => record.RemotePort == 53);

        var events = monitor.Poll();

        var appeared = Assert.Single(events);
        Assert.Equal(999, appeared.Connection.Inode);
        Assert.Equal(2, ReadJournal(monitor.JournalPath).Length);
        Assert.DoesNotContain("127.0.0.53", ReadJournal(monitor.JournalPath));
    }

    [Fact]
    public void Poll_RecordFilterAppliesToEventRecords()
    {
        var pending = new List<ConnectionRecord>
        {
            new(
                1234, "Peepnet.App", string.Empty, ConnectionType.Udp,
                IPAddress.Parse("127.0.0.1"), 40000, IPAddress.Parse("127.0.0.53"), 53,
                null, 555),
            new(
                1234, "curl", "/usr/bin/curl", ConnectionType.Tcp,
                IPAddress.Parse("192.168.1.5"), 40000, IPAddress.Parse("1.2.3.4"), 443,
                TcpState.Established, 777)
        };
        using var monitor = new ConnectionMonitor(
            BuildFirefoxProc(),
            "/proc",
            _directory,
            SessionStarted,
            clock: () => Now,
            eventRecords: () => pending.ToList(),
            recordFilter: record => record.RemotePort == 53);
        monitor.Poll();
        pending.Clear();

        var events = monitor.Poll();

        var appeared = Assert.Single(events);
        Assert.Equal(777, appeared.Connection.Inode);
        Assert.DoesNotContain("127.0.0.53", ReadJournal(monitor.JournalPath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }
}
