namespace Peepnet.App;

/// <summary>
/// Общие пути приложения: конфигурация, лог, кэш DNS.
/// Учитывает XDG_CONFIG_HOME (только абсолютные пути), иначе ~/.config/peepnet.
/// </summary>
public static class AppPaths
{
    internal static string? ConfigDirectoryOverride;

    public static string ConfigDirectory()
    {
        if (ConfigDirectoryOverride is not null)
        {
            return ConfigDirectoryOverride;
        }
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrWhiteSpace(xdg) && Path.IsPathRooted(xdg))
        {
            return Path.Combine(xdg, "peepnet");
        }
        return Path.Combine(HomeDirectory, ".config", "peepnet");
    }

    public static string HomeDirectory => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string DebugLogPath => Path.Combine(ConfigDirectory(), "debug.log");

    public static string DnsCachePath => Path.Combine(ConfigDirectory(), "dns-cache.csv");

    public static string SessionDirectoryPath => Path.Combine(ConfigDirectory(), "session-dir.txt");

    public static IReadOnlyList<string> GeoIpDirectories()
    {
        return new[]
        {
            Path.Combine(ConfigDirectory(), "geoip"),
            "/usr/lib/peepnet/geoip",
            Path.Combine(AppContext.BaseDirectory, "geoip")
        };
    }

    /// <summary>
    /// Ищет нативного помощника eBPF: бинарник peepnet-ebpf и объект
    /// connect.bpf.o. Пакет кладёт их в /usr/lib/peepnet/ebpf, архивная
    /// сборка — рядом с программой.
    /// </summary>
    public static bool TryLocateEbpfHelper(out string helperPath, out string bpfObjectPath)
    {
        var directories = new[]
        {
            "/usr/lib/peepnet/ebpf",
            Path.Combine(AppContext.BaseDirectory, "ebpf")
        };
        foreach (var directory in directories)
        {
            var helper = Path.Combine(directory, "peepnet-ebpf");
            var bpfObject = Path.Combine(directory, "connect.bpf.o");
            if (File.Exists(helper) && File.Exists(bpfObject))
            {
                helperPath = helper;
                bpfObjectPath = bpfObject;
                return true;
            }
        }
        helperPath = string.Empty;
        bpfObjectPath = string.Empty;
        return false;
    }

    public static bool TryLocateGeoIp(out string countryPath, out string? asnPath)
    {
        countryPath = string.Empty;
        asnPath = null;
        foreach (var directory in GeoIpDirectories())
        {
            var country = Path.Combine(directory, "country.mmdb");
            if (!File.Exists(country))
            {
                continue;
            }
            countryPath = country;
            var asn = Path.Combine(directory, "asn.mmdb");
            asnPath = File.Exists(asn) ? asn : null;
            return true;
        }
        return false;
    }

    public static string SessionDirectory()
    {
        return ReadSavedSessionDirectory() ?? HomeDirectory;
    }

    public static bool TryGetSavedSessionDirectory(out string directory)
    {
        var saved = ReadSavedSessionDirectory();
        directory = saved ?? string.Empty;
        return saved is not null;
    }

    public static string? ApplySessionDirectory(string? picked)
    {
        if (!IsUsableDirectory(picked))
        {
            return null;
        }
        try
        {
            var path = SessionDirectoryPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, picked!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DebugLog.Info("папка сеанса: не удалось запомнить выбор: " + DebugLog.Describe(ex));
        }
        return picked;
    }

    public static bool SameDirectory(string? left, string? right)
    {
        if (left is null || right is null)
        {
            return false;
        }
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            comparison);
    }

    private static string? ReadSavedSessionDirectory()
    {
        try
        {
            var path = SessionDirectoryPath;
            if (!File.Exists(path))
            {
                return null;
            }
            var value = File.ReadAllText(path).Trim();
            if (IsUsableDirectory(value))
            {
                return value;
            }
            DebugLog.Info($"папка сеанса: сохранённое значение «{value}» недоступно, запас — домашняя папка");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsUsableDirectory(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && Path.IsPathRooted(value)
            && Directory.Exists(value);
    }
}
