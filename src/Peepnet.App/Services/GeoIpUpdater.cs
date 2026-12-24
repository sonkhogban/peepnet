using System.IO.Compression;
using System.Net;
using Peepnet.Core;

namespace Peepnet.App;

public sealed record GeoIpUpdateResult(bool Success, DateTime? BuiltAtUtc, string? Error);

public sealed class GeoIpUpdater
{
    private const int MaxAttempts = 3;

    private readonly HttpClient _http;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolver;

    internal TimeSpan RetryPause { get; set; } = TimeSpan.FromSeconds(2);

    public GeoIpUpdater(HttpClient? http = null, Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        _resolver = resolver ?? ResolveAsync;
    }

    private static async Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellation)
    {
        return await Dns.GetHostAddressesAsync(host, cancellation).ConfigureAwait(false);
    }

    public async Task<GeoIpUpdateResult> UpdateAsync(string targetDirectory, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(targetDirectory);
        Exception? failure = null;
        foreach (var candidate in CandidateMonths())
        {
            try
            {
                return await UpdateMonthAsync(targetDirectory, candidate.CountryUrl, candidate.AsnUrl, cancellation)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or TaskCanceledException)
            {
                failure = ex;
                if (!IsNotFound(ex))
                {
                    break;
                }
            }
        }
        var message = failure switch
        {
            null => "неизвестная ошибка",
            TaskCanceledException => "время ожидания истекло",
            _ => DebugLog.Describe(failure)
        };
        DebugLog.Info("geoip: обновление не удалось: " + message);
        return new GeoIpUpdateResult(false, null, message);
    }

    private async Task<GeoIpUpdateResult> UpdateMonthAsync(
        string targetDirectory,
        string countryUrl,
        string asnUrl,
        CancellationToken cancellation)
    {
        var countryArchive = await DownloadAsync(countryUrl, cancellation).ConfigureAwait(false);
        var asnArchive = await DownloadAsync(asnUrl, cancellation).ConfigureAwait(false);
        var countryPath = Path.Combine(targetDirectory, "country.mmdb");
        var asnPath = Path.Combine(targetDirectory, "asn.mmdb");
        var countryTemporary = countryPath + ".tmp";
        var asnTemporary = asnPath + ".tmp";
        try
        {
            await DecompressAsync(countryArchive, countryTemporary, cancellation).ConfigureAwait(false);
            await DecompressAsync(asnArchive, asnTemporary, cancellation).ConfigureAwait(false);
            var builtAt = GeoIpDatabase.ValidateCountryFile(countryTemporary);
            GeoIpDatabase.ValidateAsnFile(asnTemporary);
            File.Move(countryTemporary, countryPath, true);
            File.Move(asnTemporary, asnPath, true);
            DebugLog.Info($"geoip: база обновлена, сборка: {builtAt:yyyy-MM-dd}");
            return new GeoIpUpdateResult(true, builtAt, null);
        }
        finally
        {
            TryDelete(countryTemporary);
            TryDelete(asnTemporary);
        }
    }

    private async Task<byte[]> DownloadAsync(string url, CancellationToken cancellation)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await DownloadOnceAsync(url, cancellation).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException && !IsNotFound(ex))
            {
                if (attempt >= MaxAttempts)
                {
                    throw;
                }
                DebugLog.Info($"geoip: загрузка не удалась (попытка {attempt}): {DebugLog.Describe(ex)}");
                await DiagnoseNameAsync(url, cancellation).ConfigureAwait(false);
                await Task.Delay(RetryPause, cancellation).ConfigureAwait(false);
            }
        }
    }

    private async Task<byte[]> DownloadOnceAsync(string url, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await _http.SendAsync(request, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellation).ConfigureAwait(false);
    }

    private async Task DiagnoseNameAsync(string url, CancellationToken cancellation)
    {
        var host = new Uri(url).Host;
        try
        {
            var addresses = await _resolver(host, cancellation).ConfigureAwait(false);
            DebugLog.Info($"geoip: имя {host} разрешается в: "
                + string.Join(", ", addresses.Select(address => address.ToString())));
        }
        catch (Exception ex)
        {
            DebugLog.Info("geoip: имя " + host + " не разрешается: " + DebugLog.Describe(ex));
        }
    }

    private static async Task DecompressAsync(byte[] archive, string targetPath, CancellationToken cancellation)
    {
        await using var input = new MemoryStream(archive);
        await using var gzip = new GZipStream(input, CompressionMode.Decompress);
        await using var output = File.Create(targetPath);
        await gzip.CopyToAsync(output, cancellation).ConfigureAwait(false);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static bool IsNotFound(Exception exception)
    {
        return exception is HttpRequestException { StatusCode: HttpStatusCode.NotFound };
    }

    private static IEnumerable<(DateTime Month, string CountryUrl, string AsnUrl)> CandidateMonths()
    {
        var now = DateTime.UtcNow;
        var current = new DateTime(now.Year, now.Month, 1);
        var months = new[] { current, current.AddMonths(-1) };
        foreach (var month in months)
        {
            yield return (month, CountryUrl(month), AsnUrl(month));
        }
    }

    private static string CountryUrl(DateTime month)
    {
        return $"https://download.db-ip.com/free/dbip-country-lite-{month:yyyy-MM}.mmdb.gz";
    }

    private static string AsnUrl(DateTime month)
    {
        return $"https://download.db-ip.com/free/dbip-asn-lite-{month:yyyy-MM}.mmdb.gz";
    }
}
