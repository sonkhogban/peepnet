using System.Text;

namespace Peepnet.Core;

public sealed record JournalEntry(
    string ProcessName,
    int Pid,
    string SeenAt,
    string Type,
    string RemoteAddress,
    string Domain)
{
    public string DomainSource { get; init; } = string.Empty;

    public string Country { get; init; } = string.Empty;

    public string Organization { get; init; } = string.Empty;

    public string ContainerProcess { get; init; } = string.Empty;
}

public sealed record JournalSummary(
    string Path,
    string FileName,
    DateTime? StartedAt,
    long SizeBytes,
    int ConnectionCount);

public static class CsvJournalReader
{
    public const string FilePattern = "peepnet-*.csv";

    private const string FileNamePrefix = "peepnet-";
    private const string FileNameSuffix = ".csv";
    private const string FileNameTimeFormat = "yyyy-MM-dd_HH-mm-ss";

    public static DateTime? ParseStartedAt(string fileName)
    {
        if (!fileName.StartsWith(FileNamePrefix, StringComparison.Ordinal)
            || !fileName.EndsWith(FileNameSuffix, StringComparison.Ordinal))
        {
            return null;
        }
        var time = fileName.Substring(
            FileNamePrefix.Length,
            fileName.Length - FileNamePrefix.Length - FileNameSuffix.Length);
        if (DateTime.TryParseExact(
                time,
                FileNameTimeFormat,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out var started))
        {
            return started;
        }
        return null;
    }

    public static IReadOnlyList<JournalEntry> Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Parse(reader);
    }

    public static int Count(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Count(stream);
    }

    public static int Count(Stream stream)
    {
        var inQuotes = false;
        var field = 1;
        var digits = 0;
        var pidIsNumber = true;
        var pidIsEmpty = true;
        var count = 0;
        var buffer = new byte[64 * 1024];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                var symbol = buffer[i];
                if (symbol == '"')
                {
                    inQuotes = !inQuotes;
                }
                else if (symbol == '\n' && !inQuotes)
                {
                    if (IsEntry())
                    {
                        count++;
                    }
                    field = 1;
                    digits = 0;
                    pidIsNumber = true;
                    pidIsEmpty = true;
                }
                else if (symbol == ',' && !inQuotes)
                {
                    field++;
                }
                else if (symbol != '\r' && field == 2)
                {
                    pidIsEmpty = false;
                    if (symbol is >= (byte)'0' and <= (byte)'9')
                    {
                        digits++;
                    }
                    else
                    {
                        pidIsNumber = false;
                    }
                }
            }
        }
        if (IsEntry())
        {
            count++;
        }
        return count;

        bool IsEntry() => field >= 5 && pidIsNumber && (digits > 0 || pidIsEmpty);
    }

    public static IReadOnlyList<JournalEntry> Parse(TextReader reader)
    {
        var entries = new List<JournalEntry>();
        foreach (var fields in Records(reader))
        {
            if (TryToEntry(fields, out var entry))
            {
                entries.Add(entry);
            }
        }
        return entries;
    }

    public static bool TryToEntry(string[] fields, out JournalEntry entry)
    {
        entry = null!;
        if (fields.Length < 5)
        {
            return false;
        }
        // Контейнерные строки пишутся с пустым PID — это не порча строки.
        // Непустой мусор (шапка «PID», обрывы) по-прежнему отбрасывается.
        var pid = 0;
        if (fields[1].Length > 0
            && !int.TryParse(fields[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out pid))
        {
            return false;
        }
        entry = new JournalEntry(
            fields[0],
            pid,
            fields[2],
            fields[3],
            fields[4],
            fields.Length > 5 ? fields[5] : string.Empty)
        {
            DomainSource = fields.Length > 6 ? fields[6] : string.Empty,
            Country = fields.Length > 7 ? fields[7] : string.Empty,
            Organization = fields.Length > 8 ? fields[8] : string.Empty,
            ContainerProcess = fields.Length > 9 ? fields[9] : string.Empty
        };
        return true;
    }

    private static IEnumerable<string[]> Records(TextReader reader)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        int next;
        while ((next = reader.Read()) != -1)
        {
            var symbol = (char)next;
            if (inQuotes)
            {
                if (symbol != '"')
                {
                    field.Append(symbol);
                }
                else if (reader.Peek() == '"')
                {
                    reader.Read();
                    field.Append('"');
                }
                else
                {
                    inQuotes = false;
                }
                continue;
            }
            switch (symbol)
            {
                case '"':
                    inQuotes = true;
                    break;
                case ',':
                    fields.Add(field.ToString());
                    field.Clear();
                    break;
                case '\r':
                    break;
                case '\n':
                    fields.Add(field.ToString());
                    field.Clear();
                    yield return fields.ToArray();
                    fields.Clear();
                    break;
                default:
                    field.Append(symbol);
                    break;
            }
        }
        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            yield return fields.ToArray();
        }
    }
}
