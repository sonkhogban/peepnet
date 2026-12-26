using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class ContainerCgroupsTests
{
    private const string FullId = "3f9a2c1b8e7d4c2a9b8d7e6f5a4b3c2d1e0f9a8b7c6d5e4f3a2b1c0d9e8f7a6b";

    [Theory]
    [InlineData("0::/system.slice/docker-" + FullId + ".scope")]
    [InlineData("11:cpuset:/docker/" + FullId)]
    [InlineData("9:net_cls:/docker/" + FullId + "/init")]
    public void ParseId_DockerLines_ReturnsLowercaseId(string line)
    {
        Assert.Equal(FullId, ContainerCgroups.ParseId(line));
    }

    [Theory]
    [InlineData("0::/system.slice/docker.service")]
    [InlineData("0::/system.slice/systemd-resolved.service")]
    [InlineData("11:cpuset:/")]
    [InlineData("0::/user.slice/user-1000.slice/session-2.scope")]
    public void ParseId_NonContainerLines_ReturnsNull(string line)
    {
        Assert.Null(ContainerCgroups.ParseId(line));
    }

    [Fact]
    public void ParseId_ShortId_ReturnsNull()
    {
        Assert.Null(ContainerCgroups.ParseId("0::/system.slice/docker-" + FullId[..63] + ".scope"));
    }

    [Fact]
    public void ParseId_UppercaseId_Lowered()
    {
        Assert.Equal(FullId, ContainerCgroups.ParseId("0::/system.slice/docker-" + FullId.ToUpperInvariant() + ".scope"));
    }

    [Fact]
    public void GetContainerId_ContainerProcess_ReturnsId()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "15214");
        fileSystem.AddFile("/proc/15214/cgroup", "0::/system.slice/docker-" + FullId + ".scope");
        var cgroups = new ContainerCgroups(fileSystem);

        Assert.Equal(FullId, cgroups.GetContainerId(15214));
    }

    [Fact]
    public void GetContainerId_HostProcess_ReturnsNull()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "768");
        fileSystem.AddFile("/proc/768/cgroup", "0::/system.slice/NetworkManager.service");
        var cgroups = new ContainerCgroups(fileSystem);

        Assert.Null(cgroups.GetContainerId(768));
    }

    [Fact]
    public void GetContainerId_MissingCgroup_ReturnsNull()
    {
        var cgroups = new ContainerCgroups(new FakeProcFileSystem());

        Assert.Null(cgroups.GetContainerId(100));
    }

    [Fact]
    public void GetContainerId_NonPositivePid_ReturnsNull()
    {
        Assert.Null(new ContainerCgroups(new FakeProcFileSystem()).GetContainerId(0));
    }

    [Fact]
    public void GetContainerId_ResultCachedUntilLifetime()
    {
        var fileSystem = new FakeProcFileSystem();
        fileSystem.AddDirectory("/proc", "15214");
        fileSystem.AddFile("/proc/15214/cgroup", "0::/system.slice/docker-" + FullId + ".scope");
        var now = DateTimeOffset.UnixEpoch;
        var cgroups = new ContainerCgroups(fileSystem, clock: () => now);

        Assert.Equal(FullId, cgroups.GetContainerId(15214));

        fileSystem.AddFile("/proc/15214/cgroup", "0::/user.slice/session.scope");
        now += ContainerCgroups.DefaultLifetime - TimeSpan.FromSeconds(1);
        Assert.Equal(FullId, cgroups.GetContainerId(15214));

        now += TimeSpan.FromSeconds(2);
        Assert.Null(cgroups.GetContainerId(15214));
    }
}
