using System.Net;
using Peepnet.Core;

namespace Peepnet.App;

/// <summary>
/// Превращает события connect() от eBPF в записи соединений.
/// События приходят уже обогащёнными: тип сокета, локальный адрес,
/// inode и принадлежность к контейнеру прочитаны в момент события,
/// пока процесс жив. Фоновый поток: события забираются не реже раза
/// в ScanInterval и сопоставляются со свежим снимком /proc по inode
/// или по процессу и удалённой стороне — запись наследует живое
/// состояние сокета и дедуплицируется с опросом. Соединение, не
/// найденное в /proc за MatchTimeout, получает запись из полей
/// события: процесс и адрес известны точно, остальное — по мере
/// прочитанного. Записи забирает ConnectionMonitor в очередном
/// опросе: короткоживущие соединения попадают в журнал, даже если
/// умрут раньше опроса.
/// </summary>
public sealed class EbpfConnectPump : IDisposable
{
    private readonly IEbpfConnectSource _source;
    private readonly ConnectionScanner _scanner;
    private readonly object _gate = new();
    private readonly List<ConnectionRecord> _pending = new();
    private readonly List<WaitingEvent> _waiting = new();
    private long _ephemeralCounter;
    private Thread? _thread;
    private bool _disposed;

    internal TimeSpan ScanInterval { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>Сколько событие ждёт совпадения с сокетом в /proc.</summary>
    internal TimeSpan MatchTimeout { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Период строки счётчиков в debug.log.</summary>
    internal static readonly TimeSpan StatsInterval = TimeSpan.FromSeconds(30);

    /// <summary>Событий забрано с момента старта. Для диагностики.</summary>
    internal long TotalEvents { get; private set; }

    /// <summary>Записей с сокетом из /proc передано монитору. Для диагностики.</summary>
    internal long TotalMatched { get; private set; }

    /// <summary>Эфемерных записей (сокета уже нет) передано монитору.</summary>
    internal long TotalEphemeral { get; private set; }

    /// <summary>Событий ждёт совпадения прямо сейчас.</summary>
    internal int WaitingCount
    {
        get
        {
            lock (_gate)
            {
                return _waiting.Count;
            }
        }
    }

    private DateTime _lastStatsAt = DateTime.UtcNow;

    /// <summary>Причина, по которой события недоступны. null — подписка работает или не запускалась.</summary>
    public string? LastFailure => _source is EbpfConnectEventSource source ? source.LastFailure : null;

    public EbpfConnectPump(
        IEbpfConnectSource source,
        IProcFileSystem fileSystem,
        string procRoot = "/proc")
    {
        _source = source;
        _scanner = new ConnectionScanner(fileSystem, procRoot);
    }

    /// <summary>Запускает фоновую обработку событий. false — события недоступны.</summary>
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
            if (_source is EbpfConnectEventSource source && !source.Start())
            {
                return false;
            }
            _thread = new Thread(PumpLoop)
            {
                IsBackground = true,
                Name = "ebpf-connect-pump"
            };
            _thread.Start();
            return true;
        }
    }

    /// <summary>Отдаёт накопленные записи и очищает накопитель.</summary>
    public IReadOnlyList<ConnectionRecord> ConsumePending()
    {
        lock (_gate)
        {
            if (_pending.Count == 0)
            {
                return Array.Empty<ConnectionRecord>();
            }
            var records = _pending.ToList();
            _pending.Clear();
            return records;
        }
    }

    private void PumpLoop()
    {
        while (true)
        {
            lock (_gate)
            {
                if (_disposed || _thread != Thread.CurrentThread)
                {
                    return;
                }
            }
            try
            {
                ProcessBatch();
            }
            catch (Exception ex)
            {
                DebugLog.Info("ebpf: сбой обработки: " + DebugLog.Describe(ex));
            }
            if (DateTime.UtcNow - _lastStatsAt >= StatsInterval)
            {
                _lastStatsAt = DateTime.UtcNow;
                DebugLog.Info($"ebpf: событий {TotalEvents}, с сокетом {TotalMatched}, эфемерных {TotalEphemeral}, {DescribeSourceState()}");
            }
            Thread.Sleep(ScanInterval);
        }
    }

    /// <summary>Честное состояние помощника: ready или причина, почему нет.</summary>
    private string DescribeSourceState()
    {
        if (_source is EbpfConnectEventSource source)
        {
            return source.IsReady
                ? "помощник: ready"
                : "помощник: не готов" + (source.LastFailure is null ? string.Empty : " (" + source.LastFailure + ")");
        }
        return "помощник: ?" ;
    }

    /// <summary>Один цикл: забрать события, сопоставить с сокетами, добавить записи.</summary>
    internal void ProcessBatch()
    {
        var events = _source.DrainConnects();
        var now = DateTime.UtcNow;
        lock (_gate)
        {
            foreach (var parsed in events)
            {
                _waiting.Add(new WaitingEvent(parsed, now));
            }
            if (_waiting.Count == 0)
            {
                return;
            }
        }
        TotalEvents += events.Count;
        var sockets = _scanner.Scan();
        lock (_gate)
        {
            for (var index = _waiting.Count - 1; index >= 0; index--)
            {
                var waiting = _waiting[index];
                if (MatchSocket(sockets, waiting.Event) is { } record)
                {
                    _pending.Add(record);
                    _waiting.RemoveAt(index);
                    TotalMatched++;
                }
                else if (now - waiting.FirstSeenAt >= MatchTimeout)
                {
                    _pending.Add(BuildRecordFromEvent(waiting.Event));
                    _waiting.RemoveAt(index);
                    TotalEphemeral++;
                }
            }
        }
    }

    /// <summary>Ищет сокет процесса: сначала точное совпадение по inode
    /// сокета события, затем по процессу и удалённой стороне.</summary>
    internal static ConnectionRecord? MatchSocket(IReadOnlyList<ConnectionRecord> sockets, EbpfConnectEvent parsed)
    {
        foreach (var record in sockets)
        {
            if (parsed.Inode > 0 && record.Inode == parsed.Inode)
            {
                return record;
            }
            if (record.Pid != parsed.Pid)
            {
                continue;
            }
            if (record.RemotePort == parsed.RemotePort && record.RemoteAddress.Equals(parsed.RemoteAddress))
            {
                return record;
            }
        }
        return null;
    }

    /// <summary>Запись для соединения, чей сокет не найден в /proc: процесс
    /// мёртв или его сеть невидима опросу (контейнер). Всё, что обогащение
    /// успело прочитать в момент события, — уже в событии: тип сокета,
    /// локальный адрес, inode, имя и путь процесса. Неизвестный тип
    /// остаётся неизвестным — прочерк вместо неверного «TCP».</summary>
    private ConnectionRecord BuildRecordFromEvent(EbpfConnectEvent parsed)
    {
        var flowKey = parsed.Inode > 0
            ? null
            : "ebpf:" + Interlocked.Increment(ref _ephemeralCounter);
        TcpState? state;
        if (parsed.SocketType == ConnectionType.Tcp)
        {
            state = parsed.State ?? TcpState.SynSent;
        }
        else if (parsed.SocketType == ConnectionType.Udp)
        {
            state = null;
        }
        else
        {
            state = TcpState.SynSent;
        }
        return new ConnectionRecord(
            parsed.Pid,
            parsed.ProcessName,
            parsed.ProcessPath,
            parsed.SocketType ?? ConnectionType.Unknown,
            parsed.LocalAddress ?? IPAddress.Any,
            parsed.LocalPort ?? 0,
            parsed.RemoteAddress,
            parsed.RemotePort,
            state,
            parsed.Inode,
            flowKey);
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
            if (_source is EbpfConnectEventSource source)
            {
                source.Dispose();
            }
            _thread = null;
            _pending.Clear();
            _waiting.Clear();
        }
    }

    private sealed record WaitingEvent(EbpfConnectEvent Event, DateTime FirstSeenAt);
}
