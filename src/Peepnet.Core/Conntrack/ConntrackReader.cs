namespace Peepnet.Core;

/// <summary>
/// Читает потоки из /proc/net/nf_conntrack. Файл существует только при
/// загруженном модуле ядра nf_conntrack. Чтение требует прав root.
/// </summary>
public sealed class ConntrackReader
{
    public const string RelativePath = "net/nf_conntrack";

    private readonly IProcFileSystem _fileSystem;
    private readonly string _procRoot;

    public ConntrackReader(IProcFileSystem fileSystem, string procRoot = "/proc")
    {
        _fileSystem = fileSystem;
        _procRoot = procRoot.TrimEnd('/');
    }

    private string Path => $"{_procRoot}/{RelativePath}";

    /// <summary>Есть ли таблица conntrack (загружен ли модуль ядра).</summary>
    public bool IsAvailable => _fileSystem.FileExists(Path);

    public IReadOnlyList<ConntrackFlow> Read()
    {
        var flows = new List<ConntrackFlow>();
        if (!IsAvailable)
        {
            return flows;
        }
        foreach (var line in _fileSystem.ReadLines(Path))
        {
            var flow = ConntrackParser.ParseLine(line);
            if (flow is not null)
            {
                flows.Add(flow);
            }
        }
        return flows;
    }
}
