using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public class ConnectionTrackerTests
{
    private static ConnectionRecord Record(long inode, int pid = 1234) =>
        new(
            pid,
            "firefox",
            "/usr/bin/firefox",
            ConnectionType.Tcp,
            IPAddress.Loopback,
            50000,
            IPAddress.Parse("1.2.3.4"),
            443,
            TcpState.Established,
            inode);

    [Fact]
    public void Track_FirstSnapshot_AllAppeared()
    {
        var tracker = new ConnectionTracker();

        var events = tracker.Track(new[] { Record(1), Record(2) });

        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Equal(ConnectionChange.Appeared, e.Change));
        Assert.Contains(events, e => e.Connection.Inode == 1);
        Assert.Contains(events, e => e.Connection.Inode == 2);
    }

    [Fact]
    public void Track_SameSnapshot_NoEvents()
    {
        var tracker = new ConnectionTracker();
        tracker.Track(new[] { Record(1), Record(2) });

        var events = tracker.Track(new[] { Record(1), Record(2) });

        Assert.Empty(events);
    }

    [Fact]
    public void Track_RemovedConnection_Disappeared()
    {
        var tracker = new ConnectionTracker();
        tracker.Track(new[] { Record(1), Record(2) });

        var events = tracker.Track(new[] { Record(1) });

        var disappeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Disappeared, disappeared.Change);
        Assert.Equal(2, disappeared.Connection.Inode);
    }

    [Fact]
    public void Track_NewConnection_Appeared()
    {
        var tracker = new ConnectionTracker();
        tracker.Track(new[] { Record(1) });

        var events = tracker.Track(new[] { Record(1), Record(3) });

        var appeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Appeared, appeared.Change);
        Assert.Equal(3, appeared.Connection.Inode);
    }

    [Fact]
    public void Track_ReappearedConnection_AppearedAgain()
    {
        var tracker = new ConnectionTracker();
        tracker.Track(new[] { Record(1) });
        tracker.Track(Array.Empty<ConnectionRecord>());

        var events = tracker.Track(new[] { Record(1) });

        var appeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Appeared, appeared.Change);
    }

    [Fact]
    public void Track_DuplicateInodeInSnapshot_CountedOnce()
    {
        var tracker = new ConnectionTracker();

        var events = tracker.Track(new[] { Record(1), Record(1) });

        var appeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Appeared, appeared.Change);
    }

    [Fact]
    public void Track_EmptySnapshot_EverythingDisappears()
    {
        var tracker = new ConnectionTracker();
        tracker.Track(new[] { Record(1), Record(2) });

        var events = tracker.Track(Array.Empty<ConnectionRecord>());

        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Equal(ConnectionChange.Disappeared, e.Change));
    }

    private static ConnectionRecord FlowRecord(string flowKey) =>
        new(
            0,
            "Docker: web",
            string.Empty,
            ConnectionType.Tcp,
            IPAddress.Parse("172.17.0.2"),
            50000,
            IPAddress.Parse("1.2.3.4"),
            443,
            TcpState.Established,
            0,
            flowKey);

    [Fact]
    public void Track_FlowsWithDifferentKeys_TrackedSeparately()
    {
        var tracker = new ConnectionTracker();

        var events = tracker.Track(new[] { FlowRecord("flow:1"), FlowRecord("flow:2") });

        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Equal(ConnectionChange.Appeared, e.Change));
    }

    [Fact]
    public void Track_SameFlowKey_NoDuplicateEvent()
    {
        var tracker = new ConnectionTracker();

        var events = tracker.Track(new[] { FlowRecord("flow:1"), FlowRecord("flow:1") });

        var appeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Appeared, appeared.Change);
    }

    [Fact]
    public void Track_FlowAndSocketRecordsWithZeroInode_DoNotCollide()
    {
        var tracker = new ConnectionTracker();

        var events = tracker.Track(new[] { Record(0), FlowRecord("flow:1") });

        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.Equal(ConnectionChange.Appeared, e.Change));
    }

    [Fact]
    public void Track_FlowDisappears_EventEmitted()
    {
        var tracker = new ConnectionTracker();
        tracker.Track(new[] { FlowRecord("flow:1") });

        var events = tracker.Track(Array.Empty<ConnectionRecord>());

        var disappeared = Assert.Single(events);
        Assert.Equal(ConnectionChange.Disappeared, disappeared.Change);
        Assert.Equal("Docker: web", disappeared.Connection.ProcessName);
    }
}
