using System.IO.Compression;
using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class GeoIpDatabaseTests
{
    private static readonly Lazy<(string Country, string Asn)> Databases = new(Prepare);

    private static (string Country, string Asn) Prepare()
    {
        var root = FindSolutionRoot();
        var target = Path.Combine(Path.GetTempPath(), "peepnet-geoip-tests");
        Directory.CreateDirectory(target);
        var country = Path.Combine(target, "country.mmdb");
        var asn = Path.Combine(target, "asn.mmdb");
        DecompressIfNeeded(Path.Combine(root, "tools", "geoip", "dbip-country-lite.mmdb.gz"), country);
        DecompressIfNeeded(Path.Combine(root, "tools", "geoip", "dbip-asn-lite.mmdb.gz"), asn);
        return (country, asn);
    }

    private static string FindSolutionRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Peepnet.sln")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        return directory.FullName;
    }

    private static void DecompressIfNeeded(string source, string target)
    {
        if (File.Exists(target) && new FileInfo(target).Length > 0)
        {
            return;
        }
        var temporary = target + ".tmp";
        using (var input = File.OpenRead(source))
        using (var gzip = new GZipStream(input, CompressionMode.Decompress))
        using (var output = File.Create(temporary))
        {
            gzip.CopyTo(output);
        }
        File.Move(temporary, target, true);
    }

    private static GeoIpDatabase Open()
    {
        return new GeoIpDatabase(Databases.Value.Country, Databases.Value.Asn);
    }

    [Fact]
    public void Find_GoogleDns_ReturnsCountryWithNamesAndOrganization()
    {
        using var database = Open();

        var info = database.Find(IPAddress.Parse("8.8.8.8"));

        Assert.NotNull(info);
        Assert.Equal("US", info.CountryIsoCode);
        Assert.Equal("United States", info.CountryNameEn);
        Assert.False(string.IsNullOrWhiteSpace(info.CountryNameRu));
        Assert.Contains("Google", info.Organization, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Find_RussianAddress_ReturnsCountryNamesAndYandex()
    {
        using var database = Open();

        var info = database.Find(IPAddress.Parse("77.88.55.77"));

        Assert.NotNull(info);
        Assert.Equal("RU", info.CountryIsoCode);
        Assert.Equal("Russia", info.CountryNameEn);
        Assert.False(string.IsNullOrWhiteSpace(info.CountryNameRu));
        Assert.Contains("YANDEX", info.Organization, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Find_Ipv6Address_ReturnsCountryAndOrganization()
    {
        using var database = Open();

        var info = database.Find(IPAddress.Parse("2606:4700::1111"));

        Assert.NotNull(info);
        Assert.False(string.IsNullOrEmpty(info.CountryIsoCode));
        Assert.Contains("Cloudflare", info.Organization, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Find_PrivateAddress_ReturnsNullOrCountry()
    {
        using var database = Open();

        var info = database.Find(IPAddress.Parse("10.1.2.3"));

        if (info is not null)
        {
            Assert.False(string.IsNullOrEmpty(info.CountryIsoCode));
        }
    }

    [Fact]
    public void CountryName_FollowsLanguageChoice()
    {
        using var database = Open();

        var info = database.Find(IPAddress.Parse("77.88.55.77"));

        Assert.NotNull(info);
        Assert.Equal(info.CountryNameRu, info!.CountryName(true));
        Assert.Equal(info.CountryNameEn, info.CountryName(false));
    }

    [Fact]
    public void Constructor_WithoutAsnFile_StillFindsCountries()
    {
        using var database = new GeoIpDatabase(Databases.Value.Country, null);

        var info = database.Find(IPAddress.Parse("8.8.8.8"));

        Assert.NotNull(info);
        Assert.Null(info!.Organization);
        Assert.Equal("US", info.CountryIsoCode);
    }

    [Fact]
    public void BuiltAtUtc_IsWithinLastYear()
    {
        using var database = Open();

        var age = DateTime.UtcNow - database.BuiltAtUtc;

        Assert.True(age >= TimeSpan.Zero);
        Assert.True(age < TimeSpan.FromDays(400));
    }
}
