using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Peepnet.Core;

/// <summary>
/// Источник новых потоков conntrack для мгновенной передачи потребителю.
/// </summary>
public interface IConntrackEventSource
{
    /// <summary>Забрать накопленные события новых потоков и очистить накопитель.</summary>
    IReadOnlyList<ConntrackFlow> DrainNewFlows();
}

/// <summary>
/// Подписка на события новых потоков conntrack через netlink
/// (NETLINK_NETFILTER, группа NFNLGRP_CONNTRACK_NEW). Событие приходит
/// при первом пакете нового потока — раньше, чем поток увидит опрос
/// раз в секунду. Работает в Linux под root; при недоступности тихо
/// молчит: основной путь остаётся периодический опрос.
/// Сокет создаётся прямыми вызовами libc (см. ConntrackNetlinkReader).
/// Переполнение буфера событий (ENOBUFS) подсчитывается в LostEvents:
/// пропущенные короткоживущие потоки не восстановить, дольше секунды
/// живущие подхватит опрос.
/// </summary>
public sealed class ConntrackEventReader : IConntrackEventSource, IDisposable
{
    private const int AfNetlink = 16;
    private const int SockRaw = 3;
    private const int NetlinkNetfilter = 12;
    private const int SolSocket = 1;
    private const int SolNetlink = 270;
    private const int SoRcvbuf = 8;
    private const int SoRcvTimeo = 20;
    private const int NetlinkAddMembership = 1;
    private const int NfnlgrpConntrackNew = 1;
    private const int ErrnoAgain = 11;
    private const int ErrnoEnobufs = 105;
    private const int ReceiveBufferSize = 256 * 1024;
    private static readonly TimeSpan ReceiveTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan LoopDelay = TimeSpan.FromMilliseconds(100);

    private readonly ConcurrentQueue<ConntrackFlow> _pending = new();
    private readonly object _gate = new();
    private Thread? _thread;
    private int _fd = -1;
    private bool _disposed;

    /// <summary>Причина, по которой подписка не работает. null — работает или ещё не запускалась.</summary>
    public string? LastFailure { get; private set; }

    /// <summary>Число потерянных событий из-за переполнения буфера ядра.</summary>
    public long LostEvents { get; private set; }

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _thread is { IsAlive: true };
            }
        }
    }

    /// <summary>Запускает фоновое чтение событий. false — подписка не удалась.</summary>
    public bool Start()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }
            if (_thread is { IsAlive: true })
            {
                return true;
            }
            if (!OperatingSystem.IsLinux())
            {
                LastFailure = "события conntrack доступны только в Linux";
                return false;
            }
            var (fd, failure) = OpenEventSocket();
            if (fd < 0)
            {
                LastFailure = failure;
                return false;
            }
            _fd = fd;
            LastFailure = null;
            _thread = new Thread(ReadLoop)
            {
                IsBackground = true,
                Name = "conntrack-events"
            };
            _thread.Start();
            return true;
        }
    }

    public IReadOnlyList<ConntrackFlow> DrainNewFlows()
    {
        if (_pending.IsEmpty)
        {
            return Array.Empty<ConntrackFlow>();
        }
        var flows = new List<ConntrackFlow>();
        while (_pending.TryDequeue(out var flow))
        {
            flows.Add(flow);
        }
        return flows;
    }

    /// <summary>Сокет netlink с подпиской на группу новых потоков conntrack.</summary>
    private static (int Fd, string? Failure) OpenEventSocket()
    {
        var fd = socket(AfNetlink, SockRaw, NetlinkNetfilter);
        if (fd < 0)
        {
            return (fd, DescribeErrno("создание сокета netlink", Marshal.GetLastWin32Error()));
        }
        if (setsockopt(fd, SolSocket, SoRcvbuf, BitConverter.GetBytes(ReceiveBufferSize), 4) < 0)
        {
            // буфер меньше запрошенного — не критично, работаем с тем, что дал ядро
        }
        var timeout = new byte[16];
        BinaryPrimitives.WriteInt64LittleEndian(timeout, (long)ReceiveTimeout.TotalSeconds);
        BinaryPrimitives.WriteInt64LittleEndian(timeout.AsSpan(8), ReceiveTimeout.Milliseconds * 1000);
        if (setsockopt(fd, SolSocket, SoRcvTimeo, timeout, (uint)timeout.Length) < 0)
        {
            var failure = DescribeErrno("настройка таймаута приёма", Marshal.GetLastWin32Error());
            close(fd);
            return (-1, failure);
        }
        var address = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(address, AfNetlink);
        if (bind(fd, address, (uint)address.Length) < 0)
        {
            var failure = DescribeErrno("привязка сокета netlink", Marshal.GetLastWin32Error());
            close(fd);
            return (-1, failure);
        }
        var group = BitConverter.GetBytes(NfnlgrpConntrackNew);
        if (setsockopt(fd, SolNetlink, NetlinkAddMembership, group, (uint)group.Length) < 0)
        {
            var failure = DescribeErrno("подписка на события conntrack", Marshal.GetLastWin32Error());
            close(fd);
            return (-1, failure);
        }
        return (fd, null);
    }

    private void ReadLoop()
    {
        var fd = _fd;
        var buffer = new byte[ReceiveBufferSize];
        var flows = new List<ConntrackFlow>();
        while (true)
        {
            lock (_gate)
            {
                if (_disposed || _thread != Thread.CurrentThread)
                {
                    return;
                }
            }
            var received = recvfrom(fd, buffer, buffer.Length, 0, null, 0);
            if (received == 0)
            {
                return;
            }
            if (received < 0)
            {
                var errno = Marshal.GetLastWin32Error();
                if (errno == ErrnoEnobufs)
                {
                    LostEvents++;
                    continue;
                }
                if (errno == ErrnoAgain)
                {
                    Thread.Sleep(LoopDelay);
                    continue;
                }
                LastFailure = DescribeErrno("чтение событий conntrack", errno);
                return;
            }
            flows.Clear();
            ConntrackNetlinkParser.ParseDatagram(buffer.AsSpan(0, received), flows);
            foreach (var flow in flows)
            {
                _pending.Enqueue(flow);
            }
        }
    }

    private static string DescribeErrno(string step, int errno)
    {
        return $"{step}: код {errno}";
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            if (_fd >= 0)
            {
                close(_fd);
                _fd = -1;
            }
            _thread = null;
        }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int socket(int domain, int type, int protocol);

    [DllImport("libc", SetLastError = true)]
    private static extern int setsockopt(int fd, int level, int option, byte[] value, uint valueLength);

    [DllImport("libc", SetLastError = true)]
    private static extern int bind(int fd, byte[] address, uint addressLength);

    [DllImport("libc", SetLastError = true)]
    private static extern int recvfrom(int fd, byte[] buffer, int length, int flags, byte[]? address, uint addressLength);

    [DllImport("libc", SetLastError = true)]
    private static extern int close(int fd);
}
