using System.Net;
using Peepnet.App;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class ConntrackFlowPumpTests : IDisposable
{
    private readonly FakeProc _proc = new();
    private readonly FakeEventSource _source = new();
    private readonly ConntrackFlowPump _pump;

    public ConntrackFlowPumpTests()
    {
        _pump = new ConntrackFlowPump(_source, _proc);
    }

    public void Dispose()
    {
        _pump.Dispose();
    }

    private static string Line(string local, string remote, string inode) =>
        $"  30: {local} {remote} 01 00000000:00000000 02:0007C1D8 00000000     0        0 {inode} 1 0000000000000000 0";

    private static ConntrackFlow Flow(
        ConnectionType type,
        IPAddress source, int sourcePort,
        IPAddress destination, int destinationPort)
    {
        return new ConntrackFlow(
            type,
            source, sourcePort, destination, destinationPort,
            destination, destinationPort, source, sourcePort,
            type == ConnectionType.Tcp ? TcpState.Established : null);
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
    public void ProcessBatch_OutgoingTcpFlow_RecordWithProcess()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Flow(
            ConnectionType.Tcp,
            IPAddress.Parse("192.168.1.5"), 40000,
            IPAddress.Parse("1.2.3.4"), 443));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        var record = Assert.Single(records);
        Assert.Equal("firefox", record.ProcessName);
        Assert.Equal(999, record.Inode);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), record.RemoteAddress);
        Assert.Equal(443, record.RemotePort);
    }

    [Fact]
    public void ProcessBatch_InboundTcpFlow_MatchedByReversedDirection()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Flow(
            ConnectionType.Tcp,
            IPAddress.Parse("1.2.3.4"), 443,
            IPAddress.Parse("192.168.1.5"), 40000));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        Assert.Single(records);
    }

    [Fact]
    public void ProcessBatch_FlowWithoutSocket_Dropped()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp");
        _source.Enqueue(Flow(
            ConnectionType.Tcp,
            IPAddress.Parse("192.168.1.5"), 40000,
            IPAddress.Parse("1.2.3.4"), 443));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        Assert.Empty(records);
    }

    [Fact]
    public void ProcessBatch_IcmpFlow_Skipped()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/icmp", Line("00000000:1C9F", "08080808:0000", "999"));
        _source.Enqueue(Flow(
            ConnectionType.Icmp,
            IPAddress.Parse("192.168.1.5"), 0,
            IPAddress.Parse("8.8.8.8"), 0));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        Assert.Empty(records);
    }

    [Fact]
    public void ProcessBatch_ConnectedUdpFlow_Matched()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/udp", Line("0501A8C0:9C40", "08080808:0035", "999"));
        _source.Enqueue(Flow(
            ConnectionType.Udp,
            IPAddress.Parse("192.168.1.5"), 40000,
            IPAddress.Parse("8.8.8.8"), 53));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        Assert.Single(records);
    }

    [Fact]
    public void ProcessBatch_UnconnectedUdpSocket_FlowNotMatched()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/udp", Line("0501A8C0:9C40", "00000000:0000", "999"));
        _source.Enqueue(Flow(
            ConnectionType.Udp,
            IPAddress.Parse("192.168.1.5"), 40000,
            IPAddress.Parse("8.8.8.8"), 53));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        Assert.Empty(records);
    }

    [Fact]
    public void ProcessBatch_NoFlows_ProcNotRead()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));

        _pump.ProcessBatch();
        var records = _pump.ConsumePending();

        Assert.Empty(records);
        Assert.Equal(0, _proc.ReadCount);
    }

    [Fact]
    public void ProcessBatch_FlowsPresent_ProcRead()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Flow(
            ConnectionType.Tcp,
            IPAddress.Parse("192.168.1.5"), 40000,
            IPAddress.Parse("1.2.3.4"), 443));

        _pump.ProcessBatch();

        Assert.True(_proc.ReadCount > 0);
    }

    [Fact]
    public void ConsumePending_ClearsQueue()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Flow(
            ConnectionType.Tcp,
            IPAddress.Parse("192.168.1.5"), 40000,
            IPAddress.Parse("1.2.3.4"), 443));
        _pump.ProcessBatch();

        var first = _pump.ConsumePending();
        var second = _pump.ConsumePending();

        Assert.Single(first);
        Assert.Empty(second);
    }

    [Fact]
    public void ProcessBatch_CountersTrackEventsAndRecords()
    {
        BuildFirefoxProc();
        _proc.AddFile("/proc/net/tcp", Line("0501A8C0:9C40", "04030201:01BB", "999"));
        _source.Enqueue(Flow(
            ConnectionType.Tcp,
            IPAddress.Parse("192.168.1.5"), 40000,
            IPAddress.Parse("1.2.3.4"), 443));
        _source.Enqueue(Flow(
            ConnectionType.Udp,
            IPAddress.Parse("192.168.1.5"), 40001,
            IPAddress.Parse("8.8.8.8"), 53));
        _pump.ProcessBatch();
        _pump.ConsumePending();

        Assert.Equal(2, _pump.TotalEvents);
        Assert.Equal(1, _pump.TotalRecords);
        Assert.Equal(0, _pump.TotalLost);
    }

    private sealed class FakeEventSource : IConntrackEventSource
    {
        private readonly Queue<ConntrackFlow> _flows = new();

        public void Enqueue(ConntrackFlow flow)
        {
            _flows.Enqueue(flow);
        }

        public IReadOnlyList<ConntrackFlow> DrainNewFlows()
        {
            var flows = new List<ConntrackFlow>();
            while (_flows.TryDequeue(out var flow))
            {
                flows.Add(flow);
            }
            return flows;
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
