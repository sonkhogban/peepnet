using System.Net;
using Peepnet.App;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class EbpfConnectPumpTests : IDisposable
{
    private readonly FakeProc _proc = new();
    private readonly FakeConnectSource _source = new();
    private readonly EbpfConnectPump _pump;

    public EbpfConnectPumpTests()
    {
        _pump = new EbpfConnectPump(_source, _proc);
    }

    public void Dispose()
    {
        _pump.Dispose();
    }

    private static string Line(string local, string remote, string inode) =>
        $"  30: {local} {remote} 01 00000000:00000000 02:0007C1D8 00000000     0        0 {inode} 1 0000000000000000 0";

    private static EbpfConnectEvent Connect(int pid, string address, int port, string name = "curl")
    {
        return new EbpfConnectEvent(pid, IPAddress.Parse(address), port, name);
    }

    private void BuildFirefoxProc()
    {
        _proc.AddDirectory("/proc", "1234");
        _proc.AddFile("/proc/1234/comm", "firefox");
        _proc.AddLink("/proc/1234/exe", "/usr/bin/firefox");
        _proc.AddDirectory("/proc/1234/fd", "7");
        _proc.AddLink("/proc/1234/fd/7", "socket:[999]");
    }

    [Fact]
    public void ProcessBatch_EventWithSocket_RecordWithInode()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Connect(1234, "1.2.3.4", 443));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal("firefox", record.ProcessName);
        Assert.Equal(999, record.Inode);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), record.RemoteAddress);
        Assert.Equal(443, record.RemotePort);
        Assert.Null(record.FlowKey);
    }

    [Fact]
    public void ProcessBatch_EventWithoutSocket_StaysWaiting()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp");
        _source.Enqueue(Connect(1234, "1.2.3.4", 443));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        Assert.Empty(records);
        Assert.Equal(1, _pump.WaitingCount);
    }

    [Fact]
    public void ProcessBatch_WaitedTooLong_EphemeralRecord()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp");
        _pump.MatchTimeout = TimeSpan.Zero;
        _source.Enqueue(Connect(4321, "5.6.7.8", 80, "wget"));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal("wget", record.ProcessName);
        Assert.Equal(4321, record.Pid);
        Assert.Equal(IPAddress.Parse("5.6.7.8"), record.RemoteAddress);
        Assert.Equal(80, record.RemotePort);
        Assert.True(record.HasRemote);
        Assert.StartsWith("ebpf:", record.FlowKey);
        Assert.Equal(0, _pump.WaitingCount);
    }

    [Fact]
    public void ProcessBatch_WaitedTooLong_UnknownType_NotLabeledTcp()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp");
        _pump.MatchTimeout = TimeSpan.Zero;
        _source.Enqueue(Connect(4321, "5.6.7.8", 80, "wget"));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Unknown, record.Type);
    }

    [Fact]
    public void ProcessBatch_WaitedTooLong_EventNameKept()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp");
        _pump.MatchTimeout = TimeSpan.Zero;
        _source.Enqueue(Connect(1234, "5.6.7.8", 80, ".NET TP Worker"));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal(".NET TP Worker", record.ProcessName);
    }

    [Fact]
    public void ProcessBatch_EnrichedEventTimedOut_RecordFromEventFields()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp");
        _pump.MatchTimeout = TimeSpan.Zero;
        _source.Enqueue(new EbpfConnectEvent(
            1234,
            IPAddress.Parse("8.8.8.8"),
            53,
            "nslookup",
            Fd: 7,
            Inode: 999,
            SocketType: ConnectionType.Udp,
            LocalAddress: IPAddress.Parse("172.17.0.2"),
            LocalPort: 40000)
        {
            ProcessPath = "/usr/bin/nslookup"
        });

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Udp, record.Type);
        Assert.Equal(IPAddress.Parse("172.17.0.2"), record.LocalAddress);
        Assert.Equal(40000, record.LocalPort);
        Assert.Null(record.State);
        Assert.Equal(999, record.Inode);
        Assert.Null(record.FlowKey);
        Assert.Equal("/usr/bin/nslookup", record.ProcessPath);
    }

    [Fact]
    public void ProcessBatch_WaitedTooLong_ProcGone_NameFromEvent()
    {
        _proc.AddDirectory("/proc", "1234");
        _proc.AddFile("/proc/net/tcp");
        _pump.MatchTimeout = TimeSpan.Zero;
        _source.Enqueue(Connect(1234, "5.6.7.8", 80, "wget"));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal("wget", record.ProcessName);
    }

    [Fact]
    public void ProcessBatch_LateSocket_MatchedAfterWait()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp");
        _source.Enqueue(Connect(1234, "1.2.3.4", 443));
        _pump.ProcessBatch();
        Assert.Equal(1, _pump.WaitingCount);

        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal(999, record.Inode);
        Assert.Equal(0, _pump.WaitingCount);
    }

    [Fact]
    public void ProcessBatch_SocketOfOtherPid_NotMatched()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Connect(5678, "1.2.3.4", 443));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        Assert.Empty(records);
        Assert.Equal(1, _pump.WaitingCount);
    }

    [Fact]
    public void ProcessBatch_SocketOfOtherPort_NotMatched()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Connect(1234, "1.2.3.4", 8443));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        Assert.Empty(records);
    }

    [Fact]
    public void ProcessBatch_NoEvents_ProcNotRead()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));

        _pump.ProcessBatch();

        Assert.Equal(0, _proc.ReadCount);
    }

    [Fact]
    public void ProcessBatch_ConnectedUdpSocket_Matched()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/udp", Line("0501A8C0:9C40", "08080808:0035", "999"));
        _source.Enqueue(Connect(1234, "8.8.8.8", 53));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Udp, record.Type);
        Assert.Equal(999, record.Inode);
    }

    [Fact]
    public void ProcessBatch_CountersTrackEvents()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Connect(1234, "1.2.3.4", 443));
        _pump.MatchTimeout = TimeSpan.Zero;
        _source.Enqueue(Connect(4321, "5.6.7.8", 80, "wget"));

        _pump.ProcessBatch();
        _pump.ConsumePending();

        Assert.Equal(2, _pump.TotalEvents);
        Assert.Equal(1, _pump.TotalMatched);
        Assert.Equal(1, _pump.TotalEphemeral);
    }

    [Fact]
    public void ProcessBatch_EventInode_SocketMatchedByInode()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(new EbpfConnectEvent(
            1234,
            IPAddress.Parse("9.9.9.9"),
            9999,
            "firefox",
            Fd: 7,
            Inode: 999));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal(999, record.Inode);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), record.RemoteAddress);
    }

    [Fact]
    public void ConsumePending_ClearsQueue()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Connect(1234, "1.2.3.4", 443));
        _pump.ProcessBatch();

        var first = _pump.ConsumePending();
        var second = _pump.ConsumePending();

        Assert.Single(first);
        Assert.Empty(second);
    }

    [Fact]
    public void MatchSocket_ListeningSocket_Ignored()
    {
        var sockets = new List<ConnectionRecord>
        {
            new(1234, "firefox", "/usr/bin/firefox", ConnectionType.Tcp,
                IPAddress.Any, 8080, IPAddress.Any, 0, TcpState.Listen, 999)
        };

        var match = EbpfConnectPump.MatchSocket(sockets, Connect(1234, "1.2.3.4", 443));

        Assert.Null(match);
    }

    private sealed class FakeConnectSource : IEbpfConnectSource
    {
        private readonly Queue<EbpfConnectEvent> _events = new();

        public void Enqueue(EbpfConnectEvent parsed)
        {
            _events.Enqueue(parsed);
        }

        public IReadOnlyList<EbpfConnectEvent> DrainConnects()
        {
            var events = new List<EbpfConnectEvent>();
            while (_events.TryDequeue(out var parsed))
            {
                events.Add(parsed);
            }
            return events;
        }
    }

    private sealed class FakeProc : IProcFileSystem
    {
        private readonly Dictionary<string, string[]> _files = new();
        private readonly Dictionary<string, string> _links = new();
        private readonly Dictionary<string, string[]> _directories = new();

        public int ReadCount { get; private set; }

        public void AddFile(string path, params string[] lines) => _files[path] = lines;

        public void AddLink(string path, string target) => _links[path] = target;

        public void AddDirectory(string path, params string[] entryNames) => _directories[path] = entryNames;

        public bool FileExists(string path) => _files.ContainsKey(path);

        public bool DirectoryExists(string path) => _directories.ContainsKey(path);

        public IEnumerable<string> ReadLines(string path)
        {
            ReadCount++;
            return _files.TryGetValue(path, out var lines) ? lines : Array.Empty<string>();
        }

        public string? ReadLink(string path) => _links.TryGetValue(path, out var target) ? target : null;

        public IReadOnlyList<string> ListEntryNames(string path) =>
            _directories.TryGetValue(path, out var names) ? names : Array.Empty<string>();
    }
}
