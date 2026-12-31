using System.Globalization;
using System.Net;
using System.Text;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class CsvJournalReaderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid());

    private const string Header = "Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен";

    private static ConnectionRecord Record(
        string processName = "firefox",
        ConnectionType type = ConnectionType.Tcp,
        string remoteAddress = "1.2.3.4") =>
        new(
            1234,
            processName,
            "/usr/bin/firefox",
            type,
            IPAddress.Loopback,
            50000,
            IPAddress.Parse(remoteAddress),
            443,
            type == ConnectionType.Tcp ? TcpState.Established : null,
            999);

    private static ConnectionRecord ContainerRecord() =>
        new(
            0,
            "Docker: webtest",
            string.Empty,
            ConnectionType.Udp,
            IPAddress.Parse("172.17.0.2"),
            40000,
            IPAddress.Parse("192.168.100.1"),
            53,
            null,
            0,
            FlowKey: "flow:1",
            InnerProcess: "15214: wget");

    [Fact]
    public void Read_ContainerRowWithEmptyPid_IsNotLost()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10), "example.org", DomainSource.Dns, "США", "Google LLC");
            journal.Write(ContainerRecord(), new DateTime(2026, 12, 10, 14, 6, 11));
        }

        var entries = CsvJournalReader.Read(Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv"));

        Assert.Equal(2, entries.Count);
        Assert.Equal("Docker: webtest", entries[1].ProcessName);
        Assert.Equal(0, entries[1].Pid);
        Assert.Equal("15214: wget", entries[1].ContainerProcess);
    }

    [Fact]
    public void Parse_ContainerRowWithEmptyPid_GarbagePidStillRejected()
    {
        var entries = CsvJournalReader.Parse(new StringReader(
            Header + "\r\n"
            + "Docker: webtest,,2026-12-10 14:06:11,UDP,192.168.100.1,,DNS,Германия,,15214: wget\r\n"
            + "firefox,abc,2026-12-10 14:06:10,TCP,1.2.3.4,\r\n"));

        var entry = Assert.Single(entries);

        Assert.Equal(0, entry.Pid);
        Assert.Equal("15214: wget", entry.ContainerProcess);
    }

    [Fact]
    public void Count_ContainerRows_AreCounted()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10));
            journal.Write(ContainerRecord(), new DateTime(2026, 12, 10, 14, 6, 11));
            journal.Write(ContainerRecord(), new DateTime(2026, 12, 10, 14, 6, 12));

            Assert.Equal(3, CsvJournalReader.Count(journal.FilePath));
        }
    }

    [Fact]
    public void Read_FileWrittenByJournal_ReturnsEntries()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10), "example.org", DomainSource.Dns, "США", "Google LLC");
            journal.Write(Record(processName: "ssh", remoteAddress: "5.6.7.8"), new DateTime(2026, 12, 10, 14, 6, 11));
        }

        var entries = CsvJournalReader.Read(Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv"));

        Assert.Equal(2, entries.Count);
        Assert.Equal(
            new JournalEntry("firefox", 1234, "2026-12-10 14:06:10", "TCP", "1.2.3.4", "example.org")
            {
                DomainSource = DomainSource.Dns,
                Country = "США",
                Organization = "Google LLC"
            },
            entries[0]);
        Assert.Equal(
            new JournalEntry("ssh", 1234, "2026-12-10 14:06:11", "TCP", "5.6.7.8", string.Empty),
            entries[1]);
    }

    [Fact]
    public void Read_FileStillOpenForWriting_ReadsFlushedLines()
    {
        var path = Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv");
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10), "example.org");

            Assert.Single(CsvJournalReader.Read(path));
        }
    }

    [Fact]
    public void Count_FileStillOpenForWriting_CountsFlushedLines()
    {
        var path = Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv");
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10), "example.org");
            journal.Write(Record(processName: "a,b\"c"), new DateTime(2026, 12, 10, 14, 6, 11));

            Assert.Equal(2, CsvJournalReader.Count(path));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("\r\n")]
    [InlineData("\uFEFFИмя процесса,PID,Дата и время,Тип,IP-адрес,Домен\r\n")]
    [InlineData("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org")]
    [InlineData("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,\r\nssh,1,2026-12-10 14:06:11,UDP,5.6.7.8,x.org\r\n")]
    [InlineData("\"a\r\nb\",1234,2026-12-10 14:06:10,UDP,8.8.8.8,\r\n\"my,app \"\"beta\"\"\",1,2026-12-10 14:06:11,TCP,5.6.7.8,\r\n")]
    [InlineData("garbage\r\n\r\nfirefox,abc,2026-12-10 14:06:10,TCP,1.2.3.4,\r\nfirefox,1234,2026-12-10\r\nfirefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org\r\n")]
    [InlineData("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org\r\nfirefox,1234,2026-12-10 14:0")]
    [InlineData("\"1234\",x\nx\n1,2026-12-10 14:06:10,TCP,1.2.3.4,\r\nfirefox,,2026-12-10 14:06:10,TCP,1.2.3.4,\nfirefox, 1234,2026-12-10 14:06:10,TCP,1.2.3.4,")]
    [InlineData("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,\r\n\"unterminated,1234,2026-12-10 14:06:11,TCP,5.6.7.8,")]
    public void Count_MatchesNumberOfParsedEntries(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));

        Assert.Equal(CsvJournalReader.Parse(new StringReader(text)).Count, CsvJournalReader.Count(stream));
    }

    [Theory]
    [InlineData("Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен")]
    [InlineData("Process,PID,Date and time,Type,IP address,Domain")]
    public void Parse_SkipsHeaderLine(string header)
    {
        var entries = CsvJournalReader.Parse(
            new StringReader(header + "\r\nfirefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org\r\n"));

        Assert.Equal("firefox", Assert.Single(entries).ProcessName);
    }

    [Fact]
    public void Parse_QuotedFieldWithCommaAndQuotes()
    {
        var entries = CsvJournalReader.Parse(
            new StringReader("\"my,app \"\"beta\"\"\",1234,2026-12-10 14:06:10,TCP,1.2.3.4,\r\n"));

        Assert.Equal("my,app \"beta\"", Assert.Single(entries).ProcessName);
    }

    [Fact]
    public void Parse_QuotedFieldWithNewline()
    {
        var entries = CsvJournalReader.Parse(new StringReader(
            "\"a\r\nb\",1234,2026-12-10 14:06:10,UDP,8.8.8.8,\r\n"
            + "ssh,1,2026-12-10 14:06:11,TCP,5.6.7.8,\r\n"));

        Assert.Equal(2, entries.Count);
        Assert.Equal("a\r\nb", entries[0].ProcessName);
        Assert.Equal("ssh", entries[1].ProcessName);
    }

    [Fact]
    public void Parse_SkipsMalformedAndEmptyLines()
    {
        var text = Header + "\r\n"
            + "garbage\r\n"
            + "\r\n"
            + "firefox,abc,2026-12-10 14:06:10,TCP,1.2.3.4,\r\n"
            + "firefox,1234,2026-12-10\r\n"
            + "firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org\r\n";

        var entry = Assert.Single(CsvJournalReader.Parse(new StringReader(text)));

        Assert.Equal("example.org", entry.Domain);
    }

    [Fact]
    public void Parse_HalfWrittenLastLine_IsSkipped()
    {
        var entries = CsvJournalReader.Parse(new StringReader(
            "firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org\r\n"
            + "firefox,1234,2026-12-10 14:0"));

        Assert.Single(entries);
    }

    [Fact]
    public void Parse_LineWithoutNewlineAtEnd_IsRead()
    {
        var entries = CsvJournalReader.Parse(
            new StringReader("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org"));

        Assert.Equal("example.org", Assert.Single(entries).Domain);
    }

    [Fact]
    public void Parse_EmptyText_ReturnsNothing()
    {
        Assert.Empty(CsvJournalReader.Parse(new StringReader(string.Empty)));
    }

    [Fact]
    public void Parse_SeventhField_IsDomainSource()
    {
        var entries = CsvJournalReader.Parse(new StringReader(
            "firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,host.example.net,PTR\r\n"
            + "ssh,1,2026-12-10 14:06:11,TCP,5.6.7.8,example.org,DNS\r\n"));

        Assert.Equal(DomainSource.Ptr, entries[0].DomainSource);
        Assert.Equal(DomainSource.Dns, entries[1].DomainSource);
    }

    [Fact]
    public void Parse_CountryAndOrganizationFields_AreRead()
    {
        var entries = CsvJournalReader.Parse(new StringReader(
            "firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org,DNS,США,Google LLC\r\n"
            + "ssh,1,2026-12-10 14:06:11,TCP,5.6.7.8,,PTR,Россия,\"Cloudflare, Inc.\"\r\n"));

        Assert.Equal("США", entries[0].Country);
        Assert.Equal("Google LLC", entries[0].Organization);
        Assert.Equal("Россия", entries[1].Country);
        Assert.Equal("Cloudflare, Inc.", entries[1].Organization);
    }

    [Fact]
    public void Parse_OldFormats_CountryAndOrganizationEmpty()
    {
        var entries = CsvJournalReader.Parse(new StringReader(
            "firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org\r\n"
            + "ssh,1,2026-12-10 14:06:11,TCP,5.6.7.8,host.example.net,PTR\r\n"));

        Assert.All(entries, entry =>
        {
            Assert.Equal(string.Empty, entry.Country);
            Assert.Equal(string.Empty, entry.Organization);
        });
    }

    [Fact]
    public void Parse_OldJournalWithoutSourceColumn_SourceIsEmpty()
    {
        var entries = CsvJournalReader.Parse(new StringReader(
            "firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org\r\n"));

        Assert.Equal(string.Empty, Assert.Single(entries).DomainSource);
    }

    [Fact]
    public void Parse_Ipv6Address_KeptAsIs()
    {
        var entries = CsvJournalReader.Parse(
            new StringReader("firefox,1234,2026-12-10 14:06:10,TCP,2001:db8::1,\r\n"));

        Assert.Equal("2001:db8::1", Assert.Single(entries).RemoteAddress);
    }

    [Fact]
    public void Read_MissingFile_ThrowsIoException()
    {
        Assert.ThrowsAny<IOException>(
            () => CsvJournalReader.Read(Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv")));
    }

    [Theory]
    [InlineData("peepnet-2026-12-10_14-05-03.csv", "2026-12-10 14:05:03")]
    [InlineData("peepnet-2026-01-02_03-04-05.csv", "2026-01-02 03:04:05")]
    [InlineData("peepnet-2026-1-1_0-0-0.csv", null)]
    [InlineData("peepnet-2026-12-10_14-05-03.pcap", null)]
    [InlineData("other-2026-12-10_14-05-03.csv", null)]
    [InlineData("peepnet-.csv", null)]
    public void ParseStartedAt_ParsesTimeFromJournalFileName(string fileName, string? expected)
    {
        DateTime? started = expected is null
            ? null
            : DateTime.ParseExact(expected, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        Assert.Equal(started, CsvJournalReader.ParseStartedAt(fileName));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }
}
