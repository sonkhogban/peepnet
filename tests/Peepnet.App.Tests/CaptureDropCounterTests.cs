using SharpPcap;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class CaptureDropCounterTests
{
    private sealed class Statistics(uint received, uint dropped) : ICaptureStatistics
    {
        public uint ReceivedPackets { get; set; } = received;
        public uint DroppedPackets { get; set; } = dropped;
        public uint InterfaceDroppedPackets { get; set; }
    }

    [Fact]
    public void EmptyUpdate_KeepsZero()
    {
        var counter = new CaptureDropCounter();

        counter.Update(Array.Empty<ICaptureStatistics>());

        Assert.Equal(0, counter.Dropped);
    }

    [Fact]
    public void Update_SumsDropsAcrossDevices()
    {
        var counter = new CaptureDropCounter();

        counter.Update(new[] { new Statistics(100, 3), new Statistics(50, 2) });

        Assert.Equal(5, counter.Dropped);
    }

    [Fact]
    public void Update_GrowsWithNewReadings()
    {
        var counter = new CaptureDropCounter();

        counter.Update(new[] { new Statistics(100, 3) });
        counter.Update(new[] { new Statistics(200, 7) });

        Assert.Equal(7, counter.Dropped);
    }

    [Fact]
    public void Update_SmallerReading_DoesNotRollBack()
    {
        var counter = new CaptureDropCounter();

        counter.Update(new[] { new Statistics(200, 7) });
        counter.Update(new[] { new Statistics(100, 3) });

        Assert.Equal(7, counter.Dropped);
    }

    [Fact]
    public void Reset_ReturnsToZero()
    {
        var counter = new CaptureDropCounter();
        counter.Update(new[] { new Statistics(100, 3) });

        counter.Reset();
        counter.Update(new[] { new Statistics(100, 1) });

        Assert.Equal(1, counter.Dropped);
    }
}
