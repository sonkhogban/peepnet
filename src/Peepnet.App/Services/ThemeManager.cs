using Avalonia;
using Avalonia.Styling;

namespace Peepnet.App;

public enum ThemeMode
{
    Auto,
    Light,
    Dark
}

public static class ThemeManager
{
    private static readonly Dictionary<ThemeMode, string> FileValues = new()
    {
        [ThemeMode.Auto] = "auto",
        [ThemeMode.Light] = "light",
        [ThemeMode.Dark] = "dark"
    };

    public static ThemeMode Current { get; private set; } = ThemeMode.Auto;

    private static string FilePath => Path.Combine(AppPaths.ConfigDirectory(), "theme.txt");

    public static void Initialize()
    {
        Current = ReadSavedMode();
        Apply(Current);
    }

    internal static void ResetForTests(ThemeMode mode)
    {
        Current = mode;
        Apply(mode);
    }

    public static ThemeMode Cycle()
    {
        Current = Current switch
        {
            ThemeMode.Auto => ThemeMode.Dark,
            ThemeMode.Dark => ThemeMode.Light,
            _ => ThemeMode.Auto
        };
        Save(Current);
        Apply(Current);
        return Current;
    }

    /// <summary>Устанавливает конкретный режим темы (пункт меню «Настройки»).</summary>
    public static void Set(ThemeMode mode)
    {
        if (Current == mode)
        {
            return;
        }
        Current = mode;
        Save(mode);
        Apply(mode);
    }

    private static void Apply(ThemeMode mode)
    {
        if (Application.Current is null)
        {
            return;
        }
        Application.Current.RequestedThemeVariant = mode switch
        {
            ThemeMode.Light => ThemeVariant.Light,
            ThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    private static ThemeMode ReadSavedMode()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return ThemeMode.Auto;
            }
            var value = File.ReadAllText(FilePath).Trim();
            return value switch
            {
                "light" => ThemeMode.Light,
                "dark" => ThemeMode.Dark,
                _ => ThemeMode.Auto
            };
        }
        catch (IOException)
        {
            return ThemeMode.Auto;
        }
        catch (UnauthorizedAccessException)
        {
            return ThemeMode.Auto;
        }
    }

    private static void Save(ThemeMode mode)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, FileValues[mode]);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
