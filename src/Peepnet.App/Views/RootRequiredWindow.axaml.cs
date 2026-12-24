using Avalonia.Interactivity;

namespace Peepnet.App.Views;

public partial class RootRequiredWindow : Avalonia.Controls.Window
{
    public RootRequiredWindow()
    {
        InitializeComponent();
        DataContext = this;
    }

    public string TitleText => Localizer.Get(StringKey.RootRequiredTitle);

    public string Message => Localizer.Get(StringKey.RootRequiredMessage);

    public string Command => Posix.LaunchCommand;

    public string ButtonText => Localizer.Get(StringKey.RootRequiredOk);

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
