using Peepnet.App.ViewModels;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class HistoryRowViewModelTests
{
    private static HistoryRowViewModel Row(JournalEntry entry) => new(entry);

    [Fact]
    public void PidText_ContainerRow_ShowsDash()
    {
        var entry = new JournalEntry("Docker: webtest", 0, "2026-12-10 14:06:11", "UDP", "192.168.100.1", string.Empty);

        Assert.Equal("—", Row(entry).PidText);
    }

    [Fact]
    public void PidText_RegularRow_ShowsNumber()
    {
        var entry = new JournalEntry("firefox", 1234, "2026-12-10 14:06:10", "TCP", "1.2.3.4", string.Empty);

        Assert.Equal("1234", Row(entry).PidText);
    }

    [Fact]
    public void ContainerProcess_Empty_ShowsDash()
    {
        var entry = new JournalEntry("firefox", 1234, "2026-12-10 14:06:10", "TCP", "1.2.3.4", string.Empty);

        Assert.Equal("—", Row(entry).ContainerProcess);
    }

    [Fact]
    public void ContainerProcess_Filled_ShownAsIs()
    {
        var entry = new JournalEntry("Docker: webtest", 0, "2026-12-10 14:06:11", "UDP", "192.168.100.1", string.Empty)
        {
            ContainerProcess = "15214: wget"
        };

        Assert.Equal("15214: wget", Row(entry).ContainerProcess);
    }

    [Fact]
    public void Matches_SearchByContainerProcess_FindsRow()
    {
        var entry = new JournalEntry("Docker: webtest", 0, "2026-12-10 14:06:11", "UDP", "192.168.100.1", string.Empty)
        {
            ContainerProcess = "15214: wget"
        };

        Assert.True(Row(entry).Matches("wget"));
        Assert.False(Row(entry).Matches("curl"));
    }
}
