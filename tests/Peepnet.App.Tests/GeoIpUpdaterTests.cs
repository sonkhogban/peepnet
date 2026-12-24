using System.Net;
using Peepnet.App;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class GeoIpUpdaterTests : IDisposable
{
    private readonly string _targetDirectory = Path.Combine(Path.GetTempPath(), "peepnet-tests-" + Guid.NewGuid().ToString("N"));

    public GeoIpUpdaterTests()
    {
        AppPaths.ConfigDirectoryOverride = Path.Combine(_targetDirectory, "config");
        Directory.CreateDirectory(_targetDirectory);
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

    private static byte[] CountryArchive()
    {
        return File.ReadAllBytes(Path.Combine(FindSolutionRoot(), "tools", "geoip", "dbip-country-lite.mmdb.gz"));
    }

    private static byte[] AsnArchive()
    {
        return File.ReadAllBytes(Path.Combine(FindSolutionRoot(), "tools", "geoip", "dbip-asn-lite.mmdb.gz"));
    }

    private static HttpClient Http(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        return new HttpClient(new FakeHandler(respond));
    }

    private static HttpResponseMessage Ok(byte[] content)
    {
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
    }

    private static HttpResponseMessage NotFound()
    {
        return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new ByteArrayContent(Array.Empty<byte>()) };
    }

    [Fact]
    public async Task UpdateAsync_DownloadsValidatesAndInstalls()
    {
        using var client = Http(request => Ok(request.RequestUri!.AbsolutePath.Contains("country")
            ? CountryArchive()
            : AsnArchive()));
        var updater = new GeoIpUpdater(client);

        var result = await updater.UpdateAsync(_targetDirectory);

        Assert.True(result.Success);
        Assert.Null(result.Error);
        Assert.NotNull(result.BuiltAtUtc);
        var countryPath = Path.Combine(_targetDirectory, "country.mmdb");
        var asnPath = Path.Combine(_targetDirectory, "asn.mmdb");
        Assert.True(File.Exists(countryPath));
        Assert.True(File.Exists(asnPath));
        using (var database = new GeoIpDatabase(countryPath, asnPath))
        {
            var info = database.Find(System.Net.IPAddress.Parse("8.8.8.8"));
            Assert.NotNull(info);
            Assert.Equal("US", info!.CountryIsoCode);
        }
        Assert.Empty(Directory.GetFiles(_targetDirectory, "*.tmp"));
    }

    [Fact]
    public async Task UpdateAsync_CurrentMonthMissing_FallsBackToPreviousMonth()
    {
        var now = DateTime.UtcNow;
        var current = $"dbip-country-lite-{now:yyyy-MM}.mmdb.gz";
        using var client = Http(request => request.RequestUri!.AbsolutePath.EndsWith(current)
            ? NotFound()
            : Ok(request.RequestUri.AbsolutePath.Contains("country") ? CountryArchive() : AsnArchive()));
        var updater = new GeoIpUpdater(client);

        var result = await updater.UpdateAsync(_targetDirectory);

        Assert.True(result.Success);
        Assert.True(File.Exists(Path.Combine(_targetDirectory, "country.mmdb")));
        Assert.True(File.Exists(Path.Combine(_targetDirectory, "asn.mmdb")));
    }

    [Fact]
    public async Task UpdateAsync_AllMonthsMissing_ReturnsErrorAndInstallsNothing()
    {
        using var client = Http(_ => NotFound());
        var updater = new GeoIpUpdater(client);

        var result = await updater.UpdateAsync(_targetDirectory);

        Assert.False(result.Success);
        Assert.False(string.IsNullOrEmpty(result.Error));
        Assert.False(File.Exists(Path.Combine(_targetDirectory, "country.mmdb")));
        Assert.False(File.Exists(Path.Combine(_targetDirectory, "asn.mmdb")));
    }

    [Fact]
    public async Task UpdateAsync_DamagedArchive_ReturnsErrorAndInstallsNothing()
    {
        using var client = Http(request => Ok(request.RequestUri!.AbsolutePath.Contains("country")
            ? new byte[] { 1, 2, 3, 4 }
            : AsnArchive()));
        var updater = new GeoIpUpdater(client);

        var result = await updater.UpdateAsync(_targetDirectory);

        Assert.False(result.Success);
        Assert.False(string.IsNullOrEmpty(result.Error));
        Assert.False(File.Exists(Path.Combine(_targetDirectory, "country.mmdb")));
        Assert.False(File.Exists(Path.Combine(_targetDirectory, "asn.mmdb")));
        Assert.Empty(Directory.GetFiles(_targetDirectory, "*.tmp"));
    }

    [Fact]
    public async Task UpdateAsync_TransientFailure_RetriesAndSucceeds()
    {
        var failures = 0;
        using var client = Http(request =>
        {
            if (request.RequestUri!.AbsolutePath.Contains("country") && Interlocked.Increment(ref failures) <= 2)
            {
                throw new HttpRequestException("сетевой сбой");
            }
            return Ok(request.RequestUri.AbsolutePath.Contains("country") ? CountryArchive() : AsnArchive());
        });
        var updater = new GeoIpUpdater(
            client,
            resolver: static (_, _) => Task.FromResult(new[] { System.Net.IPAddress.Parse("1.2.3.4") }))
        {
            RetryPause = TimeSpan.Zero
        };

        var result = await updater.UpdateAsync(_targetDirectory);

        Assert.True(result.Success);
        Assert.True(File.Exists(Path.Combine(_targetDirectory, "country.mmdb")));
        Assert.Equal(3, failures);
    }

    [Fact]
    public async Task UpdateAsync_TransientFailurePersists_ReturnsError()
    {
        using var client = Http(_ => throw new HttpRequestException("сетевой сбой"));
        var updater = new GeoIpUpdater(client, resolver: static (_, _) => throw new HttpRequestException("имя не разрешается"))
        {
            RetryPause = TimeSpan.Zero
        };

        var result = await updater.UpdateAsync(_targetDirectory);

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Contains("сетевой сбой", result.Error);
        Assert.False(File.Exists(Path.Combine(_targetDirectory, "country.mmdb")));
    }

    [Fact]
    public async Task UpdateAsync_ServerNotResponding_TimeoutReturnsError()
    {
        using var client = Http(_ => throw new TaskCanceledException("превышено время ожидания"));
        var updater = new GeoIpUpdater(client);

        var result = await updater.UpdateAsync(_targetDirectory);

        Assert.False(result.Success);
        Assert.Equal("время ожидания истекло", result.Error);
        Assert.False(File.Exists(Path.Combine(_targetDirectory, "country.mmdb")));
        Assert.False(File.Exists(Path.Combine(_targetDirectory, "asn.mmdb")));
        Assert.Empty(Directory.GetFiles(_targetDirectory, "*.tmp"));
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        {
            _respond = respond;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            return Task.FromResult(_respond(request));
        }
    }
}
