using System.Text;

namespace Peepnet.Core;

public static class DomainSource
{
    public const string Dns = "DNS";

    public const string Ptr = "PTR";

    public const string Sni = "SNI";
}

public sealed class CsvJournalWriter : IDisposable
{
    private const string DefaultHeader =
        "Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен,Источник домена,Страна,Организация,Процесс в контейнере";

    private readonly StreamWriter _writer;

    public string FilePath { get; }

    public CsvJournalWriter(string directory, DateTime sessionStarted, string? header = null)
    {
        Directory.CreateDirectory(directory);
        FilePath = Path.Combine(directory, $"peepnet-{sessionStarted:yyyy-MM-dd_HH-mm-ss}.csv");
        var addHeader = !File.Exists(FilePath) || new FileInfo(FilePath).Length == 0;
        var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
        _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true))
        {
            NewLine = "\r\n"
        };
        if (addHeader)
        {
            _writer.WriteLine(header ?? DefaultHeader);
        }
        _writer.Flush();
    }

    public void Write(
        ConnectionRecord connection,
        DateTime seenAt,
        string? domain = null,
        string? domainSource = null,
        string? country = null,
        string? organization = null)
    {
        var fields = new[]
        {
            connection.ProcessName,
            connection.Pid == 0 ? string.Empty : connection.Pid.ToString(),
            seenAt.ToString("yyyy-MM-dd HH:mm:ss"),
            TypeText(connection.Type),
            connection.RemoteAddress.ToString(),
            domain ?? string.Empty,
            domain is null ? string.Empty : domainSource ?? string.Empty,
            country ?? string.Empty,
            organization ?? string.Empty,
            connection.InnerProcess ?? string.Empty
        };
        var line = string.Join(",", fields.Select(Escape));
        _writer.WriteLine(line);
        _writer.Flush();
    }

    private static string TypeText(ConnectionType type)
    {
        return type switch
        {
            ConnectionType.Tcp => "TCP",
            ConnectionType.Udp => "UDP",
            ConnectionType.Icmp => "ICMP",
            _ => "—"
        };
    }

    private static string Escape(string field)
    {
        if (field.Contains(',') || field.Contains('"')
            || field.Contains('\n') || field.Contains('\r'))
        {
            return "\"" + field.Replace("\"", "\"\"") + "\"";
        }
        return field;
    }

    public void Dispose()
    {
        _writer.Dispose();
    }
}
