using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Peepnet.App;
using Peepnet.App.ViewModels;
using Peepnet.App.Views;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class HistoryWindowTests : IDisposable
{
    private const string Header = "Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));
    private readonly Language _language = Localizer.Language;

    public HistoryWindowTests()
    {
        Directory.CreateDirectory(_directory);
        AppPaths.ConfigDirectoryOverride = Path.Combine(_directory, "config");
    }

    private void WriteJournal(string fileName, params string[] lines)
    {
        File.WriteAllLines(
            Path.Combine(_directory, fileName),
            new[] { Header }.Concat(lines),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private async Task<(HistoryWindow Window, HistoryViewModel ViewModel)> OpenAsync()
    {
        var viewModel = new HistoryViewModel(() => _directory);
        var window = new HistoryWindow { DataContext = viewModel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await viewModel.ReloadAsync();
        await viewModel.RowsLoading;
        window.Measure(new Avalonia.Size(1100, 680));
        window.Arrange(new Avalonia.Rect(0, 0, 1100, 680));
        Dispatcher.UIThread.RunJobs();
        return (window, viewModel);
    }

    private static List<string?> Texts(HistoryWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        return window.GetVisualDescendants().OfType<TextBlock>().Select(textBlock => textBlock.Text).ToList();
    }

    [AvaloniaFact]
    public async Task Window_ShowsJournalsAndRowsOfSelectedJournal()
    {
        WriteJournal("peepnet-2026-12-10_14-05-03.csv", "old,1,2026-12-10 14:06:10,TCP,9.9.9.9,");
        WriteJournal("peepnet-2026-12-16_09-00-00.csv", "firefox,1234,2026-12-16 09:00:05,TCP,1.1.1.1,example.org");
        var (window, viewModel) = await OpenAsync();

        var texts = Texts(window);

        Assert.Contains("2026-12-16 09:00:00", texts);
        Assert.Contains("2026-12-10 14:05:03", texts);
        Assert.Contains(viewModel.Journals[0].SummaryLine, texts);
        Assert.Contains("firefox", texts);
        Assert.Contains("1234", texts);
        Assert.Contains("2026-12-16 09:00:05", texts);
        Assert.Contains("1.1.1.1", texts);
        Assert.Contains("example.org", texts);
        Assert.Contains(Localizer.Get(StringKey.HistoryRefresh), texts);
        Assert.Contains(Localizer.Get(StringKey.SearchLabel), texts);
        Assert.Contains(Localizer.Get(StringKey.ColumnProcess), texts);
        Assert.Contains(Localizer.Get(StringKey.ColumnPid), texts);
        Assert.Contains(Localizer.Get(StringKey.ColumnTime), texts);
        Assert.Contains(Localizer.Get(StringKey.ColumnType), texts);
        Assert.Contains(Localizer.Get(StringKey.ColumnAddress), texts);
        Assert.Contains(Localizer.Get(StringKey.ColumnDomain), texts);
        Assert.Contains(Localizer.Format(StringKey.StatusConnections, 1), texts);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Window_ContainerRows_ShownWithDashPidAndContainerProcess()
    {
        WriteJournal(
            "peepnet-2026-12-16_09-00-00.csv",
            "firefox,1234,2026-12-16 09:00:05,TCP,1.1.1.1,example.org",
            "Docker: webtest,,2026-12-16 09:00:06,UDP,192.168.100.1,,DNS,Германия,,15214: wget");
        var (window, viewModel) = await OpenAsync();

        Assert.Equal(2, viewModel.Rows.Count);
        Assert.Equal("—", viewModel.Rows[1].PidText);
        Assert.Equal("15214: wget", viewModel.Rows[1].ContainerProcess);
        var texts = Texts(window);
        Assert.Contains(Localizer.Get(StringKey.ColumnContainerProcess), texts);
        Assert.Contains("Docker: webtest", texts);
        Assert.Contains("15214: wget", texts);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Search_LeavesOnlyMatchingRowsInTheTable()
    {
        WriteJournal(
            "peepnet-2026-12-16_09-00-00.csv",
            "firefox,1234,2026-12-16 09:00:05,TCP,1.1.1.1,example.org",
            "ssh,2,2026-12-16 09:00:06,TCP,5.6.7.8,");
        var (window, viewModel) = await OpenAsync();

        viewModel.SearchText = "ssh";
        var texts = Texts(window);

        Assert.Contains("ssh", texts);
        Assert.DoesNotContain("firefox", texts);
        Assert.Contains(Localizer.Format(StringKey.StatusConnections, 1), texts);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Window_ShowsDomainSourceColumnOfJournal()
    {
        WriteJournal(
            "peepnet-2026-12-16_09-00-00.csv",
            "firefox,1234,2026-12-16 09:00:05,TCP,1.1.1.1,host.example.net,PTR",
            "ssh,2,2026-12-16 09:00:06,TCP,5.6.7.8,example.org,DNS");
        var (window, viewModel) = await OpenAsync();

        var texts = Texts(window);

        Assert.Contains(Localizer.Get(StringKey.ColumnDomainSource), texts);
        Assert.Contains(viewModel.Rows[0].DomainSource, texts);
        Assert.Contains("DNS", texts);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Window_ShowsCountryAndOrganizationOfJournal()
    {
        WriteJournal(
            "peepnet-2026-12-16_09-00-00.csv",
            "firefox,1234,2026-12-16 09:00:05,TCP,1.1.1.1,host.example.net,PTR,Австралия,\"Cloudflare, Inc.\"",
            "ssh,2,2026-12-16 09:00:06,TCP,5.6.7.8,example.org,DNS,Россия,YANDEX LLC");
        var (window, viewModel) = await OpenAsync();

        var texts = Texts(window);

        Assert.Contains(Localizer.Get(StringKey.ColumnCountry), texts);
        Assert.Contains(Localizer.Get(StringKey.ColumnOrganization), texts);
        Assert.Contains("Австралия", texts);
        Assert.Contains("Cloudflare, Inc.", texts);
        Assert.Contains("YANDEX LLC", texts);
        Assert.Equal(2, viewModel.Rows.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Search_LeavesOnlyRowsOfSearchedCountry()
    {
        WriteJournal(
            "peepnet-2026-12-16_09-00-00.csv",
            "firefox,1234,2026-12-16 09:00:05,TCP,1.1.1.1,host.example.net,PTR,Австралия,\"Cloudflare, Inc.\"",
            "ssh,2,2026-12-16 09:00:06,TCP,5.6.7.8,example.org,DNS,Россия,YANDEX LLC");
        var (window, viewModel) = await OpenAsync();

        viewModel.SearchText = "Россия";
        var texts = Texts(window);

        Assert.Contains("ssh", texts);
        Assert.DoesNotContain("firefox", texts);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Window_OldJournalWithoutSourceColumn_OpensWithEmptySource()
    {
        WriteJournal("peepnet-2026-12-16_09-00-00.csv", "firefox,1234,2026-12-16 09:00:05,TCP,1.1.1.1,example.org");
        var (window, viewModel) = await OpenAsync();

        Assert.Equal(string.Empty, Assert.Single(viewModel.Rows).DomainSource);
        Assert.Contains("example.org", Texts(window));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Window_FolderWithoutJournals_ShowsEmptyTexts()
    {
        var (window, _) = await OpenAsync();

        var blocks = window.GetVisualDescendants().OfType<TextBlock>().ToList();
        Assert.Contains(blocks, block =>
            block.Text == Localizer.Get(StringKey.HistoryEmpty) && block.IsVisible);
        Assert.Contains(blocks, block =>
            block.Text == Localizer.Get(StringKey.HistoryNoSelection) && block.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task LanguageChange_RefreshesTextsInWindow()
    {
        WriteJournal("peepnet-2026-12-16_09-00-00.csv", "firefox,1234,2026-12-16 09:00:05,TCP,1.1.1.1,example.org");
        var (window, viewModel) = await OpenAsync();
        var refreshBefore = Localizer.Get(StringKey.HistoryRefresh);
        var lineBefore = viewModel.Journals[0].SummaryLine;
        Assert.Contains(refreshBefore, Texts(window));
        Assert.Contains(lineBefore, Texts(window));
        var other = Localizer.Language == Language.Russian ? Language.English : Language.Russian;
        try
        {
            Localizer.SetLanguage(other);

            var texts = Texts(window);

            Assert.Contains(Localizer.Get(StringKey.HistoryRefresh), texts);
            Assert.DoesNotContain(refreshBefore, texts);
            Assert.Contains(Localizer.Get(StringKey.ColumnTime), texts);
            Assert.Contains(viewModel.Journals[0].SummaryLine, texts);
            Assert.DoesNotContain(lineBefore, texts);
        }
        finally
        {
            Localizer.SetLanguage(_language);
        }
        window.Close();
    }

    [AvaloniaFact]
    public async Task Window_ShowsLoadingText_WhileListIsLoading()
    {
        var (window, viewModel) = await OpenAsync();

        viewModel.IsLoading = true;
        Dispatcher.UIThread.RunJobs();
        var blocks = window.GetVisualDescendants().OfType<TextBlock>().ToList();

        Assert.Contains(blocks, block =>
            block.Text == Localizer.Get(StringKey.HistoryLoading) && block.IsVisible);
        Assert.DoesNotContain(blocks, block =>
            block.Text == Localizer.Get(StringKey.HistoryEmpty) && block.IsVisible);
        window.Close();
    }

    public void Dispose()
    {
        AppPaths.ConfigDirectoryOverride = null;
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
        }
    }
}
