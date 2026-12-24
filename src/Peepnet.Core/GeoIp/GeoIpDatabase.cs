using System.Collections.Concurrent;
using System.Net;
using MaxMind.Db;

namespace Peepnet.Core;

public sealed record GeoIpInfo(
    string CountryIsoCode,
    string? CountryNameRu,
    string? CountryNameEn,
    string? Organization)
{
    public string CountryName(bool russian)
    {
        return russian
            ? CountryNameRu ?? CountryNameEn ?? CountryIsoCode
            : CountryNameEn ?? CountryNameRu ?? CountryIsoCode;
    }
}

public sealed class GeoIpDatabase : IDisposable
{
    private readonly Reader _countryReader;
    private readonly Reader? _asnReader;
    private readonly ConcurrentDictionary<IPAddress, GeoIpInfo?> _cache = new();

    public GeoIpDatabase(string countryPath, string? asnPath)
    {
        _countryReader = new Reader(countryPath);
        if (asnPath is not null && File.Exists(asnPath))
        {
            _asnReader = new Reader(asnPath);
        }
    }

    public DateTime BuiltAtUtc =>
        DateTime.SpecifyKind(_countryReader.Metadata.BuildDate, DateTimeKind.Utc);

    public GeoIpInfo? Find(IPAddress address)
    {
        return _cache.GetOrAdd(address, Lookup);
    }

    private GeoIpInfo? Lookup(IPAddress address)
    {
        var country = _countryReader.Find<CountryResponse>(address)?.Country;
        var organization = _asnReader?.Find<AsnResponse>(address)?.Organization;
        if (country is null && organization is null)
        {
            return null;
        }
        string? nameRu = null;
        string? nameEn = null;
        if (country?.Names is { } names)
        {
            names.TryGetValue("ru", out nameRu);
            names.TryGetValue("en", out nameEn);
        }
        return new GeoIpInfo(
            country?.IsoCode ?? string.Empty,
            nameRu,
            nameEn,
            organization);
    }

    public void Dispose()
    {
        _asnReader?.Dispose();
        _countryReader.Dispose();
    }

    public static DateTime ValidateCountryFile(string path)
    {
        using var reader = new Reader(path);
        var response = reader.Find<CountryResponse>(IPAddress.Parse("8.8.8.8"));
        if (response?.Country is null)
        {
            throw new InvalidDataException("файл базы стран не содержит записи для контрольного адреса");
        }
        return DateTime.SpecifyKind(reader.Metadata.BuildDate, DateTimeKind.Utc);
    }

    public static void ValidateAsnFile(string path)
    {
        using var reader = new Reader(path);
        var response = reader.Find<AsnResponse>(IPAddress.Parse("8.8.8.8"));
        if (response?.Organization is null)
        {
            throw new InvalidDataException("файл базы организаций не содержит записи для контрольного адреса");
        }
    }
}

public sealed class CountryResponse
{
    [MapKey("country")]
    public CountryRecord? Country { get; init; }
}

public sealed class CountryRecord
{
    [MapKey("iso_code")]
    public string? IsoCode { get; init; }

    [MapKey("names")]
    public IReadOnlyDictionary<string, string>? Names { get; init; }
}

public sealed class AsnResponse
{
    [MapKey("autonomous_system_organization")]
    public string? Organization { get; init; }
}
