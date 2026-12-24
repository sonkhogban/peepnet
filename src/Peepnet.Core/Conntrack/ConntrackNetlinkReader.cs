using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Peepnet.Core;

/// <summary>
/// Читает потоки conntrack через интерфейс ядра netlink (NETLINK_NETFILTER),
/// тем же способом, что и утилита conntrack. Работает в Linux под root.
/// На новых ядрах это единственный путь: файл /proc/net/nf_conntrack
/// там отсутствует.
/// Сокет создаётся прямыми вызовами libc: класс Socket в .NET не даёт
/// создавать сокеты семейства AF_NETLINK (16) — отказывает ошибкой
/// «семейство адресов не поддерживается» ещё до системного вызова.
/// Неудачная проверка не запоминается навсегда: она повторяется не чаще
/// раза в ReprobeInterval, чтобы подхватить модуль ядра, загруженный
/// после запуска программы.
/// </summary>
public sealed class ConntrackNetlinkReader
{
    private const int AfNetlink = 16;
    private const int SockRaw = 3;
    private const int NetlinkNetfilter = 12;
    private const int SolSocket = 1;
    private const int SoRcvTimeo = 20;
    private const int ErrnoAgain = 11;
    private const int ErrnoTimedout = 110;
    private const int ReceiveBufferSize = 64 * 1024;
    private const int MaxFlows = 100_000;
    private const uint Sequence = 1;
    private static readonly TimeSpan ReceiveTimeout = TimeSpan.FromSeconds(2);

    private readonly Func<List<ConntrackFlow>?>? _dumpOverride;
    private readonly object _gate = new();
    private bool _available;
    private bool _probed;
    private long _lastProbeTick;

    public ConntrackNetlinkReader()
    {
    }

    /// <summary>Конструктор для тестов: заменяет реальный обмен с ядром.</summary>
    internal ConntrackNetlinkReader(Func<List<ConntrackFlow>?> dumpOverride)
    {
        _dumpOverride = dumpOverride;
    }

    /// <summary>Пауза между повторными проверками, пока чтение недоступно.</summary>
    public TimeSpan ReprobeInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Причина последнего сбоя чтения. null — чтение удалось.</summary>
    public string? LastFailure { get; private set; }

    /// <summary>Доступен ли netlink-путь (Linux, права root).
    /// Успех запоминается; неудача перепроверяется не чаще
    /// раза в ReprobeInterval. Вызов может занять до двух секунд.</summary>
    public bool IsAvailable
    {
        get
        {
            if (_available)
            {
                return true;
            }
            lock (_gate)
            {
                if (_available)
                {
                    return true;
                }
                if (_probed && Environment.TickCount64 - _lastProbeTick < (long)ReprobeInterval.TotalMilliseconds)
                {
                    return false;
                }
                _probed = true;
                _lastProbeTick = Environment.TickCount64;
                _available = Probe();
                return _available;
            }
        }
    }

    public IReadOnlyList<ConntrackFlow> Read()
    {
        if (!IsAvailable)
        {
            return Array.Empty<ConntrackFlow>();
        }
        return Dump() ?? new List<ConntrackFlow>();
    }

    private bool Probe()
    {
        return Dump() is not null;
    }

    /// <summary>Полный дамп таблицы. null — сбой обмена с ядром.</summary>
    private List<ConntrackFlow>? Dump()
    {
        if (_dumpOverride is not null)
        {
            return _dumpOverride();
        }
        if (!OperatingSystem.IsLinux())
        {
            LastFailure = "netlink доступен только в Linux";
            return null;
        }
        LastFailure = null;
        var (fd, failure) = OpenSocket();
        if (fd < 0)
        {
            LastFailure = failure;
            return null;
        }
        try
        {
            var destination = AnyNetlinkAddress();
            var request = ConntrackNetlinkParser.BuildDumpRequest(Sequence);
            if (sendto(fd, request, request.Length, 0, destination, (uint)destination.Length) < 0)
            {
                LastFailure = DescribeErrno("отправка запроса в ядро", Errno());
                return null;
            }
            return ReceiveFlows(fd);
        }
        finally
        {
            close(fd);
        }
    }

    /// <summary>Сокет netlink с таймаутом приёма и автоназначенным pid.</summary>
    private static (int Fd, string? Failure) OpenSocket()
    {
        var fd = socket(AfNetlink, SockRaw, NetlinkNetfilter);
        if (fd < 0)
        {
            return (fd, DescribeErrno("создание сокета netlink", Errno()));
        }
        var timeout = new byte[16];
        BinaryPrimitives.WriteInt64LittleEndian(timeout, (long)ReceiveTimeout.TotalSeconds);
        if (setsockopt(fd, SolSocket, SoRcvTimeo, timeout, (uint)timeout.Length) < 0)
        {
            var failure = DescribeErrno("настройка таймаута приёма", Errno());
            close(fd);
            return (-1, failure);
        }
        var address = AnyNetlinkAddress();
        if (bind(fd, address, (uint)address.Length) < 0)
        {
            var failure = DescribeErrno("привязка сокета netlink", Errno());
            close(fd);
            return (-1, failure);
        }
        return (fd, null);
    }

    /// <summary>sockaddr_nl: семейство 16, pad 0, pid 0, группы 0
    /// (для sendto адресат с pid 0 — ядро).</summary>
    private static byte[] AnyNetlinkAddress()
    {
        var address = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(address, AfNetlink);
        return address;
    }

    private List<ConntrackFlow>? ReceiveFlows(int fd)
    {
        var flows = new List<ConntrackFlow>();
        var buffer = new byte[ReceiveBufferSize];
        while (flows.Count < MaxFlows)
        {
            var received = recvfrom(fd, buffer, buffer.Length, 0, null, 0);
            if (received < 0)
            {
                var errno = Errno();
                LastFailure = errno is ErrnoAgain or ErrnoTimedout
                    ? $"нет ответа от ядра {(int)ReceiveTimeout.TotalSeconds} с"
                    : DescribeErrno("получение ответа от ядра", errno);
                return null;
            }
            if (received == 0)
            {
                LastFailure = "ядро закрыло канал netlink";
                return null;
            }
            var result = ConntrackNetlinkParser.ParseDatagram(buffer.AsSpan(0, received), flows, out var kernelError);
            if (result == NetlinkDatagramResult.Done)
            {
                return flows;
            }
            if (result == NetlinkDatagramResult.Error)
            {
                LastFailure = kernelError != 0 ? DescribeKernelError(kernelError) : "ответ ядра не разобран";
                return null;
            }
        }
        return flows;
    }

    private static int Errno()
    {
        return Marshal.GetLastWin32Error();
    }

    private static string DescribeErrno(string step, int errno)
    {
        return $"{step}: {DescribeErrnoValue(errno)}";
    }

    private static string DescribeErrnoValue(int errno)
    {
        return errno switch
        {
            1 => "нет прав (EPERM)",
            9 => "испорченный дескриптор (EBADF)",
            12 => "нет памяти (ENOMEM)",
            13 => "доступ запрещён (EACCES)",
            22 => "неверный аргумент (EINVAL)",
            93 => "протокол не поддерживается (EPROTONOSUPPORT, возможно не загружен модуль nfnetlink)",
            97 => "семейство адресов не поддерживается (EAFNOSUPPORT)",
            104 => "соединение сброшено ядром (ECONNRESET)",
            _ => $"код {errno}"
        };
    }

    /// <summary>Код NLMSG_ERROR — отрицательный errno ядра Linux.</summary>
    private static string DescribeKernelError(int code)
    {
        return code switch
        {
            -1 => "отказ ядра: нет прав (EPERM)",
            -2 => "отказ ядра: нет такого файла или каталога (ENOENT)",
            -12 => "отказ ядра: нет памяти ядра (ENOMEM)",
            -22 => "отказ ядра: неверный запрос (EINVAL)",
            -95 => "отказ ядра: операция не поддерживается (EOPNOTSUPP)",
            _ => $"отказ ядра: код {code}"
        };
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int socket(int domain, int type, int protocol);

    [DllImport("libc", SetLastError = true)]
    private static extern int setsockopt(int fd, int level, int option, byte[] value, uint valueLength);

    [DllImport("libc", SetLastError = true)]
    private static extern int bind(int fd, byte[] address, uint addressLength);

    [DllImport("libc", SetLastError = true)]
    private static extern int sendto(int fd, byte[] buffer, int length, int flags, byte[]? address, uint addressLength);

    [DllImport("libc", SetLastError = true)]
    private static extern int recvfrom(int fd, byte[] buffer, int length, int flags, byte[]? address, uint addressLength);

    [DllImport("libc", SetLastError = true)]
    private static extern int close(int fd);
}
