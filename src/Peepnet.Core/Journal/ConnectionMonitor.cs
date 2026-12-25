using System.Net;

namespace Peepnet.Core;

public sealed class ConnectionMonitor : IDisposable
{
    private static readonly TimeSpan DefaultPtrTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(2);

    private readonly ConnectionScanner _scanner;
    private readonly Func<IReadOnlyList<ConnectionRecord>>? _containerScanner;
    private readonly Func<IReadOnlyList<ConnectionRecord>>? _eventRecords;
    private readonly Func<ConnectionRecord, bool>? _recordFilter;
    private readonly ConnectionTracker _tracker = new();
    private readonly CsvJournalWriter _journal;
    private readonly Func<DateTime> _clock;
    private readonly Func<IPAddress, DomainInfo?>? _domainLookup;
    private readonly Func<IPAddress, (string Country, string Organization)>? _geoLookup;
    private readonly Func<IPAddress, Task<string?>>? _ptrLookup;
    private readonly TimeSpan _ptrTimeout;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _queueLock = new();
    private readonly Action<string>? _diagnostic;
    private Task _pending = Task.CompletedTask;

    public ConnectionMonitor(
        IProcFileSystem fileSystem,
        string procRoot,
        string journalDirectory,
        DateTime sessionStarted,
        Func<DateTime>? clock = null,
        string? journalHeader = null,
        Func<IPAddress, DomainInfo?>? domainLookup = null,
        Func<IPAddress, (string Country, string Organization)>? geoLookup = null,
        Func<IPAddress, Task<string?>>? ptrLookup = null,
        TimeSpan? ptrTimeout = null,
        Func<IReadOnlyList<ConnectionRecord>>? containerScanner = null,
        Func<IReadOnlyList<ConnectionRecord>>? eventRecords = null,
        Func<ConnectionRecord, bool>? recordFilter = null,
        Action<string>? diagnostic = null)
    {
        _scanner = new ConnectionScanner(fileSystem, procRoot);
        _containerScanner = containerScanner;
        _eventRecords = eventRecords;
        _journal = new CsvJournalWriter(journalDirectory, sessionStarted, journalHeader);
        if (clock is null)
        {
            _clock = static () => DateTime.Now;
        }
        else
        {
            _clock = clock;
        }
        _domainLookup = domainLookup;
        _geoLookup = geoLookup;
        _ptrLookup = ptrLookup;
        _ptrTimeout = ptrTimeout ?? DefaultPtrTimeout;
        _recordFilter = recordFilter;
        _diagnostic = diagnostic;
    }

    public string JournalPath => _journal.FilePath;

    public Exception? JournalError { get; private set; }

    public IReadOnlyList<ConnectionEvent> Poll()
    {
        var scannerRecords = _scanner.Scan();
        var records = scannerRecords;
        var containerCount = 0;
        if (_containerScanner is not null)
        {
            var containerRecords = _containerScanner();
            containerCount = containerRecords.Count;
            records = records.Concat(containerRecords).ToList();
        }
        var eventCount = 0;
        if (_eventRecords is not null)
        {
            var eventRecords = _eventRecords();
            eventCount = eventRecords.Count;
            if (eventCount > 0)
            {
                records = records.Concat(eventRecords).ToList();
            }
        }
        var hiddenCount = 0;
        List<ConnectionRecord>? hiddenSamples = null;
        if (_recordFilter is not null)
        {
            var passed = new List<ConnectionRecord>();
            foreach (var record in records)
            {
                if (_recordFilter(record))
                {
                    hiddenCount++;
                    if (hiddenSamples is null)
                    {
                        hiddenSamples = new List<ConnectionRecord>();
                    }
                    if (hiddenSamples.Count < 3)
                    {
                        hiddenSamples.Add(record);
                    }
                }
                else
                {
                    passed.Add(record);
                }
            }
            records = passed;
        }
        var events = _tracker.Track(records);
        ReportDiagnostics(scannerRecords.Count, containerCount, eventCount, hiddenCount, hiddenSamples, events);
        var now = _clock();
        foreach (var journalEvent in events)
        {
            if (journalEvent.Change == ConnectionChange.Appeared && journalEvent.Connection.HasRemote)
            {
                EnqueueJournalRow(journalEvent.Connection, now);
            }
        }
        return events;
    }

    private int _diagPolls;
    private int _diagScanner;
    private int _diagContainer;
    private int _diagEvents;
    private int _diagPassed;
    private int _diagHidden;
    private int _diagAppeared;
    private int _diagDisappeared;
    private List<ConnectionRecord>? _diagSamples;

    /// <summary>Временная диагностика: раз в 100 опросов — откуда записи и куда они деваются.</summary>
    private void ReportDiagnostics(
        int scannerCount,
        int containerCount,
        int eventCount,
        int hiddenCount,
        List<ConnectionRecord>? hiddenSamples,
        IReadOnlyList<ConnectionEvent> events)
    {
        if (_diagnostic is null)
        {
            return;
        }
        _diagPolls++;
        _diagScanner += scannerCount;
        _diagContainer += containerCount;
        _diagEvents += eventCount;
        _diagPassed += scannerCount + containerCount + eventCount - hiddenCount;
        _diagHidden += hiddenCount;
        foreach (var trackerEvent in events)
        {
            if (trackerEvent.Change == ConnectionChange.Appeared)
            {
                _diagAppeared++;
            }
            else
            {
                _diagDisappeared++;
            }
        }
        if (_diagSamples is null && hiddenSamples is not null)
        {
            _diagSamples = hiddenSamples;
        }
        if (_diagPolls % 100 != 0)
        {
            return;
        }
        var text = $"опрос: за 10 с: опросов {_diagPolls}, сканер {_diagScanner}, контейнеры {_diagContainer}, события {_diagEvents}"
            + $"; после фильтра {_diagPassed}, скрыто {_diagHidden}"
            + $"; трекер: новых {_diagAppeared}, закрытых {_diagDisappeared}";
        if (_diagSamples is { } samples)
        {
            text += "; примеры скрытых: " + string.Join("; ", samples.Select(DescribeSample));
        }
        _diagnostic(text);
        _diagPolls = 0;
        _diagScanner = 0;
        _diagContainer = 0;
        _diagEvents = 0;
        _diagPassed = 0;
        _diagHidden = 0;
        _diagAppeared = 0;
        _diagDisappeared = 0;
        _diagSamples = null;
    }

    private static string DescribeSample(ConnectionRecord record)
    {
        return record.ProcessName + " (pid=" + record.Pid + ") " + record.RemoteAddress + ":" + record.RemotePort;
    }

    public Task FlushAsync()
    {
        lock (_queueLock)
        {
            return _pending;
        }
    }

    private void EnqueueJournalRow(ConnectionRecord connection, DateTime seenAt)
    {
        var info = _domainLookup?.Invoke(connection.RemoteAddress);
        var ptr = info is null ? StartPtrLookup(connection.RemoteAddress) : null;
        lock (_queueLock)
        {
            _pending = WriteJournalRowAsync(connection, seenAt, info, ptr, _pending);
        }
    }

    private Task<string?>? StartPtrLookup(IPAddress address)
    {
        if (_ptrLookup is null || _shutdown.IsCancellationRequested)
        {
            return null;
        }
        try
        {
            return _ptrLookup(address).WaitAsync(_ptrTimeout, _shutdown.Token);
        }
        catch (Exception)
        {
            return Task.FromResult<string?>(null);
        }
    }

    private async Task WriteJournalRowAsync(
        ConnectionRecord connection,
        DateTime seenAt,
        DomainInfo? info,
        Task<string?>? ptr,
        Task previous)
    {
        await previous.ConfigureAwait(false);
        string? domain = null;
        var source = string.Empty;
        if (info is not null)
        {
            domain = info.Domain;
            source = info.Source;
        }
        else
        {
            source = DomainSource.Ptr;
            if (ptr is not null)
            {
                domain = await PtrOrNull(ptr).ConfigureAwait(false);
            }
        }
        var (country, organization) = GeoColumns(connection.RemoteAddress);
        try
        {
            _journal.Write(
                connection,
                seenAt,
                domain,
                domain is null ? string.Empty : source,
                country,
                organization);
        }
        catch (Exception ex)
        {
            JournalError ??= ex;
        }
    }

    private (string Country, string Organization) GeoColumns(IPAddress address)
    {
        if (_geoLookup is null)
        {
            return (string.Empty, string.Empty);
        }
        try
        {
            return _geoLookup(address);
        }
        catch (Exception)
        {
            return (string.Empty, string.Empty);
        }
    }

    private static async Task<string?> PtrOrNull(Task<string?> task)
    {
        try
        {
            return await task.ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _shutdown.Cancel();
        try
        {
            FlushAsync().Wait(ShutdownWait);
        }
        catch (AggregateException)
        {
        }
        _journal.Dispose();
        _shutdown.Dispose();
    }
}
