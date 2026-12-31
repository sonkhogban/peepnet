using System.Net;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Peepnet.App.ViewModels;
using Peepnet.App.Views;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class MainWindowTests
{
    private static ConnectionRowViewModel FirefoxRow()
    {
        var record = new ConnectionRecord(
            42, "firefox", "/usr/bin/firefox", ConnectionType.Tcp,
            IPAddress.Loopback, 1111, IPAddress.Parse("93.184.216.34"), 443,
            TcpState.Established, 7);
        return new ConnectionRowViewModel(record, DateTime.Now);
    }

    private static ProcessGroupViewModel FirefoxGroup()
    {
        var group = new ProcessGroupViewModel("firefox", 42);
        group.AddRow(FirefoxRow());
        return group;
    }

    private sealed class ConfigScope : IDisposable
    {
        public ConfigScope()
        {
            var directory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));
            var sessions = Path.Combine(directory, "sessions");
            Directory.CreateDirectory(sessions);
            AppPaths.ConfigDirectoryOverride = directory;
            File.WriteAllText(AppPaths.SessionDirectoryPath, sessions);
        }

        public void Dispose()
        {
            var directory = AppPaths.ConfigDirectoryOverride;
            AppPaths.ConfigDirectoryOverride = null;
            if (directory is null)
            {
                return;
            }
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
            }
        }
    }

    [AvaloniaFact]
    public void ConnectionsList_ShowsGroupedRows()
    {
        var window = new MainWindow();
        var list = window.FindControl<ItemsControl>("Connections")
            ?? throw new Xunit.Sdk.XunitException("список соединений не найден");
        list.ItemsSource = new[] { FirefoxGroup() };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Avalonia.Size(1150, 700));
        window.Arrange(new Avalonia.Rect(0, 0, 1150, 700));
        Dispatcher.UIThread.RunJobs();

        var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("firefox (PID 42)", texts);
        Assert.Contains("93.184.216.34", texts);
        Assert.Contains("127.0.0.1:1111", texts);
    }

    [AvaloniaFact]
    public void ConnectionsList_ColumnHeadersAreShown()
    {
        var window = new MainWindow();

        window.Show();
        Dispatcher.UIThread.RunJobs();

        var headers = window.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(t => t.Classes.Contains("columnHeader"))
            .ToList();
        Assert.Equal(9, headers.Count);
        Assert.Equal("Локальный адрес", Localizer.Get(StringKey.ColumnLocal));
        Assert.Equal("Страна", Localizer.Get(StringKey.ColumnCountry));
        Assert.Equal("Организация", Localizer.Get(StringKey.ColumnOrganization));
        Assert.Equal("Домен", Localizer.Get(StringKey.ColumnDomain));
        Assert.Equal("Состояние", Localizer.Get(StringKey.ColumnState));
        Assert.Equal("Объём", Localizer.Get(StringKey.ColumnTraffic));
    }

    [AvaloniaFact]
    public void SearchBox_FiltersLiveTableAndRestoresIt()
    {
        using var config = new ConfigScope();
        using var viewModel = new MainWindowViewModel();
        viewModel.AddRow(new ConnectionRecord(
            42, "firefox", "/usr/bin/firefox", ConnectionType.Tcp,
            IPAddress.Loopback, 1111, IPAddress.Parse("93.184.216.34"), 443,
            TcpState.Established, 7), DateTime.Now);
        viewModel.AddRow(new ConnectionRecord(
            2, "sshd", "/usr/sbin/sshd", ConnectionType.Tcp,
            IPAddress.Loopback, 2222, IPAddress.Parse("5.6.7.8"), 22,
            TcpState.Established, 8), DateTime.Now);
        var window = new MainWindow { DataContext = viewModel };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Avalonia.Size(1150, 700));
        window.Arrange(new Avalonia.Rect(0, 0, 1150, 700));
        Dispatcher.UIThread.RunJobs();

        var searchBox = window.FindControl<TextBox>("SearchBox");
        Assert.NotNull(searchBox);
        searchBox!.Text = "ssh";
        Dispatcher.UIThread.RunJobs();

        var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("sshd (PID 2)", texts);
        Assert.DoesNotContain("firefox (PID 42)", texts);

        searchBox.Text = string.Empty;
        Dispatcher.UIThread.RunJobs();

        texts = window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("sshd (PID 2)", texts);
        Assert.Contains("firefox (PID 42)", texts);
        window.Close();
    }

    [AvaloniaFact]
    public void DetailsPanel_HiddenByDefault_DoesNotReserveWidth()
    {
        var window = new MainWindow();
        var list = window.FindControl<ItemsControl>("Connections")
            ?? throw new Xunit.Sdk.XunitException("список соединений не найден");
        list.ItemsSource = new[] { FirefoxGroup() };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Avalonia.Size(1150, 700));
        window.Arrange(new Avalonia.Rect(0, 0, 1150, 700));
        Dispatcher.UIThread.RunJobs();

        // Панель деталей скрыта — колонка Auto не должна занимать место:
        // ширина видимой части списка близка к ширине окна минус поля.
        var scrollViewer = list.GetVisualAncestors().OfType<ScrollViewer>().First();
        Assert.True(scrollViewer.Bounds.Width > 700,
            $"ширина списка {scrollViewer.Bounds.Width}, панель деталей не должна резервировать место");
    }

    [AvaloniaFact]
    public void MenuBar_ShowsActionsAndSettings()
    {
        using var config = new ConfigScope();
        using var viewModel = new MainWindowViewModel();
        var window = new MainWindow { DataContext = viewModel };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Avalonia.Size(1150, 700));
        window.Arrange(new Avalonia.Rect(0, 0, 1150, 700));
        Dispatcher.UIThread.RunJobs();

        var headers = window.GetLogicalDescendants()
            .OfType<MenuItem>()
            .Select(item => item.Header as string)
            .ToList();
        Assert.Contains(Localizer.Get(StringKey.MenuActions), headers);
        Assert.Contains(Localizer.Get(StringKey.MenuSettings), headers);
        Assert.Contains(Localizer.Get(StringKey.MenuHistory), headers);
        Assert.Contains(Localizer.Get(StringKey.MenuTheme), headers);
        Assert.Contains(Localizer.Get(StringKey.ThemeModeAuto), headers);
        Assert.Contains(Localizer.Get(StringKey.ThemeModeDark), headers);
        Assert.Contains(Localizer.Get(StringKey.MenuLanguage), headers);
        Assert.Contains(Localizer.Get(StringKey.LanguageRussian), headers);
        Assert.Contains(Localizer.Get(StringKey.MenuInterface), headers);
        Assert.Contains(Localizer.Get(StringKey.MenuUpdateBase), headers);
        Assert.Contains(Localizer.Get(StringKey.MenuHelp), headers);
        Assert.Contains(Localizer.Get(StringKey.HelpAbout), headers);
        Assert.Contains(viewModel.CaptureMenuHeader, headers);
        window.Close();
    }

    [AvaloniaFact]
    public void MenuBar_AboutCommand_IsWired()
    {
        using var config = new ConfigScope();
        using var viewModel = new MainWindowViewModel();
        var window = new MainWindow { DataContext = viewModel };

        Assert.NotNull(viewModel.AboutOpener);
        var aboutItem = window.GetLogicalDescendants()
            .OfType<MenuItem>()
            .Single(item => Equals(item.Command, viewModel.OpenAboutCommand));
        Assert.Equal(Localizer.Get(StringKey.HelpAbout), aboutItem.Header);
        window.Close();
    }

    [AvaloniaFact]
    public void MenuBar_CaptureHeader_FollowsSelection()
    {
        using var config = new ConfigScope();
        using var viewModel = new MainWindowViewModel();
        var window = new MainWindow { DataContext = viewModel };

        window.Show();
        Dispatcher.UIThread.RunJobs();

        viewModel.SelectGroup(new ProcessGroupViewModel("firefox", 42));
        Dispatcher.UIThread.RunJobs();

        var captureItem = window.GetLogicalDescendants()
            .OfType<MenuItem>()
            .Single(item => Equals(item.Command, viewModel.ToggleCaptureCommand));
        Assert.Equal(Localizer.Format(StringKey.CaptureProcess, "firefox"), captureItem.Header);
        window.Close();
    }

    [AvaloniaFact]
    public void StopRecordingButton_HiddenWithoutRecording()
    {
        using var config = new ConfigScope();
        using var viewModel = new MainWindowViewModel();
        var window = new MainWindow { DataContext = viewModel };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Avalonia.Size(1150, 700));
        window.Arrange(new Avalonia.Rect(0, 0, 1150, 700));
        Dispatcher.UIThread.RunJobs();

        var stopButton = window.FindControl<Button>("StopRecordingButton");
        Assert.NotNull(stopButton);
        Assert.Equal(Localizer.Get(StringKey.CaptureStop), stopButton!.Content as string);
        Assert.False(stopButton.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void GroupHeader_HasArrowAndSelectButtons()
    {
        var window = new MainWindow();
        var list = window.FindControl<ItemsControl>("Connections")
            ?? throw new Xunit.Sdk.XunitException("список соединений не найден");
        list.ItemsSource = new[] { FirefoxGroup() };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Avalonia.Size(1150, 700));
        window.Arrange(new Avalonia.Rect(0, 0, 1150, 700));
        Dispatcher.UIThread.RunJobs();

        var header = window.GetVisualDescendants().OfType<GroupHeaderView>().Single();
        var buttons = header.GetVisualDescendants().OfType<Button>().ToList();
        Assert.Equal(2, buttons.Count);
        var group = (ProcessGroupViewModel)header.DataContext!;
        Assert.Contains(buttons, button => Equals(button.Command, group.SelectCommand));
        Assert.Contains(buttons, button => Equals(button.Command, group.ToggleExpandedCommand));
        window.Close();
    }

    [AvaloniaFact]
    public void HelpMenu_ShowsLogAndJournalItems()
    {
        using var config = new ConfigScope();
        using var viewModel = new MainWindowViewModel();
        var window = new MainWindow { DataContext = viewModel };

        window.Show();
        Dispatcher.UIThread.RunJobs();

        var logItem = window.GetLogicalDescendants()
            .OfType<MenuItem>()
            .Single(item => Equals(item.Command, viewModel.OpenLogFolderCommand));
        var journalItem = window.GetLogicalDescendants()
            .OfType<MenuItem>()
            .Single(item => Equals(item.Command, viewModel.OpenJournalFolderCommand));
        Assert.Equal(Localizer.Format(StringKey.MenuLogPath, DebugLog.Path), logItem.Header);
        var journalHeader = Assert.IsType<string>(journalItem.Header);
        Assert.Contains(".csv", journalHeader);
        window.Close();
    }
}
