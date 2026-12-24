using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Peepnet.App;

public static class DesktopLinkOpener
{
    internal static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(5);

    public static async Task<bool> TryOpenAsync(Uri uri)
    {
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }
        if (IsRunningAsRoot())
        {
            return await TryOpenAsync(
                uri,
                Environment.GetEnvironmentVariable("PKEXEC_UID"),
                Environment.GetEnvironmentVariable("SUDO_UID"),
                ReadPasswdLines,
                SessionBusExists,
                RunRunuserAsync).ConfigureAwait(false);
        }
        return await RunXdgOpenDirectAsync(uri).ConfigureAwait(false);
    }

    internal static async Task<bool> TryOpenAsync(
        Uri uri,
        string? pkexecUid,
        string? sudoUid,
        Func<IEnumerable<string>> readPasswd,
        Func<int, bool> sessionBusExists,
        Func<IReadOnlyList<string>, Task<int?>> runProcess)
    {
        var uid = ParseDesktopUid(pkexecUid, sudoUid);
        if (uid is null)
        {
            DebugLog.Info("справка: пользователь рабочего стола не определён");
            return false;
        }
        var userName = FindUserName(readPasswd(), uid.Value);
        if (userName is null)
        {
            DebugLog.Info("справка: пользователь uid " + uid + " не найден");
            return false;
        }
        if (!sessionBusExists(uid.Value))
        {
            DebugLog.Info("справка: сессия пользователя " + userName + " не найдена");
            return false;
        }
        var arguments = BuildArguments(
            userName,
            uid.Value,
            uri.AbsoluteUri,
            Environment.GetEnvironmentVariable("DISPLAY"));
        DebugLog.Info("справка: открытие ссылки пользователем " + userName + ": " + uri);
        int? exitCode;
        try
        {
            exitCode = await runProcess(arguments).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DebugLog.Info("справка: запуск xdg-open не удался: " + DebugLog.Describe(ex));
            return false;
        }
        if (exitCode == 0)
        {
            return true;
        }
        DebugLog.Info("справка: открытие ссылки не удалось, код " + (exitCode?.ToString() ?? "неизвестен"));
        return false;
    }

    internal static int? ParseDesktopUid(string? pkexecUid, string? sudoUid)
    {
        return ParseUid(pkexecUid) ?? ParseUid(sudoUid);
    }

    private static int? ParseUid(string? value)
    {
        return int.TryParse(value, out var uid) && uid > 0 ? uid : null;
    }

    internal static string? FindUserName(IEnumerable<string> passwdLines, int uid)
    {
        foreach (var line in passwdLines)
        {
            var parts = line.Split(':');
            if (parts.Length >= 3 && int.TryParse(parts[2], out var id) && id == uid)
            {
                return parts[0];
            }
        }
        return null;
    }

    internal static IReadOnlyList<string> BuildArguments(string userName, int uid, string url, string? display)
    {
        var arguments = new List<string>
        {
            "-u",
            userName,
            "--",
            "env",
            "DBUS_SESSION_BUS_ADDRESS=unix:path=/run/user/" + uid + "/bus"
        };
        if (!string.IsNullOrEmpty(display))
        {
            arguments.Add("DISPLAY=" + display);
        }
        arguments.Add("xdg-open");
        arguments.Add(url);
        return arguments;
    }

    private static bool IsRunningAsRoot()
    {
        try
        {
            return geteuid() == 0;
        }
        catch (Exception ex)
        {
            DebugLog.Info("справка: не удалось определить права процесса: " + DebugLog.Describe(ex));
            return false;
        }
    }

    [DllImport("libc")]
    private static extern uint geteuid();

    private static IEnumerable<string> ReadPasswdLines()
    {
        try
        {
            return File.ReadLines("/etc/passwd").ToList();
        }
        catch (Exception ex)
        {
            DebugLog.Info("справка: /etc/passwd не прочитан: " + DebugLog.Describe(ex));
            return Array.Empty<string>();
        }
    }

    private static bool SessionBusExists(int uid)
    {
        return File.Exists("/run/user/" + uid + "/bus");
    }

    private static Task<int?> RunRunuserAsync(IReadOnlyList<string> arguments)
    {
        return RunProcessAsync("runuser", arguments);
    }

    private static async Task<bool> RunXdgOpenDirectAsync(Uri uri)
    {
        DebugLog.Info("справка: открытие ссылки текущим пользователем: " + uri);
        var exitCode = await RunProcessAsync("xdg-open", new[] { uri.AbsoluteUri }).ConfigureAwait(false);
        if (exitCode != 0)
        {
            DebugLog.Info("справка: открытие ссылки не удалось, код " + (exitCode?.ToString() ?? "неизвестен"));
        }
        return exitCode == 0;
    }

    private static async Task<int?> RunProcessAsync(string fileName, IReadOnlyList<string> arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo(fileName)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }
            using var cancellation = new CancellationTokenSource(WaitTimeout);
            try
            {
                await process.WaitForExitAsync(cancellation.Token).ConfigureAwait(false);
                return process.ExitCode;
            }
            catch (OperationCanceledException)
            {
                DebugLog.Info("справка: " + fileName + " не завершился за 5 секунд");
                KillProcessTree(process);
                return null;
            }
        }
        catch (Exception ex)
        {
            DebugLog.Info("справка: запуск " + fileName + " не удался: " + DebugLog.Describe(ex));
            return null;
        }
    }

    private static void KillProcessTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex)
        {
            DebugLog.Info("справка: остановка " + process.ProcessName + " не удалась: " + DebugLog.Describe(ex));
        }
    }
}
