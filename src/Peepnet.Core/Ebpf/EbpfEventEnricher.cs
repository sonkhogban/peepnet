using System.Net;
using System.Net.Sockets;

namespace Peepnet.Core;

/// <summary>
/// Дочитывает из /proc всё, что исчезнет вместе с процессом, — в момент
/// события connect(). Короткоживущие процессы (wget, nslookup) умирают
/// раньше опроса: позднейшее чтение найдёт только мёртвые файлы. Здесь
/// процесс только что вызвал connect() и гарантированно жив.
/// Читаются: имя процесса (comm — точнее имени потока из события),
/// путь (exe), сокет (fd → inode → таблицы сети самого процесса —
/// тип TCP/UDP, локальный адрес, состояние) и принадлежность к
/// контейнеру (cgroup через переданный делегат, результат живёт
/// в его кэше). Любой сбой чтения оставляет поле пустым —
/// событие без обогащения обрабатывает запасной путь насоса.
/// </summary>
public sealed class EbpfEventEnricher
{
    private readonly IProcFileSystem _fileSystem;
    private readonly string _procRoot;
    private readonly Func<int, string?>? _containerIdLookup;

    public EbpfEventEnricher(
        IProcFileSystem fileSystem,
        string procRoot = "/proc",
        Func<int, string?>? containerIdLookup = null)
    {
        _fileSystem = fileSystem;
        _procRoot = procRoot.TrimEnd('/');
        _containerIdLookup = containerIdLookup;
    }

    public EbpfConnectEvent Enrich(EbpfConnectEvent parsed)
    {
        try
        {
            return EnrichCore(parsed);
        }
        catch (Exception)
        {
            return parsed;
        }
    }

    private EbpfConnectEvent EnrichCore(EbpfConnectEvent parsed)
    {
        var name = ReadProcessName(parsed.Pid);
        var path = ReadProcessPath(parsed.Pid);
        var inode = ReadSocketInode(parsed.Pid, parsed.Fd);
        var socket = inode > 0 ? FindSocketEntry(parsed.Pid, inode, parsed.RemoteAddress.AddressFamily) : null;
        try
        {
            _containerIdLookup?.Invoke(parsed.Pid);
        }
        catch (Exception)
        {
        }
        return parsed with
        {
            ProcessName = name ?? parsed.ProcessName,
            ProcessPath = path ?? string.Empty,
            Inode = inode,
            SocketType = socket?.Type,
            LocalAddress = socket?.LocalAddress,
            LocalPort = socket?.LocalPort,
            State = socket?.Type == ConnectionType.Tcp ? ProcNetParser.ParseTcpState(socket.State) : null
        };
    }

    private string? ReadProcessName(int pid)
    {
        try
        {
            var comm = _fileSystem.ReadLines($"{_procRoot}/{pid}/comm").FirstOrDefault();
            return string.IsNullOrWhiteSpace(comm) ? null : comm.Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private string? ReadProcessPath(int pid)
    {
        try
        {
            var link = _fileSystem.ReadLink($"{_procRoot}/{pid}/exe");
            if (string.IsNullOrEmpty(link))
            {
                return null;
            }
            return link.EndsWith(" (deleted)", StringComparison.Ordinal)
                ? link[..^" (deleted)".Length]
                : link;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Номер сокета из ссылки /proc/pid/fd/N: «socket:[12345]».</summary>
    private long ReadSocketInode(int pid, int fd)
    {
        if (fd <= 0)
        {
            return 0;
        }
        try
        {
            var link = _fileSystem.ReadLink($"{_procRoot}/{pid}/fd/{fd}");
            if (link is null || !link.StartsWith("socket:[", StringComparison.Ordinal) || !link.EndsWith("]", StringComparison.Ordinal))
            {
                return 0;
            }
            var digits = link["socket:[".Length..^1];
            return long.TryParse(digits, out var inode) ? inode : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>Строка сокета в таблицах сети самого процесса: таблицы
    /// показывают его собственное сетевое пространство, поэтому сокет
    /// виден и внутри контейнера. Адрес события задаёт семейство —
    /// IPv4 ищет tcp/udp, IPv6 — tcp6/udp6.</summary>
    private SocketEntry? FindSocketEntry(int pid, long inode, AddressFamily family)
    {
        var isIpv6 = family == AddressFamily.InterNetworkV6;
        var tables = isIpv6
            ? new[] { ("tcp6", ConnectionType.Tcp), ("udp6", ConnectionType.Udp) }
            : new[] { ("tcp", ConnectionType.Tcp), ("udp", ConnectionType.Udp) };
        foreach (var (file, type) in tables)
        {
            var path = $"{_procRoot}/{pid}/net/{file}";
            if (!_fileSystem.FileExists(path))
            {
                continue;
            }
            foreach (var line in _fileSystem.ReadLines(path))
            {
                var entry = ProcNetParser.ParseLine(line, type);
                if (entry is not null && entry.Inode == inode)
                {
                    return entry;
                }
            }
        }
        return null;
    }
}
