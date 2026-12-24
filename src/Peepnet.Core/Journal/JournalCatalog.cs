namespace Peepnet.Core;

public static class JournalCatalog
{
    public static IReadOnlyList<JournalSummary> List(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return Array.Empty<JournalSummary>();
        }
        var summaries = new List<JournalSummary>();
        foreach (var path in Directory.EnumerateFiles(directory, CsvJournalReader.FilePattern))
        {
            summaries.Add(Summarize(path));
        }
        return summaries
            .OrderByDescending(summary => summary.StartedAt)
            .ThenByDescending(summary => summary.FileName, StringComparer.Ordinal)
            .ToArray();
    }

    private static JournalSummary Summarize(string path)
    {
        var fileName = Path.GetFileName(path);
        long size = 0;
        try
        {
            size = new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        var count = 0;
        try
        {
            count = CsvJournalReader.Count(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return new JournalSummary(path, fileName, CsvJournalReader.ParseStartedAt(fileName), size, count);
    }
}
