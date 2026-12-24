using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class DnsCacheFileTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "peepnet-test-" + Guid.NewGuid().ToString("N") + ".csv");

    [Fact]
    public void SaveThenLoad_ReturnsSameEntries()
    {
        var domains = new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("1.2.3.4")] = "example.com",
            [IPAddress.Parse("2606:2800:220:1:248:1893:25c8:1946")] = "example.org"
        };

        Assert.True(DnsCacheFile.Save(_path, domains, DateTime.Now));
        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Equal(2, loaded.Count);
        Assert.Equal("example.com", loaded[IPAddress.Parse("1.2.3.4")]);
        Assert.Equal("example.org", loaded[IPAddress.Parse("2606:2800:220:1:248:1893:25c8:1946")]);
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
        var domains = new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("1.2.3.4")] = "example.com"
        };
        var writtenAt = DateTime.Now.AddDays(-30);
        Assert.True(DnsCacheFile.Save(_path, domains, writtenAt));

        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Empty(loaded);
    }

    [Fact]
    public void Load_FreshEnoughEntry_Kept()
    {
        var domains = new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("1.2.3.4")] = "example.com"
        };
        var writtenAt = DateTime.Now.AddDays(-10);
        Assert.True(DnsCacheFile.Save(_path, domains, writtenAt));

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
        Assert.Equal("example.net", loaded[IPAddress.Parse("9.9.9.9")]);
    }

    [Fact]
    public void Save_OverwritesPreviousContent()
    {
        Assert.True(DnsCacheFile.Save(_path, new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("1.2.3.4")] = "old.example.com"
        }, DateTime.Now));
        Assert.True(DnsCacheFile.Save(_path, new Dictionary<IPAddress, string>
        {
            [IPAddress.Parse("5.6.7.8")] = "new.example.com"
        }, DateTime.Now));

        var loaded = DnsCacheFile.Load(_path, DateTime.Now, TimeSpan.FromDays(14));

        Assert.Single(loaded);
        Assert.Equal("new.example.com", loaded[IPAddress.Parse("5.6.7.8")]);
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
