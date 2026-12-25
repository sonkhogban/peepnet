namespace Peepnet.App;

/// <summary>
/// Опция «Скрывать локальные DNS-запросы»: строки к локальному DNS-серверу
/// не показываются в таблице и журнале. Хранится в файле hide-local-dns.txt
/// папки настроек, по умолчанию включена.
/// </summary>
public static class LocalDnsSetting
{
    private static readonly Dictionary<bool, string> FileValues = new()
    {
        [true] = "on",
        [false] = "off"
    };

    public static bool Current { get; private set; } = true;

    private static string FilePath => Path.Combine(AppPaths.ConfigDirectory(), "hide-local-dns.txt");

    public static void Initialize()
    {
        Current = ReadSaved();
    }

    internal static void ResetForTests(bool value)
    {
        Current = value;
    }

    public static void Set(bool value)
    {
        if (Current == value)
        {
            return;
        }
        Current = value;
        Save(value);
    }

    internal static bool ReadSaved()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return true;
            }
            return File.ReadAllText(FilePath).Trim() != "off";
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    internal static void Save(bool value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, FileValues[value]);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
