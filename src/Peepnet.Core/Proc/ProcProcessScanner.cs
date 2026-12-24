using System.Globalization;
using System.IO;

namespace Peepnet.Core;

public sealed class ProcProcessScanner
{
    private readonly IProcFileSystem _fileSystem;
    private readonly string _procRoot;

    public ProcProcessScanner(IProcFileSystem fileSystem, string procRoot = "/proc")
    {
        _fileSystem = fileSystem;
        _procRoot = procRoot.TrimEnd('/');
    }

    public IReadOnlyDictionary<long, ProcessInfo> Scan()
    {
        var map = new Dictionary<long, ProcessInfo>();
        foreach (var entryName in _fileSystem.ListEntryNames(_procRoot))
        {
            if (!int.TryParse(entryName, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pid))
            {
                continue;
            }
            var exe = _fileSystem.ReadLink($"{_procRoot}/{pid}/exe");
            var comm = _fileSystem.ReadLines($"{_procRoot}/{pid}/comm").FirstOrDefault();
            var name = comm;
            if (string.IsNullOrWhiteSpace(name))
            {
                name = exe is not null ? Path.GetFileName(exe) : pid.ToString(CultureInfo.InvariantCulture);
            }
            var fdDirectory = $"{_procRoot}/{pid}/fd";
            if (!_fileSystem.DirectoryExists(fdDirectory))
            {
                continue;
            }
            foreach (var fdName in _fileSystem.ListEntryNames(fdDirectory))
            {
                var inode = ParseSocketInode(_fileSystem.ReadLink($"{fdDirectory}/{fdName}"));
                if (inode is null)
                {
                    continue;
                }
                map[inode.Value] = new ProcessInfo(pid, name, exe ?? string.Empty);
            }
        }
        return map;
    }

    internal static long? ParseSocketInode(string? link)
    {
        const string prefix = "socket:[";
        if (link is null || !link.StartsWith(prefix, StringComparison.Ordinal) || !link.EndsWith("]", StringComparison.Ordinal))
        {
            return null;
        }
        var digits = link.Substring(prefix.Length, link.Length - prefix.Length - 1);
        return long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var inode) && inode > 0
            ? inode
            : null;
    }
}
