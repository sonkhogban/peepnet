namespace Peepnet.App;

/// <summary>
/// Опция «Усечение пакетов»: в дамп пишется только начало каждого пакета.
/// Хранится в файле truncation.txt папки настроек, по умолчанию выключена.
/// </summary>
public static class TruncationSetting
{
    private static readonly Dictionary<bool, string> FileValues = new()
    {
        [true] = "on",
        [false] = "off"
    };

    public static bool Current { get; private set; }

    private static string FilePath => Path.Combine(AppPaths.ConfigDirectory(), "truncation.txt");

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
                return false;
            }
            return File.ReadAllText(FilePath).Trim() == "on";
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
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
