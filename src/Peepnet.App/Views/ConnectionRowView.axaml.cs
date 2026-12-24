using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Peepnet.App.ViewModels;

namespace Peepnet.App.Views;

public partial class ConnectionRowView : UserControl
{
    private ConnectionRowViewModel? _viewModel;

    public ConnectionRowView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }
        _viewModel = DataContext as ConnectionRowViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            UpdateClasses();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ConnectionRowViewModel.IsNew)
            or nameof(ConnectionRowViewModel.IsRemoved)
            or nameof(ConnectionRowViewModel.IsClosedRecent))
        {
            UpdateClasses();
        }
    }

    private void UpdateClasses()
    {
        if (_viewModel is null)
        {
            return;
        }
        Root.Classes.Set("new", _viewModel.IsNew);
        Root.Classes.Set("closed", _viewModel.IsRemoved);
        Root.Classes.Set("removed", _viewModel.IsClosedRecent);
    }

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        // Строки не выбирают программу: клики по строкам не должны снимать выбор группы.
        e.Handled = true;
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_viewModel is null)
        {
            return;
        }
        var window = this.FindAncestorOfType<Window>();
        if (window?.DataContext is MainWindowViewModel viewModel)
        {
            viewModel.OpenDetails(_viewModel);
        }
    }
}
