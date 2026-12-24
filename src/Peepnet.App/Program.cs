using Avalonia;
using System;
using Peepnet.Core;

namespace Peepnet.App;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        DebugLog.Info(
            $"старт: peepnet {PeepnetInfo.Version}, платформа={Environment.OSVersion.VersionString}, "
            + $"root={Posix.IsRunningAsRoot()}, HOME={Environment.GetEnvironmentVariable("HOME")}, "
            + $"XDG_CONFIG_HOME={Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")}, "
            + $"лог={DebugLog.Path}");
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
