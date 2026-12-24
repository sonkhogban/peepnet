using Avalonia.Controls;
using Avalonia.Interactivity;
using Peepnet.App.ViewModels;

namespace Peepnet.App.Views;

public partial class AboutWindow : Window
{
    private LinkFailedWindow? _linkFailed;

    public AboutWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is AboutViewModel viewModel)
        {
            viewModel.LinkOpener = LaunchUriAsync;
        }
    }

    private async Task LaunchUriAsync(Uri uri)
    {
        if (OperatingSystem.IsLinux())
        {
            var openedByUser = await DesktopLinkOpener.TryOpenAsync(uri).ConfigureAwait(true);
            if (!openedByUser)
            {
                ShowLinkFailed(uri);
            }
            return;
        }
        try
        {
            var launcher = Launcher;
            if (launcher is null)
            {
                DebugLog.Info("справка: система открытия ссылок недоступна");
                ShowLinkFailed(uri);
                return;
            }
            var opened = await launcher.LaunchUriAsync(uri).ConfigureAwait(true);
            if (!opened)
            {
                DebugLog.Info("справка: не удалось открыть ссылку " + uri);
                ShowLinkFailed(uri);
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("справка: не удалось открыть ссылку " + uri + ": " + DebugLog.Describe(ex));
            ShowLinkFailed(uri);
        }
    }

    private void ShowLinkFailed(Uri uri)
    {
        if (_linkFailed is not null)
        {
            _linkFailed.Activate();
            return;
        }
        _linkFailed = new LinkFailedWindow(uri.ToString());
        _linkFailed.Closed += OnLinkFailedClosed;
        _linkFailed.Show(this);
    }

    private void OnLinkFailedClosed(object? sender, EventArgs e)
    {
        _linkFailed = null;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
