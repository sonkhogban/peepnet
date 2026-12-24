using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Peepnet.App.ViewModels;

public partial class ProcessGroupViewModel : ViewModelBase
{
    private bool _isExpanded = true;
    private bool _isSelected;

    public ProcessGroupViewModel(string processName, int pid)
    {
        ProcessName = processName;
        Pid = pid;
    }

    public string ProcessName { get; }

    public int Pid { get; }

    public string HeaderTitle => Pid == 0 ? ProcessName : $"{ProcessName} (PID {Pid})";

    public ObservableCollection<ConnectionRowViewModel> Rows { get; } = new();

    internal MainWindowViewModel? Owner { get; set; }

    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        private set => SetProperty(ref _isExpanded, value);
    }

    public string CountText => Localizer.Format(
        StringKey.GroupClosedConnections,
        Rows.Count,
        Rows.Count(row => row.IsRemoved));

    [RelayCommand]
    private void ToggleExpanded()
    {
        IsExpanded = !IsExpanded;
    }

    [RelayCommand]
    private void Select()
    {
        Owner?.SelectGroup(this);
    }

    public void AddRow(ConnectionRowViewModel row)
    {
        Rows.Add(row);
        OnCountersChanged();
    }

    public void RemoveRow(ConnectionRowViewModel row)
    {
        Rows.Remove(row);
        OnCountersChanged();
    }

    public void ClearRows()
    {
        Rows.Clear();
        OnCountersChanged();
    }

    public void RefreshLanguage()
    {
        OnCountersChanged();
    }

    /// <summary>Обновляет счётчик после смены состояния строки (закрытие).</summary>
    internal void RefreshCounters()
    {
        OnCountersChanged();
    }

    private void OnCountersChanged()
    {
        OnPropertyChanged(nameof(CountText));
    }
}
