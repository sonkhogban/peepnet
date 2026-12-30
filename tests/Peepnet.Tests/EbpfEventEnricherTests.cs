using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class EbpfEventEnricherTests
{
    private readonly FakeProcFileSystem _proc = new();

    private EbpfEventEnricher Enricher(Func<int, string?>? containerIdLookup = null) =>
        new(_proc, "/proc", containerIdLookup);

    private static string Line(string local, string remote, string state, string inode) =>
        $"  30: {local} {remote} {state} 00000000:00000000 02:0007C1D8 00000000     0        0 {inode} 1 0000000000000000 0";

    private static EbpfConnectEvent Event(
        int pid = 15214,
        string remote = "8.8.8.8",
        int port = 53,
        string name = ".NET TP Worker",
        int fd = 5) =>
        new(pid, IPAddress.Parse(remote), port, name, fd);

    private void BuildNslookupProc(int pid = 15214, int fd = 5, long inode = 999)
    {
        _proc.AddDirectory("/proc", pid.ToString());
        _proc.AddFile($"/proc/{pid}/comm", "nslookup");
        _proc.AddLink($"/proc/{pid}/exe", "/usr/bin/nslookup");
        _proc.AddLink($"/proc/{pid}/fd/{fd}", $"socket:[{inode}]");
    }

    [Fact]
    public void Enrich_AliveUdpProcess_AllFieldsRead()
    {
        BuildNslookupProc();
        _proc.AddFile("/proc/15214/net/udp", Line("020011AC:9C40", "08080808:0035", "07", "999"));

        var enriched = Enricher().Enrich(Event());

        Assert.Equal("nslookup", enriched.ProcessName);
        Assert.Equal("/usr/bin/nslookup", enriched.ProcessPath);
        Assert.Equal(999, enriched.Inode);
        Assert.Equal(ConnectionType.Udp, enriched.SocketType);
        Assert.Equal(IPAddress.Parse("172.17.0.2"), enriched.LocalAddress);
        Assert.Equal(40000, enriched.LocalPort);
        Assert.Null(enriched.State);
    }

    [Fact]
    public void Enrich_TcpSocket_StateFromTable()
    {
        BuildNslookupProc();
        _proc.AddFile("/proc/15214/net/tcp", Line("020011AC:9C40", "04030201:01BB", "01", "999"));

        var enriched = Enricher().Enrich(Event(remote: "1.2.3.4", port: 443));

        Assert.Equal(ConnectionType.Tcp, enriched.SocketType);
        Assert.Equal(TcpState.Established, enriched.State);
    }

    [Fact]
    public void Enrich_ContainerLookup_CalledForPid()
    {
        BuildNslookupProc();
        var lookedUp = new List<int>();
        var enricher = Enricher(pid =>
        {
            lookedUp.Add(pid);
            return null;
        });

        enricher.Enrich(Event(pid: 15214));
        enricher.Enrich(Event(pid: 15215, fd: 0));

        Assert.Equal(new List<int> { 15214, 15215 }, lookedUp);
    }

    [Fact]
    public void Enrich_ContainerLookupThrows_EventSurvives()
    {
        BuildNslookupProc();
        _proc.AddFile("/proc/15214/net/udp", Line("020011AC:9C40", "08080808:0035", "07", "999"));

        var enriched = Enricher(_ => throw new InvalidOperationException()).Enrich(Event());

        Assert.Equal("nslookup", enriched.ProcessName);
        Assert.Equal(999, enriched.Inode);
    }

    [Fact]
    public void Enrich_DeadProcess_EventUnchanged()
    {
        var parsed = Event();

        var enriched = Enricher().Enrich(parsed);

        Assert.Equal(parsed, enriched);
    }

    [Fact]
    public void Enrich_FdNotSocket_NoSocketFields()
    {
        _proc.AddDirectory("/proc", "15214");
        _proc.AddFile("/proc/15214/comm", "nslookup");
        _proc.AddLink("/proc/15214/fd/5", "/dev/null");
        _proc.AddFile("/proc/15214/net/tcp", Line("020011AC:9C40", "04030201:01BB", "01", "999"));

        var enriched = Enricher().Enrich(Event());

        Assert.Equal("nslookup", enriched.ProcessName);
        Assert.Equal(0, enriched.Inode);
        Assert.Null(enriched.SocketType);
        Assert.Null(enriched.LocalAddress);
    }

    [Fact]
    public void Enrich_Ipv6Remote_UsesIpv6Tables()
    {
        BuildNslookupProc();
        _proc.AddFile("/proc/15214/net/udp6", Line("020011AC:9C40", "08080808:0035", "07", "999"));

        var enriched = Enricher().Enrich(Event(remote: "2001:db8::1"));

        Assert.Equal(ConnectionType.Udp, enriched.SocketType);
        Assert.Equal(999, enriched.Inode);
    }
}
