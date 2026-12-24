using System.Net;
using Peepnet.Core;

namespace Peepnet.App;

/// <summary>
/// Превращает события новых потоков conntrack в записи соединений.
/// Фоновый поток: накопленные события забираются не реже раза в ScanInterval;
/// при наличии TCP/UDP-потоков читается /proc и поток сопоставляется
/// с сокетом — запись наследует inode и процесс сокета. Записи без
/// соответствия отбрасываются: контейнерные потоки обрабатывает
/// ContainerFlowSource, несокетные протоколы и исчезнувшие сокеты
/// не атрибуцируются. Готовые записи забирает ConnectionMonitor
/// в очередном опросе и проводит их в таблицу и журнал — короткоживущие
/// (меньше секунды) соединения не теряются.
/// </summary>
public sealed class ConntrackFlowPump : IDisposable
{
    private readonly IConntrackEventSource _source;
    private readonly ConnectionScanner _scanner;
    private readonly object _gate = new();
    private readonly List<ConnectionRecord> _pending = new();
    private Thread? _thread;
    private bool _disposed;

    internal TimeSpan ScanInterval { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>Период строки счётчиков в debug.log.</summary>
    internal static readonly TimeSpan StatsInterval = TimeSpan.FromSeconds(30);

    /// <summary>Событий забрано с момента старта. Для диагностики.</summary>
    internal long TotalEvents { get; private set; }

    /// <summary>Записей передано монитору с момента старта. Для диагностики.</summary>
    internal long TotalRecords { get; private set; }

    /// <summary>Потерянных событий из-за переполнения буфера ядра.</summary>
    internal long TotalLost => _source is ConntrackEventReader reader ? reader.LostEvents : 0;

    private DateTime _lastStatsAt = DateTime.UtcNow;

    /// <summary>Причина, по которой события недоступны. null — подписка работает или не запускалась.</summary>
    public string? LastFailure => _source is ConntrackEventReader reader ? reader.LastFailure : null;

    public ConntrackFlowPump(IConntrackEventSource source, IProcFileSystem fileSystem, string procRoot = "/proc")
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
            if (_source is ConntrackEventReader reader && !reader.Start())
            {
                return false;
            }
            _thread = new Thread(PumpLoop)
            {
                IsBackground = true,
                Name = "conntrack-flow-pump"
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
                DebugLog.Info("события conntrack: сбой обработки: " + DebugLog.Describe(ex));
            }
            if (DateTime.UtcNow - _lastStatsAt >= StatsInterval)
            {
                _lastStatsAt = DateTime.UtcNow;
                DebugLog.Info($"события conntrack: событий {TotalEvents}, записей {TotalRecords}, потерь {TotalLost}");
            }
            Thread.Sleep(ScanInterval);
        }
    }

    /// <summary>Один цикл: забрать события, сопоставить с сокетами, добавить записи.</summary>
    internal void ProcessBatch()
    {
        var flows = _source.DrainNewFlows();
        if (flows.Count == 0)
        {
            return;
        }
        TotalEvents += flows.Count;
        var candidates = flows.Where(flow => flow.Type is ConnectionType.Tcp or ConnectionType.Udp).ToList();
        if (candidates.Count == 0)
        {
            return;
        }
        var sockets = _scanner.Scan();
        var added = 0;
        lock (_gate)
        {
            foreach (var flow in candidates)
            {
                if (MatchSocket(sockets, flow) is { } record)
                {
                    _pending.Add(record);
                    added++;
                }
            }
        }
        TotalRecords += added;
    }

    /// <summary>Ищет сокет, совпадающий с потоком в любом направлении.</summary>
    internal static ConnectionRecord? MatchSocket(IReadOnlyList<ConnectionRecord> sockets, ConntrackFlow flow)
    {
        foreach (var record in sockets)
        {
            if (record.Type != flow.Type)
            {
                continue;
            }
            if (EndpointEquals(record.LocalAddress, record.LocalPort, flow.OrigSource, flow.OrigSourcePort)
                && EndpointEquals(record.RemoteAddress, record.RemotePort, flow.OrigDestination, flow.OrigDestinationPort))
            {
                return record;
            }
            if (EndpointEquals(record.LocalAddress, record.LocalPort, flow.OrigDestination, flow.OrigDestinationPort)
                && EndpointEquals(record.RemoteAddress, record.RemotePort, flow.OrigSource, flow.OrigSourcePort))
            {
                return record;
            }
        }
        return null;
    }

    private static bool EndpointEquals(IPAddress left, int leftPort, IPAddress right, int rightPort)
    {
        return leftPort == rightPort && left.Equals(right);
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
            if (_source is ConntrackEventReader reader)
            {
                reader.Dispose();
            }
            _thread = null;
            _pending.Clear();
        }
    }
}
