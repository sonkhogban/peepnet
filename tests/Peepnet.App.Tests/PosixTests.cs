using Peepnet.App;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class PosixTests
{
    [Theory]
    [InlineData(true, "/usr/lib/peepnet/", "pkexec peepnet")]
    [InlineData(false, "/usr/lib/peepnet/", "sudo -E ./Peepnet.App")]
    [InlineData(true, "/home/user/peepnet/", "sudo -E ./Peepnet.App")]
    [InlineData(true, "/usr/lib/peepnet-other/", "sudo -E ./Peepnet.App")]
    public void LaunchCommandFor_DependsOnInstallLocation(bool isLinux, string baseDirectory, string expected)
    {
        Assert.Equal(expected, Posix.LaunchCommandFor(isLinux, baseDirectory));
    }
}
