using Avalonia.Media;

namespace Peepnet.App.ViewModels;

/// <summary>Запись списка уведомлений: ошибка или предупреждение.</summary>
public sealed class NotificationViewModel
{
    private static readonly IBrush ErrorMarker = new SolidColorBrush(Color.Parse("#E53935"));
    private static readonly IBrush WarningMarker = new SolidColorBrush(Color.Parse("#F9A825"));

    public NotificationViewModel(DateTime at, bool isError, string text)
    {
        TimeText = at.ToString("HH:mm:ss");
        IsError = isError;
        Text = text;
    }

    public string TimeText { get; }

    public bool IsError { get; }

    public string Text { get; }

    public IBrush Marker => IsError ? ErrorMarker : WarningMarker;
}
