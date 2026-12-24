using System.Net;
using MaxMind.Db;
using Peepnet.Core;

namespace Peepnet.App;

public sealed class GeoIpService : IDisposable
{
    private readonly object _lock = new();
    private GeoIpDatabase? _database;

    public DateTime? BuiltAtUtc
    {
        get
        {
            lock (_lock)
            {
                return _database?.BuiltAtUtc;
            }
        }
    }

    public GeoIpInfo? Find(IPAddress address)
    {
        lock (_lock)
        {
            return _database?.Find(address);
        }
    }

    public void Replace(GeoIpDatabase database)
    {
        GeoIpDatabase? previous;
        lock (_lock)
        {
            previous = _database;
            _database = database;
        }
        previous?.Dispose();
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _database?.Dispose();
            _database = null;
        }
    }

    public static GeoIpService LoadFromDefaultLocations()
    {
        var service = new GeoIpService();
        if (!AppPaths.TryLocateGeoIp(out var countryPath, out var asnPath))
        {
            DebugLog.Info("geoip: база не найдена, страна и организация не показываются");
            return service;
        }
        try
        {
            service.Replace(new GeoIpDatabase(countryPath, asnPath));
            DebugLog.Info($"geoip: база загружена, сборка: {service.BuiltAtUtc:yyyy-MM-dd}, папка: {Path.GetDirectoryName(countryPath)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDatabaseException)
        {
            DebugLog.Info("geoip: база не открылась: " + DebugLog.Describe(ex));
        }
        return service;
    }
}
