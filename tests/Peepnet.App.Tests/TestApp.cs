using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Peepnet.App;

[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(Peepnet.App.Tests.TestApp))]
[assembly: Avalonia.Headless.XUnit.AvaloniaTestFramework]

namespace Peepnet.App.Tests;

public sealed class TestApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
        RequestedThemeVariant = ThemeVariant.Default;
    }

    public override void OnFrameworkInitializationCompleted()
    {
    }
}
