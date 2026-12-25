using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class DnsCacheFileTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "peepnet-test-" + Guid.NewGuid().ToString("N") + ".csv");

    private static List<(IPAddress Address, string Domain, bool FromSni)> Entries(params (string Address, string Domain, bool FromSni)[] items)
    {
        return items.Select(item => (IPAddress.Parse(item.Address), item.Domain, item.FromSni)).ToList();
    }

    [Fact]
    public void SaveThenLoad_ReturnsSameEntries()
    {
        var names = Entries(
            ("1.2.3.4", "example.com", false),
            ("2606:2800:220:1:248:1893:25c8:1946", "example.org", false));

        Assert.True(DnsCacheFile.Save(_path, names, DateTime.Now));
        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Equal(2, loaded.Count);
        Assert.Equal("example.com", loaded[IPAddress.Parse("1.2.3.4")].Domain);
        Assert.False(loaded[IPAddress.Parse("1.2.3.4")].FromSni);
        Assert.Equal("example.org", loaded[IPAddress.Parse("2606:2800:220:1:248:1893:25c8:1946")].Domain);
    }

    [Fact]
    public void SaveThenLoad_SniEntry_KeepsMarker()
    {
        var names = Entries(
            ("1.2.3.4", "download.db-ip.com", true),
            ("5.6.7.8", "example.com", false));

        Assert.True(DnsCacheFile.Save(_path, names, DateTime.Now));
        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.True(loaded[IPAddress.Parse("1.2.3.4")].FromSni);
        Assert.Equal("download.db-ip.com", loaded[IPAddress.Parse("1.2.3.4")].Domain);
        Assert.False(loaded[IPAddress.Parse("5.6.7.8")].FromSni);
    }

    [Fact]
    public void Load_OldThreeFieldFormat_ReadsAsDnsName()
    {
        var unix = new DateTimeOffset(DateTime.Now).ToUnixTimeSeconds();
        File.WriteAllLines(_path, new[] { "1.2.3.4,example.com," + unix });

        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        var cached = Assert.Single(loaded.Values);
        Assert.Equal("example.com", cached.Domain);
        Assert.False(cached.FromSni);
    }

    [Fact]
    public void Load_UnknownFourthField_LineSkipped()
    {
        var unix = new DateTimeOffset(DateTime.Now).ToUnixTimeSeconds();
        File.WriteAllLines(_path, new[] { "1.2.3.4,example.com," + unix + ",мусор" });

        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Empty(loaded);
    }

    [Fact]
    public void Load_MissingFile_ReturnsEmpty()
    {
        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Empty(loaded);
    }

    [Fact]
    public void Load_ExpiredEntry_Skipped()
    {
        var names = Entries(("1.2.3.4", "example.com", false));
        var writtenAt = DateTime.Now.AddDays(-30);
        Assert.True(DnsCacheFile.Save(_path, names, writtenAt));

        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Empty(loaded);
    }

    [Fact]
    public void Load_FreshEnoughEntry_Kept()
    {
        var names = Entries(("1.2.3.4", "example.com", false));
        var writtenAt = DateTime.Now.AddDays(-10);
        Assert.True(DnsCacheFile.Save(_path, names, writtenAt));

        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Single(loaded);
    }

    [Fact]
    public void Load_MalformedLines_Skipped()
    {
        File.WriteAllLines(_path, new[]
        {
            "not-an-ip,example.com," + new DateTimeOffset(DateTime.Now).ToUnixTimeSeconds(),
            "1.2.3.4",
            "5.6.7.8,example.org,not-a-number",
            "5.6.7.8,," + new DateTimeOffset(DateTime.Now).ToUnixTimeSeconds(),
            "9.9.9.9,example.net," + new DateTimeOffset(DateTime.Now).ToUnixTimeSeconds()
        });

        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Single(loaded);
        Assert.Equal("example.net", loaded[IPAddress.Parse("9.9.9.9")].Domain);
    }

    [Fact]
    public void Save_OverwritesPreviousContent()
    {
        Assert.True(DnsCacheFile.Save(_path, Entries(("1.2.3.4", "old.example.com", false)), DateTime.Now));
        Assert.True(DnsCacheFile.Save(_path, Entries(("5.6.7.8", "new.example.com", false)), DateTime.Now));

        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Single(loaded);
        Assert.Equal("new.example.com", loaded[IPAddress.Parse("5.6.7.8")].Domain);
    }

    public void Dispose()
    {
        try
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }
        }
        catch (IOException)
        {
        }
    }
}
