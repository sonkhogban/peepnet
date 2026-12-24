using System.Globalization;
using System.Net;
using System.Text;

namespace Peepnet.Core;

/// <summary>
/// Загрузка и сохранение кэша «IP → домен» на диске, чтобы домены,
/// замеченные в прошлых сеансах, были известны сразу после запуска.
/// Формат строки: ip,домен,unix-время-в-секундах.
/// </summary>
public static class DnsCacheFile
{
    private const int MaxEntries = 100_000;

    public static Dictionary<IPAddress, string> Load(string path, DateTime now, TimeSpan ttl)
    {
        var result = new Dictionary<IPAddress, string>();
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
                if (parts.Length != 3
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
                result[address] = domain.ToLowerInvariant();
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

    public static bool Save(string path, IReadOnlyDictionary<IPAddress, string> domains, DateTime now)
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
            foreach (var pair in domains)
            {
                builder.Append(pair.Key.ToString())
                    .Append(',')
                    .Append(pair.Value)
                    .Append(',')
                    .Append(unixSeconds.ToString(CultureInfo.InvariantCulture))
                    .Append('\n');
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
