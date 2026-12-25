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
        Func<ConnectionRecord, bool>? recordFilter = null)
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
    }

    public string JournalPath => _journal.FilePath;

    public Exception? JournalError { get; private set; }

    public IReadOnlyList<ConnectionEvent> Poll()
    {
        var records = _scanner.Scan();
        if (_containerScanner is not null)
        {
            records = records.Concat(_containerScanner()).ToList();
        }
        if (_eventRecords is not null)
        {
            var eventRecords = _eventRecords();
            if (eventRecords.Count > 0)
            {
                records = records.Concat(eventRecords).ToList();
            }
        }
        if (_recordFilter is not null)
        {
            records = records.Where(record => _recordFilter(record)).ToList();
        }
        var events = _tracker.Track(records);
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
