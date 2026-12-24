using System.Net;
using System.Text;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class JournalCatalogTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid());

    private const string Header = "Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен";

    private void WriteJournal(string fileName, params string[] lines)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllLines(
            Path.Combine(_directory, fileName),
            new[] { Header }.Concat(lines),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    [Fact]
    public void List_ReturnsOnlyPeepnetCsv_NewestFirst()
    {
        WriteJournal(
            "peepnet-2026-12-10_14-05-03.csv",
            "firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org");
        WriteJournal(
            "peepnet-2026-12-16_09-00-00.csv",
            "ssh,1,2026-12-16 09:00:05,TCP,5.6.7.8,");
        WriteJournal("notes.csv", "x,1,2026-12-16 09:00:05,TCP,5.6.7.8,");
        File.WriteAllText(Path.Combine(_directory, "peepnet-2026-12-17_09-00-00.pcap"), "x");

        var summaries = JournalCatalog.List(_directory);

        Assert.Equal(
            new[] { "peepnet-2026-12-16_09-00-00.csv", "peepnet-2026-12-10_14-05-03.csv" },
            summaries.Select(summary => summary.FileName));
        Assert.Equal(new DateTime(2026, 12, 16, 9, 0, 0), summaries[0].StartedAt);
        Assert.Equal(new DateTime(2026, 12, 10, 14, 5, 3), summaries[1].StartedAt);
        Assert.Equal(1, summaries[0].ConnectionCount);
        Assert.Equal(new FileInfo(summaries[0].Path).Length, summaries[0].SizeBytes);
    }

    [Fact]
    public void List_CountsConnections_WithoutHeaderLine()
    {
        WriteJournal(
            "peepnet-2026-12-10_14-05-03.csv",
            "a,1,2026-12-10 14:06:10,TCP,1.1.1.1,",
            "b,2,2026-12-10 14:06:11,UDP,2.2.2.2,x.org",
            "c,3,2026-12-10 14:06:12,TCP,3.3.3.3,");

        var summary = Assert.Single(JournalCatalog.List(_directory));

        Assert.Equal(3, summary.ConnectionCount);
    }

    [Fact]
    public void List_HeaderOnlyJournal_HasZeroConnections()
    {
        WriteJournal("peepnet-2026-12-10_14-05-03.csv");

        Assert.Equal(0, Assert.Single(JournalCatalog.List(_directory)).ConnectionCount);
    }

    [Fact]
    public void List_LastLineWithoutNewline_IsCounted()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(
            Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv"),
            Header + "\r\nfirefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,");

        Assert.Equal(1, Assert.Single(JournalCatalog.List(_directory)).ConnectionCount);
    }

    [Fact]
    public void List_JournalWrittenByWriter_FoundWithSessionStart()
    {
        var record = new ConnectionRecord(
            1234, "firefox", "/usr/bin/firefox", ConnectionType.Tcp,
            IPAddress.Loopback, 50000, IPAddress.Parse("1.2.3.4"), 443, TcpState.Established, 999);
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(record, new DateTime(2026, 12, 10, 14, 6, 10), "example.org");
        }

        var summary = Assert.Single(JournalCatalog.List(_directory));

        Assert.Equal("peepnet-2026-12-10_14-05-03.csv", summary.FileName);
        Assert.Equal(new DateTime(2026, 12, 10, 14, 5, 3), summary.StartedAt);
        Assert.Equal(1, summary.ConnectionCount);
    }

    [Fact]
    public void List_UnknownFileName_ShownLast()
    {
        WriteJournal("peepnet-2026-12-10_14-05-03.csv", "a,1,2026-12-10 14:06:10,TCP,1.1.1.1,");
        WriteJournal("peepnet-old.csv", "a,1,2026-12-10 14:06:10,TCP,1.1.1.1,");

        var summaries = JournalCatalog.List(_directory);

        Assert.Equal(2, summaries.Count);
        Assert.Equal("peepnet-old.csv", summaries[^1].FileName);
        Assert.Null(summaries[^1].StartedAt);
    }

    [Fact]
    public void List_EmptyDirectory_ReturnsEmpty()
    {
        Directory.CreateDirectory(_directory);

        Assert.Empty(JournalCatalog.List(_directory));
    }

    [Fact]
    public void List_MissingDirectory_ReturnsEmpty()
    {
        Assert.Empty(JournalCatalog.List(Path.Combine(_directory, "missing")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }
}
