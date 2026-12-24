using System.Runtime.InteropServices;

namespace Peepnet.App;

public static class Posix
{
    internal static string? BaseDirectoryOverride;

    public static bool RequiresRoot => OperatingSystem.IsLinux();

    public static string LaunchCommand =>
        LaunchCommandFor(OperatingSystem.IsLinux(), BaseDirectoryOverride ?? AppContext.BaseDirectory);

    internal static string LaunchCommandFor(bool isLinux, string baseDirectory)
    {
        return isLinux && baseDirectory.StartsWith("/usr/lib/peepnet/", StringComparison.Ordinal)
            ? "pkexec peepnet"
            : "sudo -E ./Peepnet.App";
    }

    public static bool IsRunningAsRoot()
    {
        if (!OperatingSystem.IsLinux())
        {
            return true;
        }
        try
        {
            return geteuid() == 0;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern uint geteuid();
}
