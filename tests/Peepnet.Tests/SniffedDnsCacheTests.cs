using System.Net;
using System.Text;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class SniffedDnsCacheTests
{
    private static byte[] Response(string domain, params byte[] address)
    {
        var message = new List<byte>
        {
            0x12, 0x34, 0x81, 0x80,
            0x00, 0x01, 0x00, 0x01,
            0x00, 0x00, 0x00, 0x00
        };
        foreach (var label in domain.Split('.'))
        {
            message.Add((byte)label.Length);
            message.AddRange(Encoding.ASCII.GetBytes(label));
        }
        message.Add(0);
        message.AddRange(new byte[] { 0x00, 0x01, 0x00, 0x01 });
        foreach (var label in domain.Split('.'))
        {
            message.Add((byte)label.Length);
            message.AddRange(Encoding.ASCII.GetBytes(label));
        }
        message.Add(0);
        message.AddRange(new byte[] { 0x00, 0x01 });
        message.AddRange(new byte[] { 0x00, 0x01 });
        message.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x00 });
        message.AddRange(new byte[] { 0x00, (byte)address.Length });
        message.AddRange(address);
        return message.ToArray();
    }

    [Fact]
    public void OnMessage_AAnswer_TryGetReturnsDomain()
    {
        var cache = new SniffedDnsCache();

        cache.OnMessage(Response("example.com", 1, 2, 3, 4));

        Assert.Equal("example.com", cache.TryGet(IPAddress.Parse("1.2.3.4")));
    }

    [Fact]
    public void OnMessage_SecondAnswerForSameAddress_LastWins()
    {
        var cache = new SniffedDnsCache();

        cache.OnMessage(Response("old.example.com", 1, 2, 3, 4));
        cache.OnMessage(Response("new.example.com", 1, 2, 3, 4));

        Assert.Equal("new.example.com", cache.TryGet(IPAddress.Parse("1.2.3.4")));
    }

    [Fact]
    public void OnMessage_TwoNamesForSameAddress_TryGetAllReturnsBothInOrder()
    {
        var cache = new SniffedDnsCache();

        cache.OnMessage(Response("example.org", 1, 2, 3, 4));
        cache.OnMessage(Response("download.db-ip.com", 1, 2, 3, 4));

        var names = cache.TryGetAll(IPAddress.Parse("1.2.3.4"));
        Assert.Equal(new[] { "example.org", "download.db-ip.com" }, names);
    }

    [Fact]
    public void OnMessage_RepeatedName_NotDuplicatedInTryGetAll()
    {
        var cache = new SniffedDnsCache();

        cache.OnMessage(Response("example.org", 1, 2, 3, 4));
        cache.OnMessage(Response("example.org", 1, 2, 3, 4));

        var names = cache.TryGetAll(IPAddress.Parse("1.2.3.4"));
        Assert.Equal(new[] { "example.org" }, names);
    }

    [Fact]
    public void TryGetAll_UnknownAddress_ReturnsEmpty()
    {
        var cache = new SniffedDnsCache();

        Assert.Empty(cache.TryGetAll(IPAddress.Parse("9.9.9.9")));
    }

    [Fact]
    public void Import_SavedEntry_TryGetAllContainsName()
    {
        var cache = new SniffedDnsCache();

        cache.Import(new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("1.2.3.4")] = "example.com"
        });

        Assert.Equal(new[] { "example.com" }, cache.TryGetAll(IPAddress.Parse("1.2.3.4")));
    }

    [Fact]
    public void OnMessage_MultipleMessages_AllAvailable()
    {
        var cache = new SniffedDnsCache();

        cache.OnMessage(Response("example.com", 1, 2, 3, 4));
        cache.OnMessage(Response("example.org", 5, 6, 7, 8));

        Assert.Equal("example.com", cache.TryGet(IPAddress.Parse("1.2.3.4")));
        Assert.Equal("example.org", cache.TryGet(IPAddress.Parse("5.6.7.8")));
    }

    [Fact]
    public void OnMessage_MalformedMessage_Ignored()
    {
        var cache = new SniffedDnsCache();

        cache.OnMessage(new byte[] { 1, 2, 3 });

        Assert.Null(cache.TryGet(IPAddress.Parse("1.2.3.4")));
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void TryGet_UnknownAddress_ReturnsNull()
    {
        var cache = new SniffedDnsCache();

        Assert.Null(cache.TryGet(IPAddress.Parse("9.9.9.9")));
    }

    [Fact]
    public void Import_SavedEntries_AvailableThroughTryGet()
    {
        var cache = new SniffedDnsCache();
        var saved = new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("1.2.3.4")] = "example.com"
        };

        cache.Import(saved);

        Assert.Equal("example.com", cache.TryGet(IPAddress.Parse("1.2.3.4")));
    }

    [Fact]
    public void RememberSni_TryGetReturnsSniName()
    {
        var cache = new SniffedDnsCache();

        cache.RememberSni(IPAddress.Parse("1.2.3.4"), "example.com");

        Assert.Equal("example.com", cache.TryGet(IPAddress.Parse("1.2.3.4")));
        Assert.Equal("example.com", cache.TryGetSni(IPAddress.Parse("1.2.3.4")));
    }

    [Fact]
    public void RememberSni_OverDnsName_SniWinsInTryGet()
    {
        var cache = new SniffedDnsCache();
        cache.OnMessage(Response("example.org", 1, 2, 3, 4));

        cache.RememberSni(IPAddress.Parse("1.2.3.4"), "example.com");

        Assert.Equal("example.com", cache.TryGet(IPAddress.Parse("1.2.3.4")));
        Assert.Equal("example.org", cache.TryGetDns(IPAddress.Parse("1.2.3.4")));
    }

    [Fact]
    public void RememberSni_NameAppearsInTryGetAll()
    {
        var cache = new SniffedDnsCache();
        cache.OnMessage(Response("example.org", 1, 2, 3, 4));

        cache.RememberSni(IPAddress.Parse("1.2.3.4"), "example.com");

        Assert.Equal(new[] { "example.org", "example.com" }, cache.TryGetAll(IPAddress.Parse("1.2.3.4")));
    }

    [Fact]
    public void ImportSni_LoadedName_AvailableAsSni()
    {
        var cache = new SniffedDnsCache();

        cache.ImportSni(new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("1.2.3.4")] = "example.com"
        });

        Assert.Equal("example.com", cache.TryGetSni(IPAddress.Parse("1.2.3.4")));
        Assert.Equal(new[] { "example.com" }, cache.TryGetAll(IPAddress.Parse("1.2.3.4")));
    }

    [Fact]
    public void SnapshotWithSources_SniAndDnsMarked()
    {
        var cache = new SniffedDnsCache();
        cache.OnMessage(Response("example.org", 1, 2, 3, 4));
        cache.RememberSni(IPAddress.Parse("5.6.7.8"), "example.com");

        var snapshot = cache.SnapshotWithSources();

        var dnsEntry = Assert.Single(snapshot.Where(entry => entry.Address.Equals(IPAddress.Parse("1.2.3.4"))));
        Assert.False(dnsEntry.FromSni);
        var sniEntry = Assert.Single(snapshot.Where(entry => entry.Address.Equals(IPAddress.Parse("5.6.7.8"))));
        Assert.True(sniEntry.FromSni);
        Assert.Equal("example.com", sniEntry.Domain);
    }

    [Fact]
    public void Snapshot_ContainsCurrentMappings()
    {
        var cache = new SniffedDnsCache();
        cache.OnMessage(Response("example.com", 1, 2, 3, 4));
        cache.Import(new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("5.6.7.8")] = "example.org"
        });

        var snapshot = cache.Snapshot();

        Assert.Equal(2, snapshot.Count);
        Assert.Equal("example.com", snapshot[IPAddress.Parse("1.2.3.4")]);
        Assert.Equal("example.org", snapshot[IPAddress.Parse("5.6.7.8")]);
    }

    [Fact]
    public void Snapshot_ReflectsLastWinsOverImported()
    {
        var cache = new SniffedDnsCache();
        cache.Import(new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("1.2.3.4")] = "old.example.com"
        });

        cache.OnMessage(Response("new.example.com", 1, 2, 3, 4));

        Assert.Equal("new.example.com", cache.Snapshot()[IPAddress.Parse("1.2.3.4")]);
    }
}
