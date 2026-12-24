using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Peepnet.App.Views;

public partial class LinkFailedWindow : Window
{
    private readonly string _url;

    public LinkFailedWindow(string url)
    {
        _url = url;
        InitializeComponent();
        Title = Localizer.Get(StringKey.AboutLinkFailedTitle);
        MessageText.Text = Localizer.Get(StringKey.AboutLinkFailedText);
        UrlBox.Text = url;
        CopyButton.Content = Localizer.Get(StringKey.AboutLinkCopy);
        CloseButton.Content = Localizer.Get(StringKey.AboutClose);
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        var clipboard = Clipboard;
        if (clipboard is null)
        {
            DebugLog.Info("справка: буфер обмена недоступен");
            return;
        }
        try
        {
            await clipboard.SetTextAsync(_url);
            CopyButton.IsEnabled = false;
            CopyButton.Content = Localizer.Get(StringKey.LinkCopied);
        }
        catch (Exception ex)
        {
            DebugLog.Info("справка: не удалось скопировать ссылку: " + DebugLog.Describe(ex));
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
