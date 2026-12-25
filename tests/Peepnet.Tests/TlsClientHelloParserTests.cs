using System.Text;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class TlsClientHelloParserTests
{
    /// <summary>Собирает ClientHello с расширением server_name и произвольными другими.</summary>
    private static byte[] ClientHello(string? serverName, params (ushort Type, byte[] Body)[] otherExtensions)
    {
        var hello = new List<byte>();
        hello.AddRange(new byte[] { 0x03, 0x03 }); // версия клиента
        hello.AddRange(new byte[32]); // случай
        hello.Add(0x00); // длина идентификатора сессии
        hello.AddRange(new byte[] { 0x00, 0x02, 0x13, 0x01 }); // шифры
        hello.Add(0x01); // метод сжатия
        hello.Add(0x00); // сжатие: нет

        var extensions = new List<byte>();
        if (serverName is not null)
        {
            var name = Encoding.ASCII.GetBytes(serverName);
            var entry = new List<byte>();
            entry.Add(0x00); // тип имени: host_name
            entry.Add((byte)(name.Length >> 8));
            entry.Add((byte)name.Length);
            entry.AddRange(name);
            // тело расширения: длина списка имён + сам список
            extensions.Add(0x00);
            extensions.Add(0x00); // тип: server_name
            extensions.Add((byte)((entry.Count + 2) >> 8));
            extensions.Add((byte)(entry.Count + 2));
            extensions.Add((byte)(entry.Count >> 8));
            extensions.Add((byte)entry.Count);
            extensions.AddRange(entry);
        }
        foreach (var (type, body) in otherExtensions)
        {
            extensions.Add((byte)(type >> 8));
            extensions.Add((byte)type);
            extensions.Add((byte)(body.Length >> 8));
            extensions.Add((byte)body.Length);
            extensions.AddRange(body);
        }
        hello.Add((byte)(extensions.Count >> 8));
        hello.Add((byte)extensions.Count);
        hello.AddRange(extensions);

        var record = new List<byte>
        {
            0x16, 0x03, 0x03,
            (byte)((hello.Count + 4) >> 8), (byte)(hello.Count + 4),
            0x01, // рукопожатие: ClientHello
            (byte)(hello.Count >> 16), (byte)(hello.Count >> 8), (byte)hello.Count
        };
        record.AddRange(hello);
        return record.ToArray();
    }

    [Fact]
    public void TryParse_ServerName_ReturnedLowercased()
    {
        var payload = ClientHello("Example.COM");

        Assert.Equal("example.com", TlsClientHelloParser.TryParseServerName(payload));
    }

    [Fact]
    public void TryParse_ServerNameNotFirstExtension_Found()
    {
        var payload = ClientHello("example.org", (0x0010, new byte[] { 0x03, 0x02 }));

        Assert.Equal("example.org", TlsClientHelloParser.TryParseServerName(payload));
    }

    [Fact]
    public void TryParse_NoServerNameExtension_Null()
    {
        var payload = ClientHello(null, (0x0010, new byte[] { 0x03, 0x02 }));

        Assert.Null(TlsClientHelloParser.TryParseServerName(payload));
    }

    [Fact]
    public void TryParse_ApplicationDataRecord_Null()
    {
        var payload = new byte[] { 0x17, 0x03, 0x03, 0x00, 0x10 };
        payload = payload.Concat(ClientHello("example.com")).ToArray();

        Assert.Null(TlsClientHelloParser.TryParseServerName(payload));
    }

    [Fact]
    public void TryParse_TruncatedHello_Null()
    {
        var payload = ClientHello("example.com")[..40];

        Assert.Null(TlsClientHelloParser.TryParseServerName(payload));
    }

    [Fact]
    public void TryParse_EmptyPayload_Null()
    {
        Assert.Null(TlsClientHelloParser.TryParseServerName(Array.Empty<byte>()));
    }

    [Fact]
    public void TryParse_Garbage_Null()
    {
        var payload = new byte[64];
        new Random(42).NextBytes(payload);

        Assert.Null(TlsClientHelloParser.TryParseServerName(payload));
    }

    [Fact]
    public void TryParse_NameWithSpaces_Null()
    {
        var payload = ClientHello("bad name.com");

        Assert.Null(TlsClientHelloParser.TryParseServerName(payload));
    }

    [Fact]
    public void TryParse_NameWithUnderscore_Accepted()
    {
        var payload = ClientHello("bad_name.example.com");

        Assert.Equal("bad_name.example.com", TlsClientHelloParser.TryParseServerName(payload));
    }

    [Fact]
    public void TryParse_SessionIdAndManyCiphers_Parsed()
    {
        var hello = new List<byte>();
        hello.AddRange(new byte[] { 0x03, 0x03 });
        hello.AddRange(new byte[32]);
        hello.Add(0x04); // идентификатор сессии
        hello.AddRange(new byte[] { 0xAA, 0xBB, 0xCC, 0xDD });
        hello.AddRange(new byte[] { 0x00, 0x06 }); // шесть байт шифров
        hello.AddRange(new byte[] { 0x13, 0x01, 0x13, 0x02, 0x13, 0x03 });
        hello.Add(0x01);
        hello.Add(0x00);
        var name = Encoding.ASCII.GetBytes("example.com");
        var entry = new List<byte> { 0x00, (byte)(name.Length >> 8), (byte)name.Length };
        entry.AddRange(name);
        var extensions = new List<byte> { 0x00, 0x00 };
        extensions.Add((byte)((entry.Count + 2) >> 8));
        extensions.Add((byte)(entry.Count + 2));
        extensions.Add((byte)(entry.Count >> 8));
        extensions.Add((byte)entry.Count);
        extensions.AddRange(entry);
        hello.Add((byte)(extensions.Count >> 8));
        hello.Add((byte)extensions.Count);
        hello.AddRange(extensions);
        var record = new List<byte>
        {
            0x16, 0x03, 0x03,
            (byte)((hello.Count + 4) >> 8), (byte)(hello.Count + 4),
            0x01, 0x00, (byte)(hello.Count >> 8), (byte)hello.Count
        };
        record.AddRange(hello);

        Assert.Equal("example.com", TlsClientHelloParser.TryParseServerName(record.ToArray()));
    }
}
