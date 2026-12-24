using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public class ConnectionScannerTests
{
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

    [Fact]
    public void Scan_TcpEstablished_ReturnsRecordWithProcessAndEndpoints()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(1234, record.Pid);
        Assert.Equal("firefox", record.ProcessName);
        Assert.Equal("/usr/bin/firefox", record.ProcessPath);
        Assert.Equal(ConnectionType.Tcp, record.Type);
        Assert.Equal(IPAddress.Parse("127.0.0.1"), record.LocalAddress);
        Assert.Equal(50000, record.LocalPort);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), record.RemoteAddress);
        Assert.Equal(443, record.RemotePort);
        Assert.Equal(TcpState.Established, record.State);
        Assert.True(record.HasRemote);
        Assert.Equal(999, record.Inode);
    }

    [Fact]
    public void Scan_Tcp6_Ipv4MappedRemote()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile(
            "/proc/net/tcp6",
            Line("00000000000000000000000001000000:14FB", "0000000000000000FFFF000004030201:01BB", "01", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Tcp, record.Type);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), record.RemoteAddress);
    }

    [Fact]
    public void Scan_TcpListen_IncludedWithListenState()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "00000000:0000", "0A", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(TcpState.Listen, record.State);
        Assert.False(record.HasRemote);
    }

    [Fact]
    public void Scan_TcpTimeWaitWithOwner_Included()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "06", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(TcpState.TimeWait, record.State);
    }

    [Fact]
    public void Scan_UdpUnconnected_IncludedWithoutRemote()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/udp", Line("0100007F:C350", "00000000:0000", "07", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Udp, record.Type);
        Assert.Null(record.State);
        Assert.False(record.HasRemote);
    }

    [Fact]
    public void Scan_UdpConnected_HasRemote()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "1234");
        fileSystem.AddFile("/proc/1234/comm", "firefox");
        fileSystem.AddLink("/proc/1234/exe", "/usr/bin/firefox");
        fileSystem.AddDirectory("/proc/1234/fd", "9");
        fileSystem.AddLink("/proc/1234/fd/9", "socket:[200]");
        fileSystem.AddFile("/proc/net/udp", Line("0100007F:C350", "08080808:0035", "01", "200"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Udp, record.Type);
        Assert.Equal(IPAddress.Parse("8.8.8.8"), record.RemoteAddress);
        Assert.Equal(53, record.RemotePort);
        Assert.True(record.HasRemote);
    }

    [Fact]
    public void Scan_RawSocketWithRemote_IcmpRecord()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/raw", Line("00000000:0000", "08080808:0000", "07", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Icmp, record.Type);
        Assert.Null(record.State);
        Assert.Equal(IPAddress.Parse("8.8.8.8"), record.RemoteAddress);
        Assert.Equal(0, record.RemotePort);
        Assert.True(record.HasRemote);
        Assert.Equal(IPAddress.Any, record.LocalAddress);
        Assert.Equal(0, record.LocalPort);
    }

    [Fact]
    public void Scan_IcmpTable_PingSocketWithRemote_IcmpRecord()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/icmp", Line("00000000:1C9F", "08080808:0000", "01", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Icmp, record.Type);
        Assert.Equal("firefox", record.ProcessName);
        Assert.Equal(IPAddress.Any, record.LocalAddress);
        Assert.Equal(7327, record.LocalPort);
        Assert.Equal(IPAddress.Parse("8.8.8.8"), record.RemoteAddress);
        Assert.Equal(0, record.RemotePort);
        Assert.True(record.HasRemote);
    }

    [Fact]
    public void Scan_Icmp6Table_PingSocket_IcmpRecord()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile(
            "/proc/net/icmp6",
            Line("00000000000000000000000000000000:0000", "0000000000000000FFFF000008080808:0000", "01", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Icmp, record.Type);
        Assert.Equal(IPAddress.Parse("8.8.8.8"), record.RemoteAddress);
        Assert.True(record.HasRemote);
    }

    [Fact]
    public void Scan_IcmpTableUnconnected_NoRemote()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/icmp", Line("00000000:1C9F", "00000000:0000", "01", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.False(record.HasRemote);
    }

    [Fact]
    public void Scan_RawSocketUnconnected_NoRemote()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/raw", Line("00000000:0000", "00000000:0000", "07", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Icmp, record.Type);
        Assert.False(record.HasRemote);
    }

    [Fact]
    public void Scan_Raw6_Ipv4MappedRemote_IcmpRecord()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile(
            "/proc/net/raw6",
            Line("00000000000000000000000000000000:0000", "0000000000000000FFFF000008080808:0000", "07", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        var record = Assert.Single(records);
        Assert.Equal(ConnectionType.Icmp, record.Type);
        Assert.Equal(IPAddress.Parse("8.8.8.8"), record.RemoteAddress);
        Assert.True(record.HasRemote);
    }

    [Fact]
    public void Scan_SkipsSocketWithoutOwnerProcess()
    {
        var fileSystem = BuildFirefoxProc();
        fileSystem.AddFile("/proc/net/tcp", Line("0100007F:C350", "04030201:01BB", "01", "12345"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        Assert.Empty(records);
    }

    [Fact]
    public void Scan_MultipleStates_CountedTogether()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "1234");
        fileSystem.AddFile("/proc/1234/comm", "firefox");
        fileSystem.AddLink("/proc/1234/exe", "/usr/bin/firefox");
        fileSystem.AddDirectory("/proc/1234/fd", "7", "8", "9");
        fileSystem.AddLink("/proc/1234/fd/7", "socket:[777]");
        fileSystem.AddLink("/proc/1234/fd/8", "socket:[888]");
        fileSystem.AddLink("/proc/1234/fd/9", "socket:[999]");
        fileSystem.AddFile(
            "/proc/net/tcp",
            Line("0100007F:C350", "00000000:0000", "0A", "777"),
            Line("0100007F:C350", "04030201:01BB", "06", "888"),
            Line("0100007F:C350", "04030201:01BB", "01", "999"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        Assert.Equal(3, records.Count);
        Assert.Contains(records, r => r.State == TcpState.Listen);
        Assert.Contains(records, r => r.State == TcpState.TimeWait);
        Assert.Contains(records, r => r.State == TcpState.Established);
    }

    [Fact]
    public void Scan_MultipleProcesses()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "1234", "5678");
        fileSystem.AddFile("/proc/1234/comm", "firefox");
        fileSystem.AddLink("/proc/1234/exe", "/usr/bin/firefox");
        fileSystem.AddDirectory("/proc/1234/fd", "7");
        fileSystem.AddLink("/proc/1234/fd/7", "socket:[999]");
        fileSystem.AddFile("/proc/5678/comm", "ssh");
        fileSystem.AddLink("/proc/5678/exe", "/usr/bin/ssh");
        fileSystem.AddDirectory("/proc/5678/fd", "3");
        fileSystem.AddLink("/proc/5678/fd/3", "socket:[888]");
        fileSystem.AddFile(
            "/proc/net/tcp",
            Line("0100007F:C350", "04030201:01BB", "01", "999"),
            Line("0100007F:C351", "04030201:0016", "01", "888"));

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        Assert.Equal(2, records.Count);
        Assert.Contains(records, r => r.Pid == 1234 && r.Inode == 999);
        Assert.Contains(records, r => r.Pid == 5678 && r.Inode == 888);
    }

    [Fact]
    public void Scan_MissingNetTables_ReturnsEmpty()
    {
        var fileSystem = BuildFirefoxProc();

        var records = new ConnectionScanner(fileSystem, "/proc").Scan();

        Assert.Empty(records);
    }
}
