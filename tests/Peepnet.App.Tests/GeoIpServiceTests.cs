using System.Net;
using Peepnet.App;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class GeoIpServiceTests : IDisposable
{
    private readonly string _targetDirectory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _configDirectory;

    public GeoIpServiceTests()
    {
        _configDirectory = Path.Combine(_targetDirectory, "config");
        AppPaths.ConfigDirectoryOverride = _configDirectory;
        Directory.CreateDirectory(Path.Combine(_configDirectory, "geoip"));
    }

    public void Dispose()
    {
        AppPaths.ConfigDirectoryOverride = null;
        try
        {
            Directory.Delete(_targetDirectory, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void LoadFromDefaultLocations_DamagedDatabase_DoesNotThrow()
    {
        File.WriteAllText(Path.Combine(_configDirectory, "geoip", "country.mmdb"), "не база");

        using var service = GeoIpService.LoadFromDefaultLocations();

        Assert.Null(service.BuiltAtUtc);
        Assert.Null(service.Find(IPAddress.Parse("8.8.8.8")));
    }

    [Fact]
    public void LoadFromDefaultLocations_MissingDatabase_DoesNotThrow()
    {
        using var service = GeoIpService.LoadFromDefaultLocations();

        Assert.Null(service.BuiltAtUtc);
        Assert.Null(service.Find(IPAddress.Parse("8.8.8.8")));
    }
}
