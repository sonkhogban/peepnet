using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Peepnet.App;
using Peepnet.App.ViewModels;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class ThemeManagerTests : IDisposable
{
    private readonly string _configDirectory;

    public ThemeManagerTests()
    {
        _configDirectory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_configDirectory);
        AppPaths.ConfigDirectoryOverride = _configDirectory;
        ThemeManager.ResetForTests(ThemeMode.Auto);
    }

    public void Dispose()
    {
        AppPaths.ConfigDirectoryOverride = null;
        try
        {
            Directory.Delete(_configDirectory, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Cycle_FromAuto_AppliesDarkFirst()
    {
        var mode = ThemeManager.Cycle();

        Assert.Equal(ThemeMode.Dark, mode);
        Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
        Assert.Equal(ThemeVariant.Dark, Application.Current.ActualThemeVariant);
    }

    [Fact]
    public void Cycle_RepeatsAutoDarkLightSequence()
    {
        Assert.Equal(ThemeMode.Dark, ThemeManager.Cycle());
        Assert.Equal(ThemeMode.Light, ThemeManager.Cycle());
        Assert.Equal(ThemeMode.Auto, ThemeManager.Cycle());
        Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant);
    }

    [Fact]
    public void Cycle_Dark_ChangesThemeOfShownWindow()
    {
        var window = new Window();
        window.Show();

        ThemeManager.Cycle();

        Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
        window.Close();
    }

    [Fact]
    public void Cycle_Dark_SwitchesFluentThemeResources()
    {
        var app = Application.Current!;
        var hasLight = app.TryGetResource("SystemRegionColor", ThemeVariant.Light, out var lightValue);
        var hasDark = app.TryGetResource("SystemRegionColor", ThemeVariant.Dark, out var darkValue);

        Assert.True(hasLight);
        Assert.True(hasDark);
        Assert.NotEqual(lightValue!.ToString(), darkValue!.ToString());
    }

    [Fact]
    public void ThemeMode_IsPersistedAndRestored()
    {
        ThemeManager.ResetForTests(ThemeMode.Light);
        ThemeManager.Cycle(); // светлая -> авто
        ThemeManager.Cycle(); // авто -> тёмная

        ThemeManager.Initialize(); // перечитывает сохранённый режим

        Assert.Equal(ThemeMode.Dark, ThemeManager.Current);
        Assert.Equal(ThemeVariant.Dark, Application.Current!.ActualThemeVariant);
    }

    [Fact]
    public void Cycle_SavesThemeInConfigDirectory()
    {
        ThemeManager.Cycle();

        Assert.Equal("dark", File.ReadAllText(Path.Combine(_configDirectory, "theme.txt")));
    }

    [Fact]
    public void Initialize_ReadsThemeFromConfigDirectory()
    {
        File.WriteAllText(Path.Combine(_configDirectory, "theme.txt"), "light");

        ThemeManager.Initialize();

        Assert.Equal(ThemeMode.Light, ThemeManager.Current);
    }

    [Fact]
    public void Set_AppliesAndSavesMode()
    {
        ThemeManager.Set(ThemeMode.Light);

        Assert.Equal(ThemeMode.Light, ThemeManager.Current);
        Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);
        Assert.Equal("light", File.ReadAllText(Path.Combine(_configDirectory, "theme.txt")));
    }

    [Fact]
    public void Set_SameMode_DoesNothing()
    {
        ThemeManager.ResetForTests(ThemeMode.Dark);

        ThemeManager.Set(ThemeMode.Dark);

        Assert.Equal(ThemeMode.Dark, ThemeManager.Current);
    }
}
