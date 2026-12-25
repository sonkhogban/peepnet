using System.Net;
using Peepnet.App;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class ContainerScanThrottleTests
{
    private static ConnectionRecord Record(long inode) =>
        new(1, "docker", "/usr/bin/dockerd", ConnectionType.Tcp,
            IPAddress.Loopback, 1, IPAddress.Parse("8.8.8.8"), 53, TcpState.Established, inode);

    [Fact]
    public void FirstTick_ScansAndReturnsResult()
    {
        var scanCount = 0;
        var throttle = new ContainerScanThrottle(() => { scanCount++; return new[] { Record(1) }; });

        var result = throttle.Tick();

        Assert.Equal(1, scanCount);
        var record = Assert.Single(result);
        Assert.Equal(1, record.Inode);
    }

    [Fact]
    public void BetweenScans_ReturnsCachedListWithoutScan()
    {
        var scanCount = 0;
        IReadOnlyList<ConnectionRecord> scanned = new[] { Record(1) };
        var throttle = new ContainerScanThrottle(() => { scanCount++; return scanned; });

        throttle.Tick();
        for (var i = 2; i <= 10; i++)
        {
            var cached = throttle.Tick();
            Assert.Same(scanned, cached);
        }

        Assert.Equal(1, scanCount);
    }

    [Fact]
    public void NextPeriod_ScansAgain()
    {
        var scanCount = 0;
        IReadOnlyList<ConnectionRecord> first = new[] { Record(1) };
        IReadOnlyList<ConnectionRecord> second = new[] { Record(2) };
        var current = first;
        var throttle = new ContainerScanThrottle(() => { scanCount++; return current; });

        throttle.Tick();
        current = second;
        var result = throttle.Tick();

        Assert.Same(first, result);
        for (var i = 3; i <= 11; i++)
        {
            result = throttle.Tick();
        }

        Assert.Equal(2, scanCount);
        Assert.Same(second, result);
        Assert.Equal(2, Assert.Single(result).Inode);
    }

    [Fact]
    public void EmptyScanResult_IsCachedAsIs()
    {
        var scanCount = 0;
        IReadOnlyList<ConnectionRecord> scanned = Array.Empty<ConnectionRecord>();
        var throttle = new ContainerScanThrottle(() => { scanCount++; return scanned; });

        throttle.Tick();
        var cached = throttle.Tick();

        Assert.Equal(1, scanCount);
        Assert.Same(scanned, cached);
        Assert.Empty(cached);
    }

    [Fact]
    public void ScanEveryTicksOne_ScansEveryTick()
    {
        var scanCount = 0;
        var throttle = new ContainerScanThrottle(() => { scanCount++; return new[] { Record(1) }; }, scanEveryTicks: 1);

        throttle.Tick();
        throttle.Tick();
        throttle.Tick();

        Assert.Equal(3, scanCount);
    }

    [Fact]
    public void ThirtyTicks_ThreeScans()
    {
        var scanCount = 0;
        var throttle = new ContainerScanThrottle(() => { scanCount++; return new[] { Record(1) }; });

        for (var i = 0; i < 30; i++)
        {
            throttle.Tick();
        }

        Assert.Equal(3, scanCount);
    }

    [Fact]
    public void ScanEveryTicksBelowOne_Rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ContainerScanThrottle(() => Array.Empty<ConnectionRecord>(), 0));
    }
}
