using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public class ProcProcessScannerTests
{
    private static FakeProcFileSystem BuildFirefoxProc()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "1234");
        fileSystem.AddFile("/proc/1234/comm", "firefox");
        fileSystem.AddLink("/proc/1234/exe", "/usr/bin/firefox");
        fileSystem.AddDirectory("/proc/1234/fd", "0", "1", "7");
        fileSystem.AddLink("/proc/1234/fd/0", "/dev/null");
        fileSystem.AddLink("/proc/1234/fd/1", "pipe:[55]");
        fileSystem.AddLink("/proc/1234/fd/7", "socket:[999]");
        return fileSystem;
    }

    [Fact]
    public void Scan_MapsSocketInodesToProcess()
    {
        var fileSystem = BuildFirefoxProc();

        var map = new ProcProcessScanner(fileSystem, "/proc").Scan();

        var process = Assert.Single(map.Values);
        Assert.Equal(999, Assert.Single(map.Keys));
        Assert.Equal(1234, process.Pid);
        Assert.Equal("firefox", process.Name);
        Assert.Equal("/usr/bin/firefox", process.Path);
    }

    [Fact]
    public void Scan_IgnoresNonNumericEntries()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "self", "thread-self", "1234");
        fileSystem.AddFile("/proc/1234/comm", "firefox");
        fileSystem.AddDirectory("/proc/1234/fd", "7");
        fileSystem.AddLink("/proc/1234/fd/7", "socket:[999]");

        var map = new ProcProcessScanner(fileSystem, "/proc").Scan();

        Assert.Equal(999, Assert.Single(map.Keys));
    }

    [Fact]
    public void Scan_NameFallsBackToExeBasename()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "77");
        fileSystem.AddLink("/proc/77/exe", "/usr/bin/python3.11");
        fileSystem.AddDirectory("/proc/77/fd", "3");
        fileSystem.AddLink("/proc/77/fd/3", "socket:[11]");

        var map = new ProcProcessScanner(fileSystem, "/proc").Scan();

        Assert.Equal("python3.11", Assert.Single(map.Values).Name);
    }

    [Fact]
    public void Scan_SkipsPidWithoutFdDirectory()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "2");
        fileSystem.AddFile("/proc/2/comm", "kthreadd");

        var map = new ProcProcessScanner(fileSystem, "/proc").Scan();

        Assert.Empty(map);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pipe:[55]")]
    [InlineData("socket:[x]")]
    [InlineData("socket:[0]")]
    [InlineData("socket:[")]
    public void ParseSocketInode_InvalidLinks_ReturnNull(string? link)
    {
        Assert.Null(ProcProcessScanner.ParseSocketInode(link));
    }

    [Theory]
    [InlineData("socket:[42]", 42)]
    [InlineData("socket:[999999999999]", 999999999999)]
    public void ParseSocketInode_ValidLinks_ReturnInode(string link, long expected)
    {
        Assert.Equal(expected, ProcProcessScanner.ParseSocketInode(link));
    }
}
