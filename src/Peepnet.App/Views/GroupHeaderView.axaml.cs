using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Peepnet.App.ViewModels;

namespace Peepnet.App.Views;

public partial class GroupHeaderView : UserControl
{
    public GroupHeaderView()
    {
        InitializeComponent();
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.RightButtonPressed)
        {
            return;
        }
        e.Handled = true;
        if (DataContext is ProcessGroupViewModel group
            && this.FindAncestorOfType<Window>()?.DataContext is MainWindowViewModel viewModel
            && viewModel.SelectedGroup == group)
        {
            viewModel.ClearSelection();
        }
    }
}
