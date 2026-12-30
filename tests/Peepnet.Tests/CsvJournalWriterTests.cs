using System.Net;
using System.Text;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class CsvJournalWriterTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid());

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

    [Fact]
    public void Constructor_CreatesFileNamedWithSessionStart()
    {
        var started = new DateTime(2026, 12, 10, 14, 5, 3);

        using (var journal = new CsvJournalWriter(_directory, started))
        {
            Assert.Equal(
                Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv"),
                journal.FilePath);
            Assert.True(File.Exists(journal.FilePath));
        }
    }

    [Fact]
    public void Constructor_WritesHeaderWithUtf8Bom()
    {
        using (new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
        }
        var file = Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv");

        var bytes = File.ReadAllBytes(file);
        Assert.True(bytes.Length >= 3);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Equal("Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен,Источник домена,Страна,Организация,Процесс в контейнере\r\n", text);
    }

    [Fact]
    public void Write_ConnectionLine()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10), "example.org", DomainSource.Dns);
        }
        var line = ReadAllLines()[1];

        Assert.Equal("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org,DNS,,,", line);
    }

    [Fact]
    public void Write_UnknownType_WrittenAsDash()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(type: ConnectionType.Unknown), new DateTime(2026, 12, 10, 14, 6, 10));
        }
        var line = ReadAllLines()[1];

        Assert.Equal("firefox,1234,2026-12-10 14:06:10,—,1.2.3.4,,,,,", line);
    }

    [Fact]
    public void Write_PtrDomain_SourceMarkedPtr()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10), "host.example.net", DomainSource.Ptr);
        }
        var line = ReadAllLines()[1];

        Assert.Equal("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,host.example.net,PTR,,,", line);
    }

    [Fact]
    public void Write_CountryAndOrganization_WrittenAsLastFields()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(
                Record(),
                new DateTime(2026, 12, 10, 14, 6, 10),
                "example.org",
                DomainSource.Dns,
                "Россия",
                "Google LLC");
        }
        var line = ReadAllLines()[1];

        Assert.Equal("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,example.org,DNS,Россия,Google LLC,", line);
    }

    [Fact]
    public void Write_OrganizationWithComma_Escaped()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(
                Record(),
                new DateTime(2026, 12, 10, 14, 6, 10),
                null,
                null,
                "Australia",
                "Cloudflare, Inc.");
        }
        var line = ReadAllLines()[1];

        Assert.Equal("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,,,Australia,\"Cloudflare, Inc.\",", line);
    }

    [Fact]
    public void Write_WithoutDomain_EmptyLastFields()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(type: ConnectionType.Udp, remoteAddress: "8.8.8.8"), new DateTime(2026, 12, 10, 14, 6, 10));
        }
        var line = ReadAllLines()[1];

        Assert.Equal("firefox,1234,2026-12-10 14:06:10,UDP,8.8.8.8,,,,,", line);
    }

    [Fact]
    public void Write_WithoutDomain_SourceNotWritten()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10), null, DomainSource.Dns);
        }
        var line = ReadAllLines()[1];

        Assert.Equal("firefox,1234,2026-12-10 14:06:10,TCP,1.2.3.4,,,,,", line);
    }

    [Fact]
    public void Write_IcmpType_TypeWrittenAsIcmp()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(type: ConnectionType.Icmp, remoteAddress: "8.8.8.8"), new DateTime(2026, 12, 10, 14, 6, 10));
        }
        var line = ReadAllLines()[1];

        Assert.Equal("firefox,1234,2026-12-10 14:06:10,ICMP,8.8.8.8,,,,,", line);
    }

    [Fact]
    public void Write_ProcessNameWithCommaAndQuotes_Escaped()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(processName: "my,app \"beta\""), new DateTime(2026, 12, 10, 14, 6, 10));
        }
        var line = ReadAllLines()[1];

        Assert.Equal("\"my,app \"\"beta\"\"\",1234,2026-12-10 14:06:10,TCP,1.2.3.4,,,,,", line);
    }

    [Fact]
    public void Write_ContainerRecord_EmptyPid()
    {
        var record = new ConnectionRecord(
            0,
            "Docker: web",
            string.Empty,
            ConnectionType.Tcp,
            IPAddress.Parse("172.17.0.2"),
            50000,
            IPAddress.Parse("1.2.3.4"),
            443,
            TcpState.Established,
            0,
            "flow:1");
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(record, new DateTime(2026, 12, 10, 14, 6, 10));
        }
        var line = ReadAllLines()[1];

        Assert.Equal("Docker: web,,2026-12-10 14:06:10,TCP,1.2.3.4,,,,,", line);
    }

    [Fact]
    public void Write_InnerProcess_LastColumn()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            var record = Record(processName: "wget") with
            {
                ProcessName = "Docker: dnstest",
                Pid = 0,
                ProcessPath = string.Empty,
                InnerProcess = "15214: wget"
            };
            journal.Write(record, new DateTime(2026, 12, 10, 14, 6, 10), "example.com", DomainSource.Dns);
        }
        var line = ReadAllLines()[1];

        Assert.Equal("Docker: dnstest,,2026-12-10 14:06:10,TCP,1.2.3.4,example.com,DNS,,,15214: wget", line);
    }

    [Fact]
    public void Write_ManyEntries_AllAppended()
    {
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10), "a.example");
            journal.Write(Record(processName: "ssh", remoteAddress: "5.6.7.8"), new DateTime(2026, 12, 10, 14, 6, 11));
        }
        var lines = ReadAllLines();

        Assert.Equal(3, lines.Length);
        Assert.Contains("ssh", lines[2]);
    }

    [Fact]
    public void Write_FlushesImmediately_FileReadableWhileOpen()
    {
        var path = Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv");
        using (var journal = new CsvJournalWriter(_directory, new DateTime(2026, 12, 10, 14, 5, 3)))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10), "example.org");

            using var reader = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var textReader = new StreamReader(reader);
            Assert.Equal("Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен,Источник домена,Страна,Организация,Процесс в контейнере", textReader.ReadLine());
            Assert.StartsWith("firefox,", textReader.ReadLine());
        }
    }

    [Fact]
    public void Constructor_ReopenedFile_NoSecondHeader()
    {
        var started = new DateTime(2026, 12, 10, 14, 5, 3);
        using (var journal = new CsvJournalWriter(_directory, started))
        {
            journal.Write(Record(), new DateTime(2026, 12, 10, 14, 6, 10));
        }

        using (var journal = new CsvJournalWriter(_directory, started))
        {
            journal.Write(Record(processName: "ssh", remoteAddress: "5.6.7.8"), new DateTime(2026, 12, 10, 14, 6, 11));
        }
        var lines = ReadAllLines();

        Assert.Equal(3, lines.Length);
        Assert.Single(lines, line => line == "Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен,Источник домена,Страна,Организация,Процесс в контейнере");
    }

    [Fact]
    public void Constructor_CustomHeader_UsedInsteadOfDefault()
    {
        using (var journal = new CsvJournalWriter(
                   _directory,
                   new DateTime(2026, 12, 10, 14, 5, 3),
                   "Process,PID,Date and time,Type,IP address,Domain,Domain source,Country,Organization"))
        {
        }
        var line = ReadAllLines()[0];

        Assert.Equal("Process,PID,Date and time,Type,IP address,Domain,Domain source,Country,Organization", line);
    }

    private string[] ReadAllLines() =>
        File.ReadAllLines(Path.Combine(_directory, "peepnet-2026-12-10_14-05-03.csv"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }
}
