namespace Peepnet.Core;

public enum ConntrackTransport
{
    None,
    ProcFile,
    Netlink
}

/// <summary>
/// Таблица conntrack одним источником: netlink — основной путь,
/// файл /proc/net/nf_conntrack — запасной для старых ядер.
/// </summary>
public sealed class ConntrackTable
{
    private readonly ConntrackNetlinkReader? _netlink;
    private readonly ConntrackReader _procFile;

    public ConntrackTable(IProcFileSystem fileSystem, string procRoot = "/proc", ConntrackNetlinkReader? netlink = null)
    {
        _netlink = netlink;
        _procFile = new ConntrackReader(fileSystem, procRoot);
    }

    public bool IsAvailable => Transport != ConntrackTransport.None;

    public ConntrackTransport Transport =>
        _netlink?.IsAvailable == true ? ConntrackTransport.Netlink
        : _procFile.IsAvailable ? ConntrackTransport.ProcFile
        : ConntrackTransport.None;

    /// <summary>Причина, по которой таблица недоступна. null — таблица доступна.</summary>
    public string? UnavailabilityReason
    {
        get
        {
            if (Transport != ConntrackTransport.None)
            {
                return null;
            }
            if (_netlink is null)
            {
                return "файл /proc/net/nf_conntrack отсутствует";
            }
            return _netlink.LastFailure ?? "причина неизвестна";
        }
    }

    public IReadOnlyList<ConntrackFlow> Read()
    {
        if (_netlink?.IsAvailable == true)
        {
            return _netlink.Read();
        }
        return _procFile.Read();
    }
}
