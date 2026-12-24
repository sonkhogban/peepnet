using Peepnet.Core;

namespace Peepnet.Tests;

internal sealed class FakeProcFileSystem : IProcFileSystem
{
    private readonly Dictionary<string, string[]> _files = new();
    private readonly Dictionary<string, string> _links = new();
    private readonly Dictionary<string, string[]> _directories = new();

    public void AddFile(string path, params string[] lines)
    {
        _files[path] = lines;
    }

    public void AddLink(string path, string target)
    {
        _links[path] = target;
    }

    public void AddDirectory(string path, params string[] entryNames)
    {
        _directories[path] = entryNames;
    }

    public bool FileExists(string path) => _files.ContainsKey(path);

    public bool DirectoryExists(string path) => _directories.ContainsKey(path);

    public IEnumerable<string> ReadLines(string path) =>
        _files.TryGetValue(path, out var lines) ? lines : Array.Empty<string>();

    public string? ReadLink(string path) => _links.TryGetValue(path, out var target) ? target : null;

    public IReadOnlyList<string> ListEntryNames(string path) =>
        _directories.TryGetValue(path, out var names) ? names : Array.Empty<string>();
}
