using System.Net;

namespace Peepnet.Core;

public sealed class ConnectionScanner
{
    private static readonly (string File, ConnectionType Type)[] Tables =
    {
        ("tcp", ConnectionType.Tcp),
        ("tcp6", ConnectionType.Tcp),
        ("udp", ConnectionType.Udp),
        ("udp6", ConnectionType.Udp),
        ("icmp", ConnectionType.Icmp),
        ("icmp6", ConnectionType.Icmp),
        ("raw", ConnectionType.Icmp),
        ("raw6", ConnectionType.Icmp),
    };

    private readonly IProcFileSystem _fileSystem;
    private readonly string _procRoot;

    public ConnectionScanner(IProcFileSystem fileSystem, string procRoot = "/proc")
    {
        _fileSystem = fileSystem;
        _procRoot = procRoot.TrimEnd('/');
    }

    public IReadOnlyList<ConnectionRecord> Scan()
    {
        var processes = new ProcProcessScanner(_fileSystem, _procRoot).Scan();
        var records = new List<ConnectionRecord>();
        foreach (var (file, type) in Tables)
        {
            var path = $"{_procRoot}/net/{file}";
            if (!_fileSystem.FileExists(path))
            {
                continue;
            }
            foreach (var line in _fileSystem.ReadLines(path))
            {
                var entry = ProcNetParser.ParseLine(line, type);
                if (entry is null)
                {
                    continue;
                }
                if (!processes.TryGetValue(entry.Inode, out var process))
                {
                    continue;
                }
                records.Add(ToRecord(process, entry));
            }
        }
        return records;
    }

    private static ConnectionRecord ToRecord(ProcessInfo process, SocketEntry entry)
    {
        return new ConnectionRecord(
            process.Pid,
            process.Name,
            process.Path,
            entry.Type,
            entry.LocalAddress,
            entry.LocalPort,
            entry.RemoteAddress,
            entry.RemotePort,
            entry.Type == ConnectionType.Tcp ? ProcNetParser.ParseTcpState(entry.State) : null,
            entry.Inode);
    }
}
