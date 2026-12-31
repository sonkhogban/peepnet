using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Peepnet.Core;

namespace Peepnet.App.ViewModels;

public partial class HistoryViewModel : ViewModelBase, IDisposable
{
    private readonly Func<string> _directory;
    private IReadOnlyList<HistoryRowViewModel> _allRows = Array.Empty<HistoryRowViewModel>();
    private int _listVersion;
    private int _rowVersion;

    [ObservableProperty]
    private IReadOnlyList<JournalItemViewModel> _journals = Array.Empty<JournalItemViewModel>();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    private bool _isLoading;

    [ObservableProperty]
    private JournalItemViewModel? _selectedJournal;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<HistoryRowViewModel> _rows = Array.Empty<HistoryRowViewModel>();

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string? _errorText;

    public HistoryViewModel(Func<string> directory)
    {
        _directory = directory;
        Localizer.LanguageChanged += OnLanguageChanged;
    }

    public bool IsEmpty => !IsLoading && Journals.Count == 0;

    public bool HasSelection => SelectedJournal is not null;

    public bool HasError => ErrorText is not null;

    public string Title => Localizer.Get(StringKey.HistoryTitle);

    public string FolderLabelText => Localizer.Format(StringKey.HistoryFolder, _directory());

    public string RefreshButtonText => Localizer.Get(StringKey.HistoryRefresh);

    public string EmptyText => Localizer.Get(StringKey.HistoryEmpty);

    public string LoadingText => Localizer.Get(StringKey.HistoryLoading);

    public string NoSelectionText => Localizer.Get(StringKey.HistoryNoSelection);

    public string SearchLabel => Localizer.Get(StringKey.SearchLabel);

    public string SearchWatermark => Localizer.Get(StringKey.SearchWatermark);

    public string ColumnProcess => Localizer.Get(StringKey.ColumnProcess);

    public string ColumnPid => Localizer.Get(StringKey.ColumnPid);

    public string ColumnTime => Localizer.Get(StringKey.ColumnTime);

    public string ColumnType => Localizer.Get(StringKey.ColumnType);

    public string ColumnAddress => Localizer.Get(StringKey.ColumnAddress);

    public string ColumnDomain => Localizer.Get(StringKey.ColumnDomain);

    public string ColumnDomainSource => Localizer.Get(StringKey.ColumnDomainSource);

    public string ColumnCountry => Localizer.Get(StringKey.ColumnCountry);

    public string ColumnOrganization => Localizer.Get(StringKey.ColumnOrganization);

    public string ColumnContainerProcess => Localizer.Get(StringKey.ColumnContainerProcess);

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync()
    {
        return ReloadSafeAsync();
    }

    private bool CanRefresh() => !IsLoading;

    public async Task ReloadSafeAsync()
    {
        try
        {
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            DebugLog.Info("история: сбой загрузки списка: " + DebugLog.Describe(ex));
        }
    }

    public async Task ReloadAsync()
    {
        var version = ++_listVersion;
        var previous = SelectedJournal?.Path;
        IsLoading = true;
        ErrorText = null;
        IReadOnlyList<JournalSummary> summaries;
        try
        {
            summaries = await Task.Run(() => JournalCatalog.List(_directory()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (version != _listVersion)
            {
                return;
            }
            IsLoading = false;
            Journals = Array.Empty<JournalItemViewModel>();
            SelectedJournal = null;
            ErrorText = Localizer.Format(StringKey.HistoryLoadFailed, ex.Message);
            DebugLog.Info("история: папка не прочитана: " + DebugLog.Describe(ex));
            return;
        }
        if (version != _listVersion)
        {
            return;
        }
        var items = summaries.Select(summary => new JournalItemViewModel(summary)).ToArray();
        Journals = items;
        OnPropertyChanged(nameof(FolderLabelText));
        DebugLog.Info($"история: журналов: {items.Length}, папка: {_directory()}");
        SelectedJournal = items.FirstOrDefault(item => item.Path == previous) ?? items.FirstOrDefault();
        if (SelectedJournal is null)
        {
            ClearRows();
            UpdateStatus();
        }
        IsLoading = false;
    }

    private void ClearRows()
    {
        _rowVersion++;
        _allRows = Array.Empty<HistoryRowViewModel>();
        Rows = _allRows;
    }

    internal Task RowsLoading { get; private set; } = Task.CompletedTask;

    partial void OnSelectedJournalChanged(JournalItemViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        RowsLoading = LoadRowsSafeAsync(value);
    }

    private async Task LoadRowsSafeAsync(JournalItemViewModel? journal)
    {
        try
        {
            await LoadRowsAsync(journal);
        }
        catch (Exception ex)
        {
            DebugLog.Info("история: сбой чтения журнала: " + DebugLog.Describe(ex));
        }
    }

    private async Task LoadRowsAsync(JournalItemViewModel? journal)
    {
        var version = ++_rowVersion;
        _allRows = Array.Empty<HistoryRowViewModel>();
        Rows = _allRows;
        ErrorText = null;
        if (journal is null)
        {
            UpdateStatus();
            return;
        }
        IReadOnlyList<JournalEntry> entries;
        try
        {
            entries = await Task.Run(() => CsvJournalReader.Read(journal.Path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (version != _rowVersion)
            {
                return;
            }
            ErrorText = Localizer.Format(StringKey.HistoryReadFailed, ex.Message);
            DebugLog.Info($"история: журнал не прочитан: {journal.FileName}: " + DebugLog.Describe(ex));
            UpdateStatus();
            return;
        }
        if (version != _rowVersion)
        {
            return;
        }
        _allRows = entries.Select(entry => new HistoryRowViewModel(entry)).ToArray();
        DebugLog.Info($"история: журнал {journal.FileName}, соединений: {_allRows.Count}");
        Refilter();
    }

    partial void OnSearchTextChanged(string value)
    {
        Refilter();
    }

    private void Refilter()
    {
        var search = SearchText.Trim();
        Rows = search.Length == 0
            ? _allRows
            : _allRows.Where(row => row.Matches(search)).ToArray();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        StatusText = Localizer.Format(StringKey.StatusConnections, Rows.Count);
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsEmpty));
    }

    partial void OnErrorTextChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
    }

    partial void OnJournalsChanged(IReadOnlyList<JournalItemViewModel> value)
    {
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void OnLanguageChanged()
    {
        foreach (var item in Journals)
        {
            item.RefreshLanguage();
        }
        OnPropertyChanged(string.Empty);
        UpdateStatus();
    }

    public void Dispose()
    {
        Localizer.LanguageChanged -= OnLanguageChanged;
        _listVersion++;
        _rowVersion++;
    }
}
