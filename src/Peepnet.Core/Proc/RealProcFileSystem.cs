using System.IO;

namespace Peepnet.Core;

public sealed class RealProcFileSystem : IProcFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public IEnumerable<string> ReadLines(string path)
    {
        return TryReadAllLines(path);
    }

    public string? ReadLink(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public IReadOnlyList<string> ListEntryNames(string path)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(path)
                .Select(entryPath => Path.GetFileName(entryPath) ?? string.Empty)
                .ToArray();
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    private static string[] TryReadAllLines(string path)
    {
        var lines = new List<string>();
        try
        {
            using var reader = new StreamReader(File.OpenRead(path));
            while (reader.ReadLine() is { } line)
            {
                lines.Add(line);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        return lines.ToArray();
    }
}
