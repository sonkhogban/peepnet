namespace Peepnet.Core;

public interface IProcFileSystem
{
    bool FileExists(string path);

    bool DirectoryExists(string path);

    IEnumerable<string> ReadLines(string path);

    string? ReadLink(string path);

    IReadOnlyList<string> ListEntryNames(string path);
}
