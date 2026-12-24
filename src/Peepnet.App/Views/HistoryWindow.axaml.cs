using Avalonia.Controls;
using Peepnet.App.ViewModels;

namespace Peepnet.App.Views;

public partial class HistoryWindow : Window
{
    public HistoryWindow()
    {
        InitializeComponent();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ScreenFit.FitToScreen(this);
        if (DataContext is HistoryViewModel viewModel)
        {
            _ = viewModel.ReloadSafeAsync();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        (DataContext as HistoryViewModel)?.Dispose();
    }
}
