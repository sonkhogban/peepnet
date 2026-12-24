namespace Peepnet.App;

public static class DebugLog
{
    private const long RotateBytes = 5 * 1024 * 1024;
    private static readonly object Gate = new();

    public static string Path => AppPaths.DebugLogPath;

    /// <summary>
    /// Форматирует исключение вместе со всей цепочкой внутренних причин
    /// («Внешнее ← Внутреннее ← ...»), иначе TypeInitializationException
    /// и подобные не говорят о настоящей причине.
    /// </summary>
    public static string Describe(Exception exception)
    {
        var builder = new System.Text.StringBuilder();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (builder.Length > 0)
            {
                builder.Append(" ← ");
            }
            builder.Append(current.GetType().Name).Append(": ").Append(current.Message);
        }
        return builder.ToString();
    }

    public static void Info(string message)
    {
        try
        {
            var path = AppPaths.DebugLogPath;
            lock (Gate)
            {
                RotateIfNeeded(path);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}\n");
            }
        }
        catch
        {
        }
    }

    private static void RotateIfNeeded(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length < RotateBytes)
        {
            return;
        }
        File.Move(path, path + ".old", overwrite: true);
    }
}
