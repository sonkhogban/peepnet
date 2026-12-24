using System.Net;
using Peepnet.App;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class ContainerFlowSourceTests
{
    private sealed class FakeProc : IProcFileSystem
    {
        private readonly Dictionary<string, string[]> _files = new();

        public void AddFile(string path, params string[] lines) => _files[path] = lines;

        public bool FileExists(string path) => _files.ContainsKey(path);

        public bool DirectoryExists(string path) => false;

        public IEnumerable<string> ReadLines(string path) =>
            _files.TryGetValue(path, out var lines) ? lines : Array.Empty<string>();

        public string? ReadLink(string path) => null;

        public IReadOnlyList<string> ListEntryNames(string path) => Array.Empty<string>();
    }

    private static InterfaceSnapshot Bridge(string name, string network, int prefix) =>
        new(name, false, new[] { new InterfaceNetwork(InterfaceSnapshotReader.NetworkOf(IPAddress.Parse(network), prefix), prefix) }, false);

    private static InterfaceSnapshot Eth0() =>
        new("eth0", false, new[] { new InterfaceNetwork(InterfaceSnapshotReader.NetworkOf(IPAddress.Parse("10.0.2.15"), 24), 24) }, true);

    private static void AddFlow(FakeProc proc, string line) =>
        proc.AddFile("/proc/net/nf_conntrack", line);

    private const string OutgoingFlow =
        "ipv4 2 tcp 6 90 ESTABLISHED src=172.17.0.2 dst=140.82.121.4 sport=45124 dport=443 "
        + "src=140.82.121.4 dst=172.17.0.2 sport=443 dport=45124 [ASSURED] mark=0 use=2";

    [Fact]
    public void Scan_OutgoingFlowOfKnownContainer_NamedRow()
    {
        var proc = new FakeProc();
        AddFlow(proc, OutgoingFlow);
        var source = new ContainerFlowSource(proc);
        source.UpdateInterfaces(new[] { Bridge("docker0", "172.17.0.1", 16), Eth0() });
        source.UpdateNames(new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("172.17.0.2")] = "web"
        });

        var records = source.Scan();

        var record = Assert.Single(records);
        Assert.Equal("Docker: web", record.ProcessName);
        Assert.Equal(0, record.Pid);
        Assert.Equal(IPAddress.Parse("172.17.0.2"), record.LocalAddress);
        Assert.Equal(45124, record.LocalPort);
        Assert.Equal(IPAddress.Parse("140.82.121.4"), record.RemoteAddress);
        Assert.Equal(443, record.RemotePort);
        Assert.Equal(TcpState.Established, record.State);
        Assert.NotNull(record.FlowKey);
    }

    [Fact]
    public void Scan_OutgoingFlowOfUnknownContainer_UnnamedRow()
    {
        var proc = new FakeProc();
        AddFlow(proc, OutgoingFlow);
        var source = new ContainerFlowSource(proc);
        source.UpdateInterfaces(new[] { Bridge("docker0", "172.17.0.1", 16) });

        var records = source.Scan();

        var record = Assert.Single(records);
        Assert.Equal("Docker: ?", record.ProcessName);
    }

    [Fact]
    public void Scan_HostFlow_Skipped()
    {
        var proc = new FakeProc();
        AddFlow(proc,
            "ipv4 2 tcp 6 90 ESTABLISHED src=10.0.2.15 dst=140.82.121.4 sport=50000 dport=443 "
            + "src=140.82.121.4 dst=10.0.2.15 sport=443 dport=50000 [ASSURED] mark=0 use=1");
        var source = new ContainerFlowSource(proc);
        source.UpdateInterfaces(new[] { Bridge("docker0", "172.17.0.1", 16), Eth0() });

        Assert.Empty(source.Scan());
    }

    [Fact]
    public void Scan_IncomingPublishedPortFlow_ContainerIsLocal()
    {
        var proc = new FakeProc();
        AddFlow(proc,
            "ipv4 2 tcp 6 90 ESTABLISHED src=203.0.113.9 dst=10.0.2.15 sport=53000 dport=8080 "
            + "src=172.17.0.3 dst=203.0.113.9 sport=80 dport=53000 [ASSURED] mark=0 use=1");
        var source = new ContainerFlowSource(proc);
        source.UpdateInterfaces(new[] { Bridge("docker0", "172.17.0.1", 16), Eth0() });
        source.UpdateNames(new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("172.17.0.3")] = "site"
        });

        var records = source.Scan();

        var record = Assert.Single(records);
        Assert.Equal("Docker: site", record.ProcessName);
        Assert.Equal(IPAddress.Parse("172.17.0.3"), record.LocalAddress);
        Assert.Equal(80, record.LocalPort);
        Assert.Equal(IPAddress.Parse("203.0.113.9"), record.RemoteAddress);
        Assert.Equal(53000, record.RemotePort);
    }

    [Fact]
    public void Scan_CustomBridgeNetwork_Recognized()
    {
        var proc = new FakeProc();
        AddFlow(proc,
            "ipv4 2 tcp 6 90 ESTABLISHED src=172.18.0.2 dst=1.1.1.1 sport=40000 dport=853 "
            + "src=1.1.1.1 dst=172.18.0.2 sport=853 dport=40000 [ASSURED] mark=0 use=1");
        var source = new ContainerFlowSource(proc);
        source.UpdateInterfaces(new[] { Bridge("br-abc123", "172.18.0.1", 16) });
        source.UpdateNames(new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("172.18.0.2")] = "mail"
        });

        var records = source.Scan();

        Assert.Equal("Docker: mail", Assert.Single(records).ProcessName);
    }

    [Fact]
    public void Scan_NoBridges_Empty()
    {
        var proc = new FakeProc();
        AddFlow(proc, OutgoingFlow);
        var source = new ContainerFlowSource(proc);
        source.UpdateInterfaces(new[] { Eth0() });

        Assert.Empty(source.Scan());
    }

    [Fact]
    public void Scan_NoConntrackFile_EmptyAndUnavailable()
    {
        var source = new ContainerFlowSource(new FakeProc());

        Assert.Empty(source.Scan());
        Assert.False(source.IsConntrackAvailable);
    }

    [Fact]
    public void Scan_NoInterfaces_NoDockerNames_StillUnavailableByNames()
    {
        var proc = new FakeProc();
        AddFlow(proc, OutgoingFlow);
        var source = new ContainerFlowSource(proc);
        source.UpdateInterfaces(new[] { Bridge("docker0", "172.17.0.1", 16) });

        var records = source.Scan();

        Assert.Equal("Docker: ?", Assert.Single(records).ProcessName);
    }
}
