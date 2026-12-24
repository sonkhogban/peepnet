using System.Text;
using Avalonia.Headless.XUnit;
using Peepnet.App;
using Peepnet.App.ViewModels;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class HistoryViewModelTests : IDisposable
{
    private const string Header = "Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));
    private readonly Language _language = Localizer.Language;

    public HistoryViewModelTests()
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

    private void WriteTwoJournals()
    {
        WriteJournal("peepnet-2026-12-10_14-05-03.csv", "old,1,2026-12-10 14:06:10,TCP,9.9.9.9,");
        WriteJournal(
            "peepnet-2026-12-16_09-00-00.csv",
            "firefox,1234,2026-12-16 09:00:05,TCP,1.1.1.1,example.org",
            "ssh,2,2026-12-16 09:00:06,TCP,5.6.7.8,");
    }

    private static async Task<HistoryViewModel> LoadAsync(HistoryViewModel viewModel)
    {
        await viewModel.ReloadAsync();
        await viewModel.RowsLoading;
        return viewModel;
    }

    [AvaloniaFact]
    public async Task Reload_ListsJournalsNewestFirst_AndOpensNewest()
    {
        WriteTwoJournals();
        using var viewModel = await LoadAsync(new HistoryViewModel(() => _directory));

        Assert.Equal(2, viewModel.Journals.Count);
        Assert.Equal("2026-12-16 09:00:00", viewModel.Journals[0].Title);
        Assert.Equal("2026-12-10 14:05:03", viewModel.Journals[1].Title);
        Assert.Equal(
            Localizer.Format(StringKey.HistoryJournalLine, "2", viewModel.Journals[0].SizeText),
            viewModel.Journals[0].SummaryLine);
        Assert.Same(viewModel.Journals[0], viewModel.SelectedJournal);
        Assert.Equal(new[] { "firefox", "ssh" }, viewModel.Rows.Select(row => row.ProcessName));
        Assert.Equal(Localizer.Format(StringKey.StatusConnections, 2), viewModel.StatusText);
        Assert.False(viewModel.IsEmpty);
        Assert.True(viewModel.HasSelection);
        Assert.False(viewModel.HasError);
        Assert.Null(viewModel.ErrorText);
    }

    [AvaloniaFact]
    public async Task Search_LeavesOnlyMatchingRows()
    {
        WriteTwoJournals();
        using var viewModel = await LoadAsync(new HistoryViewModel(() => _directory));

        viewModel.SearchText = "FIRE";
        Assert.Equal("firefox", Assert.Single(viewModel.Rows).ProcessName);
        Assert.Equal(Localizer.Format(StringKey.StatusConnections, 1), viewModel.StatusText);

        viewModel.SearchText = "5.6.7.8";
        Assert.Equal("ssh", Assert.Single(viewModel.Rows).ProcessName);

        viewModel.SearchText = "example";
        Assert.Equal("firefox", Assert.Single(viewModel.Rows).ProcessName);

        viewModel.SearchText = "nothing-here";
        Assert.Empty(viewModel.Rows);

        viewModel.SearchText = string.Empty;
        Assert.Equal(2, viewModel.Rows.Count);
    }

    [AvaloniaFact]
    public async Task SelectedJournal_OpensItsRows()
    {
        WriteTwoJournals();
        using var viewModel = await LoadAsync(new HistoryViewModel(() => _directory));

        viewModel.SelectedJournal = viewModel.Journals[1];
        await viewModel.RowsLoading;

        var row = Assert.Single(viewModel.Rows);
        Assert.Equal("old", row.ProcessName);
        Assert.Equal("2026-12-10 14:06:10", row.SeenAt);
        Assert.Equal("TCP", row.Type);
        Assert.Equal("9.9.9.9", row.RemoteAddress);
        Assert.Equal("—", row.Domain);
    }

    [AvaloniaFact]
    public async Task Reload_KeepsSelectedJournal()
    {
        WriteTwoJournals();
        using var viewModel = await LoadAsync(new HistoryViewModel(() => _directory));
        viewModel.SelectedJournal = viewModel.Journals[1];
        await viewModel.RowsLoading;
        WriteJournal("peepnet-2026-12-20_10-00-00.csv", "new,3,2026-12-20 10:00:05,UDP,8.8.8.8,");

        await LoadAsync(viewModel);

        Assert.Equal(3, viewModel.Journals.Count);
        Assert.Equal("peepnet-2026-12-10_14-05-03.csv", viewModel.SelectedJournal?.FileName);
        Assert.Equal("old", Assert.Single(viewModel.Rows).ProcessName);
    }

    [AvaloniaFact]
    public async Task Reload_FolderWithoutJournals_ShowsEmptyState()
    {
        using var viewModel = await LoadAsync(new HistoryViewModel(() => _directory));

        Assert.True(viewModel.IsEmpty);
        Assert.Empty(viewModel.Journals);
        Assert.Empty(viewModel.Rows);
        Assert.False(viewModel.HasSelection);
        Assert.Null(viewModel.SelectedJournal);
        Assert.Null(viewModel.ErrorText);
        Assert.Equal(Localizer.Format(StringKey.StatusConnections, 0), viewModel.StatusText);
    }

    [AvaloniaFact]
    public async Task Reload_MissingFolder_ShowsEmptyState()
    {
        using var viewModel = await LoadAsync(new HistoryViewModel(() => Path.Combine(_directory, "missing")));

        Assert.True(viewModel.IsEmpty);
        Assert.Empty(viewModel.Journals);
        Assert.Null(viewModel.ErrorText);
    }

    [AvaloniaFact]
    public async Task RefreshCommand_RereadsFolder()
    {
        using var viewModel = new HistoryViewModel(() => _directory);
        await viewModel.ReloadAsync();
        Assert.True(viewModel.IsEmpty);
        Assert.True(viewModel.RefreshCommand.CanExecute(null));
        WriteTwoJournals();

        viewModel.RefreshCommand.Execute(null);
        for (var attempt = 0; attempt < 200 && (viewModel.IsLoading || viewModel.Journals.Count == 0); attempt++)
        {
            await Task.Delay(10);
        }
        await viewModel.RowsLoading;

        Assert.False(viewModel.IsLoading);
        Assert.Equal(2, viewModel.Journals.Count);
        Assert.Equal(2, viewModel.Rows.Count);
    }

    [AvaloniaFact]
    public async Task LanguageChange_UpdatesStatusText()
    {
        WriteTwoJournals();
        using var viewModel = await LoadAsync(new HistoryViewModel(() => _directory));
        var other = Localizer.Language == Language.Russian ? Language.English : Language.Russian;
        try
        {
            Localizer.SetLanguage(other);

            Assert.Equal(Localizer.Format(StringKey.StatusConnections, 2), viewModel.StatusText);
        }
        finally
        {
            Localizer.SetLanguage(_language);
        }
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
