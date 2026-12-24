using System.Net;
using System.Text;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class DnsParserTests
{
    private const int TypeA = 1;
    private const int TypeCname = 5;
    private const int TypePtr = 12;
    private const int TypeAaaa = 28;

    private static List<byte> Header(int questionCount, int answerCount)
    {
        return new List<byte>
        {
            0x12, 0x34,
            0x81, 0x80,
            (byte)(questionCount >> 8), (byte)questionCount,
            (byte)(answerCount >> 8), (byte)answerCount,
            0x00, 0x00,
            0x00, 0x00
        };
    }

    private static void WriteName(List<byte> message, string name)
    {
        foreach (var label in name.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            message.Add((byte)label.Length);
            message.AddRange(Encoding.ASCII.GetBytes(label));
        }
        message.Add(0);
    }

    private static byte[] BuildResponse(
        string question,
        params (string Name, int Type, byte[] Rdata)[] answers)
    {
        var message = Header(1, answers.Length);
        WriteName(message, question);
        message.AddRange(new byte[] { 0x00, 0x01, 0x00, 0x01 });
        foreach (var answer in answers)
        {
            WriteName(message, answer.Name);
            message.Add((byte)(answer.Type >> 8));
            message.Add((byte)answer.Type);
            message.AddRange(new byte[] { 0x00, 0x01 });
            message.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x00 });
            message.Add((byte)(answer.Rdata.Length >> 8));
            message.Add((byte)answer.Rdata.Length);
            message.AddRange(answer.Rdata);
        }
        return message.ToArray();
    }

    private static byte[] AddressA(params byte[] bytes) => bytes;

    [Fact]
    public void ParseAnswers_AAnswer_ReturnsAddressAndDomain()
    {
        var message = BuildResponse(
            "example.com",
            ("example.com", TypeA, AddressA(142, 250, 185, 78)));

        var answers = DnsParser.ParseAnswers(message);

        var answer = Assert.Single(answers);
        Assert.Equal(IPAddress.Parse("142.250.185.78"), answer.Address);
        Assert.Equal("example.com", answer.Domain);
    }

    [Fact]
    public void ParseAnswers_AaaaAnswer_ReturnsAddressAndDomain()
    {
        var message = BuildResponse(
            "example.com",
            ("example.com", TypeAaaa, new byte[]
            {
                0x26, 0x06, 0x47, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x68, 0x10, 0x84, 0xE3
            }));

        var answers = DnsParser.ParseAnswers(message);

        var answer = Assert.Single(answers);
        Assert.Equal(IPAddress.Parse("2606:4700::6810:84E3"), answer.Address);
        Assert.Equal("example.com", answer.Domain);
    }

    [Fact]
    public void ParseAnswers_MultipleAnswers_AllParsed()
    {
        var message = BuildResponse(
            "example.com",
            ("example.com", TypeA, AddressA(1, 2, 3, 4)),
            ("example.com", TypeA, AddressA(5, 6, 7, 8)));

        var answers = DnsParser.ParseAnswers(message);

        Assert.Equal(2, answers.Count);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), answers[0].Address);
        Assert.Equal(IPAddress.Parse("5.6.7.8"), answers[1].Address);
    }

    [Fact]
    public void ParseAnswers_CompressedOwnerName_ParsedFromQuestion()
    {
        var message = Header(1, 1);
        WriteName(message, "example.com");
        message.AddRange(new byte[] { 0x00, 0x01, 0x00, 0x01 });
        message.AddRange(new byte[] { 0xC0, 0x0C });
        message.AddRange(new byte[] { 0x00, TypeA });
        message.AddRange(new byte[] { 0x00, 0x01 });
        message.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x00 });
        message.AddRange(new byte[] { 0x00, 0x04 });
        message.AddRange(AddressA(1, 2, 3, 4));

        var answers = DnsParser.ParseAnswers(message.ToArray());

        var answer = Assert.Single(answers);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), answer.Address);
        Assert.Equal("example.com", answer.Domain);
    }

    [Fact]
    public void ParseAnswers_PtrAnswer_Ignored()
    {
        var host = new List<byte>();
        WriteName(host, "lt-en-f149.ebay.com");
        var message = BuildResponse(
            "78.74.250.142.in-addr.arpa",
            ("78.74.250.142.in-addr.arpa", TypePtr, host.ToArray()));

        var answers = DnsParser.ParseAnswers(message);

        Assert.Empty(answers);
    }

    private static byte[] Name(string name)
    {
        var target = new List<byte>();
        WriteName(target, name);
        return target.ToArray();
    }

    [Fact]
    public void ParseAnswers_CnameChain_ReturnsOriginalDomain()
    {
        var message = BuildResponse(
            "ebay.com",
            ("ebay.com", TypeCname, Name("slot94343.ebay.com")),
            ("slot94343.ebay.com", TypeA, AddressA(23, 5, 5, 5)));

        var answers = DnsParser.ParseAnswers(message);

        var answer = Assert.Single(answers);
        Assert.Equal(IPAddress.Parse("23.5.5.5"), answer.Address);
        Assert.Equal("ebay.com", answer.Domain);
    }

    [Fact]
    public void ParseAnswers_DoubleCnameChain_ReturnsOriginalDomain()
    {
        var message = BuildResponse(
            "ebay.com",
            ("ebay.com", TypeCname, Name("slot94343.ebay.com")),
            ("slot94343.ebay.com", TypeCname, Name("e123.g.akamaiedge.net")),
            ("e123.g.akamaiedge.net", TypeA, AddressA(23, 5, 5, 5)),
            ("e123.g.akamaiedge.net", TypeA, AddressA(23, 5, 5, 6)));

        var answers = DnsParser.ParseAnswers(message);

        Assert.Equal(2, answers.Count);
        Assert.All(answers, answer => Assert.Equal("ebay.com", answer.Domain));
    }

    [Fact]
    public void ParseAnswers_CnameChainWithoutQuestion_HeadOfChainStored()
    {
        var message = BuildResponse(
            "foo.com",
            ("bar.com", TypeCname, Name("baz.com")),
            ("baz.com", TypeA, AddressA(1, 2, 3, 4)));

        var answers = DnsParser.ParseAnswers(message);

        var answer = Assert.Single(answers);
        Assert.Equal("bar.com", answer.Domain);
    }

    [Fact]
    public void ParseAnswers_CnameLoop_DoesNotHang()
    {
        var message = BuildResponse(
            "example.com",
            ("a.com", TypeCname, Name("b.com")),
            ("b.com", TypeCname, Name("a.com")),
            ("a.com", TypeA, AddressA(1, 2, 3, 4)));

        var answers = DnsParser.ParseAnswers(message);

        var answer = Assert.Single(answers);
        Assert.Equal("a.com", answer.Domain);
    }

    [Fact]
    public void ParseAnswers_AaaaAfterCname_ReturnsOriginalDomain()
    {
        var message = BuildResponse(
            "example.com",
            ("example.com", TypeCname, Name("edge.example.net")),
            ("edge.example.net", TypeAaaa, new byte[]
            {
                0x26, 0x06, 0x47, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00, 0x68, 0x10, 0x84, 0xE3
            }));

        var answers = DnsParser.ParseAnswers(message);

        var answer = Assert.Single(answers);
        Assert.Equal("example.com", answer.Domain);
    }

    [Fact]
    public void ParseAnswers_CnameOnly_NoAddresses_ReturnsEmpty()
    {
        var target = new List<byte>();
        WriteName(target, "canonical.example.net");
        var message = BuildResponse(
            "example.com",
            ("example.com", 5, target.ToArray()));

        var answers = DnsParser.ParseAnswers(message);

        Assert.Empty(answers);
    }

    [Fact]
    public void ParseAnswers_DomainNormalizedToLowercase()
    {
        var message = BuildResponse(
            "Example.COM",
            ("EXAMPLE.COM", TypeA, AddressA(1, 2, 3, 4)));

        var answers = DnsParser.ParseAnswers(message);

        Assert.Equal("example.com", Assert.Single(answers).Domain);
    }

    [Fact]
    public void ParseAnswers_QueryWithoutAnswers_ReturnsEmpty()
    {
        var message = BuildResponse("example.com");

        var answers = DnsParser.ParseAnswers(message);

        Assert.Empty(answers);
    }

    [Fact]
    public void ParseAnswers_TruncatedMessage_ReturnsEmpty()
    {
        var message = BuildResponse(
            "example.com",
            ("example.com", TypeA, AddressA(1, 2, 3, 4)));

        var answers = DnsParser.ParseAnswers(message[..^1]);

        Assert.Empty(answers);
    }

    [Fact]
    public void ParseAnswers_ShortMessage_ReturnsEmpty()
    {
        var answers = DnsParser.ParseAnswers(new byte[] { 1, 2, 3, 4, 5 });

        Assert.Empty(answers);
    }

    [Fact]
    public void ParseAnswers_MultipleQuestions_AllSkipped()
    {
        var message = Header(2, 1);
        WriteName(message, "first.com");
        message.AddRange(new byte[] { 0x00, 0x01, 0x00, 0x01 });
        WriteName(message, "second.com");
        message.AddRange(new byte[] { 0x00, 0x01, 0x00, 0x01 });
        WriteName(message, "second.com");
        message.AddRange(new byte[] { 0x00, TypeA });
        message.AddRange(new byte[] { 0x00, 0x01 });
        message.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x00 });
        message.AddRange(new byte[] { 0x00, 0x04 });
        message.AddRange(AddressA(1, 2, 3, 4));

        var answers = DnsParser.ParseAnswers(message.ToArray());

        var answer = Assert.Single(answers);
        Assert.Equal(IPAddress.Parse("1.2.3.4"), answer.Address);
        Assert.Equal("second.com", answer.Domain);
    }
}
