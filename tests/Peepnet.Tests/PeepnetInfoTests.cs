using Peepnet.Core;

namespace Peepnet.Tests;

public class PeepnetInfoTests
{
    [Fact]
    public void Version_MatchesSemVer()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+$", PeepnetInfo.Version);
    }
}
