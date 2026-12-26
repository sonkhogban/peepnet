using System.Collections.Concurrent;

namespace Peepnet.Core;

/// <summary>
/// Определяет по /proc/<pid>/cgroup, живёт ли процесс в контейнере Docker,
/// и возвращает идентификатор контейнера (64 шестнадцатеричных знака).
/// Docker API для этого не нужен. Результат кэшируется ненадолго.
/// </summary>
public sealed class ContainerCgroups
{
    /// <summary>Сколько секунд результат по PID не перечитывается.</summary>
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromSeconds(10);

    private readonly IProcFileSystem _fileSystem;
    private readonly string _procRoot;
    private readonly Func<DateTimeOffset> _clock;
    private readonly ConcurrentDictionary<int, (string? Id, DateTimeOffset At)> _cache = new();

    public ContainerCgroups(IProcFileSystem fileSystem, string procRoot = "/proc", Func<DateTimeOffset>? clock = null)
    {
        _fileSystem = fileSystem;
        _procRoot = procRoot.TrimEnd('/');
        _clock = clock ?? (() => DateTimeOffset.Now);
    }

    /// <summary>Идентификатор контейнера, если процесс внутри контейнера Docker; иначе null.</summary>
    public string? GetContainerId(int pid)
    {
        if (pid <= 0)
        {
            return null;
        }
        var now = _clock();
        if (_cache.TryGetValue(pid, out var cached) && now - cached.At < DefaultLifetime)
        {
            return cached.Id;
        }
        var id = ReadContainerId(pid);
        _cache[pid] = (id, now);
        return id;
    }

    private string? ReadContainerId(int pid)
    {
        try
        {
            foreach (var line in _fileSystem.ReadLines($"{_procRoot}/{pid}/cgroup"))
            {
                var id = ParseId(line);
                if (id is not null)
                {
                    return id;
                }
            }
        }
        catch (Exception)
        {
            return null;
        }
        return null;
    }

    /// <summary>
    /// Идентификатор из одной строки cgroup: cgroup v2 —
    /// «0::/system.slice/docker-&lt;64hex&gt;.scope», cgroup v1 —
    /// «11:cpuset:/docker/&lt;64hex&gt;». Служебные пути вроде
    /// «docker.service» контейнером не считаются.
    /// </summary>
    internal static string? ParseId(string line)
    {
        var index = line.IndexOf("docker-", StringComparison.Ordinal);
        if (index >= 0)
        {
            return HexId(line, index + "docker-".Length, ".scope");
        }
        index = line.IndexOf("/docker/", StringComparison.Ordinal);
        if (index >= 0)
        {
            return HexId(line, index + "/docker/".Length, "/");
        }
        return null;
    }

    private static string? HexId(string line, int start, string terminator)
    {
        var end = start;
        while (end < line.Length && line[end] != terminator[0])
        {
            end++;
        }
        if (end >= line.Length && terminator.Length > 1)
        {
            return null;
        }
        return IsHexId(line, start, end) ? line[start..end].ToLowerInvariant() : null;
    }

    private static bool IsHexId(string line, int start, int end)
    {
        if (end - start != 64)
        {
            return false;
        }
        for (var index = start; index < end; index++)
        {
            if (!Uri.IsHexDigit(line[index]))
            {
                return false;
            }
        }
        return true;
    }
}
