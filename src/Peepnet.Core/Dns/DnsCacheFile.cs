using System.Globalization;
using System.Net;
using System.Text;

namespace Peepnet.Core;

/// <summary>
/// Загрузка и сохранение кэша «IP → домен» на диске, чтобы домены,
/// замеченные в прошлых сеансах, были известны сразу после запуска.
/// Формат строки: ip,домен,unix-время-в-секундах — DNS-имя;
/// четвёртое поле «sni» — точное имя из TLS-рукопожатия. Старые файлы
/// без четвёртого поля читаются как DNS-имена.
/// </summary>
public static class DnsCacheFile
{
    private const int MaxEntries = 100_000;
    private const string SniMarker = "sni";

    /// <summary>Кэшированное имя: домен и признак точного SNI-имени.</summary>
    public sealed record CachedName(string Domain, bool FromSni);

    public static Dictionary<IPAddress, CachedName> Load(string path, DateTime now, TimeSpan ttl)
    {
        var result = new Dictionary<IPAddress, CachedName>();
        if (!File.Exists(path))
        {
            return result;
        }
        try
        {
            foreach (var line in File.ReadLines(path))
            {
                if (result.Count >= MaxEntries)
                {
                    break;
                }
                var parts = line.Split(',');
                if (parts.Length is < 3 or > 4
                    || !IPAddress.TryParse(parts[0], out var address)
                    || !long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var unixSeconds))
                {
                    continue;
                }
                var seen = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime;
                if (now.ToUniversalTime() - seen > ttl)
                {
                    continue;
                }
                var domain = parts[1].Trim();
                if (domain.Length == 0)
                {
                    continue;
                }
                if (parts.Length == 4 && parts[3] != SniMarker)
                {
                    continue;
                }
                var fromSni = parts.Length == 4;
                result[address] = new CachedName(domain.ToLowerInvariant(), fromSni);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        return result;
    }

    public static bool Save(string path, IReadOnlyList<(IPAddress Address, string Domain, bool FromSni)> names, DateTime now)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            var unixSeconds = new DateTimeOffset(now.ToUniversalTime()).ToUnixTimeSeconds();
            var builder = new StringBuilder();
            foreach (var (address, domain, fromSni) in names)
            {
                builder.Append(address.ToString())
                    .Append(',')
                    .Append(domain)
                    .Append(',')
                    .Append(unixSeconds.ToString(CultureInfo.InvariantCulture));
                if (fromSni)
                {
                    builder.Append(',').Append(SniMarker);
                }
                builder.Append('\n');
            }
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, builder.ToString());
            File.Move(temporary, path, overwrite: true);
            return true;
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
}
