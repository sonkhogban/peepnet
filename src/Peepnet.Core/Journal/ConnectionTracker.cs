namespace Peepnet.Core;

public enum ConnectionChange
{
    Appeared,
    Disappeared
}

public sealed record ConnectionEvent(
    ConnectionChange Change,
    ConnectionRecord Connection);

public sealed class ConnectionTracker
{
    private readonly Dictionary<string, ConnectionRecord> _active = new();

    public IReadOnlyList<ConnectionEvent> Track(IReadOnlyList<ConnectionRecord> snapshot)
    {
        var events = new List<ConnectionEvent>();
        var seen = new HashSet<string>();
        foreach (var record in snapshot)
        {
            if (!seen.Add(KeyOf(record)))
            {
                continue;
            }
            if (_active.ContainsKey(KeyOf(record)))
            {
                continue;
            }
            _active[KeyOf(record)] = record;
            events.Add(new ConnectionEvent(ConnectionChange.Appeared, record));
        }
        foreach (var active in _active.Where(pair => !seen.Contains(pair.Key)))
        {
            events.Add(new ConnectionEvent(ConnectionChange.Disappeared, active.Value));
        }
        foreach (var key in _active.Keys.Where(key => !seen.Contains(key)).ToList())
        {
            _active.Remove(key);
        }
        return events;
    }

    private static string KeyOf(ConnectionRecord record)
    {
        return record.FlowKey ?? "inode:" + record.Inode;
    }
}
