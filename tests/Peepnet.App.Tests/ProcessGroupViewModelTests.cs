using System.Net;
using Peepnet.App.ViewModels;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class ProcessGroupViewModelTests
{
    private static ConnectionRowViewModel Row(string processName, int pid, long inode)
    {
        var record = new ConnectionRecord(
            pid, processName, "/usr/bin/" + processName, ConnectionType.Tcp,
            IPAddress.Loopback, 1111, IPAddress.Parse("93.184.216.34"), 443,
            TcpState.Established, inode);
        return new ConnectionRowViewModel(record, DateTime.Now);
    }

    [Fact]
    public void HeaderTitle_ContainsProcessAndPid()
    {
        var group = new ProcessGroupViewModel("firefox", 42);

        Assert.Equal("firefox (PID 42)", group.HeaderTitle);
    }

    [Fact]
    public void HeaderTitle_WithoutPid_ShowsProcessOnly()
    {
        var group = new ProcessGroupViewModel("Docker: web", 0);

        Assert.Equal("Docker: web", group.HeaderTitle);
    }

    [Fact]
    public void AddRow_IncreasesCount()
    {
        var group = new ProcessGroupViewModel("firefox", 42);

        group.AddRow(Row("firefox", 42, 1));
        group.AddRow(Row("firefox", 42, 2));

        Assert.Equal(2, group.Rows.Count);
        Assert.Contains("2", group.CountText);
    }

    [Fact]
    public void RemoveRow_DecreasesCount()
    {
        var group = new ProcessGroupViewModel("firefox", 42);
        var row = Row("firefox", 42, 1);
        group.AddRow(row);

        group.RemoveRow(row);

        Assert.Empty(group.Rows);
    }

    [Fact]
    public void ClearRows_EmptiesGroup()
    {
        var group = new ProcessGroupViewModel("firefox", 42);
        group.AddRow(Row("firefox", 42, 1));

        group.ClearRows();

        Assert.Empty(group.Rows);
    }

    [Fact]
    public void ToggleExpanded_FlipsState()
    {
        var group = new ProcessGroupViewModel("firefox", 42);
        Assert.True(group.IsExpanded);

        group.ToggleExpandedCommand.Execute(null);

        Assert.False(group.IsExpanded);
    }

    [Fact]
    public void IsSelected_SetToTrue()
    {
        var group = new ProcessGroupViewModel("firefox", 42);

        group.IsSelected = true;

        Assert.True(group.IsSelected);
    }

    [Fact]
    public void Select_WithoutOwner_DoesNotThrow()
    {
        var group = new ProcessGroupViewModel("firefox", 42);

        group.SelectCommand.Execute(null);

        Assert.False(group.IsSelected);
    }
}
