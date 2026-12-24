using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Peepnet.App.ViewModels;

namespace Peepnet.App.Views;

public partial class MainWindow : Window
{
    private HistoryWindow? _history;
    private AboutWindow? _about;

    public MainWindow()
    {
        InitializeComponent();
        Closed += OnClosed;
        NotificationsMenu.SubmenuOpened += OnNotificationsMenuOpened;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.FolderPicker = PickFolderAsync;
            viewModel.HistoryOpener = OpenHistory;
            viewModel.AboutOpener = OpenAbout;
        }
    }

    protected override async void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ScreenFit.FitToScreen(this);
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }
        try
        {
            await viewModel.RequestSessionFolderOnFirstRunAsync();
        }
        catch (Exception ex)
        {
            DebugLog.Info("папка сеанса: выбор при первом запуске не удался: " + DebugLog.Describe(ex));
        }
    }

    private void OpenHistory()
    {
        if (_history is not null)
        {
            _history.Activate();
            return;
        }
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }
        DebugLog.Info("история: окно открыто");
        _history = new HistoryWindow
        {
            DataContext = new HistoryViewModel(() => viewModel.SessionDirectory)
        };
        _history.Closed += OnHistoryClosed;
        _history.Show(this);
    }

    private void OnHistoryClosed(object? sender, EventArgs e)
    {
        _history = null;
    }

    private void OpenAbout()
    {
        if (_about is not null)
        {
            _about.Activate();
            return;
        }
        DebugLog.Info("справка: окно открыто");
        _about = new AboutWindow
        {
            DataContext = new AboutViewModel()
        };
        _about.Closed += OnAboutClosed;
        _about.Show(this);
    }

    private void OnAboutClosed(object? sender, EventArgs e)
    {
        _about = null;
    }

    private async Task<string?> PickFolderAsync()
    {
        var current = (DataContext as MainWindowViewModel)?.SessionDirectory ?? AppPaths.HomeDirectory;
        IStorageFolder? startLocation = null;
        try
        {
            startLocation = await StorageProvider.TryGetFolderFromPathAsync(current);
        }
        catch (Exception ex)
        {
            DebugLog.Info("папка сеанса: стартовая папка диалога недоступна: " + DebugLog.Describe(ex));
        }
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Localizer.Get(StringKey.FolderPickerTitle),
            AllowMultiple = false,
            SuggestedStartLocation = startLocation
        });
        return folders.Count == 1 ? folders[0].TryGetLocalPath() : null;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        (DataContext as MainWindowViewModel)?.Dispose();
    }

    private void OnTableBackgroundTapped(object? sender, TappedEventArgs e)
    {
        (DataContext as MainWindowViewModel)?.ClearSelection();
    }

    private void OnNotificationsMenuOpened(object? sender, RoutedEventArgs e)
    {
        (DataContext as MainWindowViewModel)?.MarkNotificationsRead();
    }
}
