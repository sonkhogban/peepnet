using System.Net;

namespace Peepnet.Core;

public enum ConnectionType
{
    Tcp,
    Udp,
    Icmp,

    /// <summary>Тип не удалось определить: процесс умер раньше чтения сокета.</summary>
    Unknown
}

public enum TcpState
{
    Established,
    SynSent,
    SynRecv,
    FinWait1,
    FinWait2,
    TimeWait,
    Close,
    CloseWait,
    LastAck,
    Listen,
    Closing
}

public sealed record ProcessInfo(int Pid, string Name, string Path);

/// <summary>Домен соединения и его источник: DNS, PTR или SNI.</summary>
public sealed record DomainInfo(string Domain, string Source);

public sealed record ConnectionRecord(
    int Pid,
    string ProcessName,
    string ProcessPath,
    ConnectionType Type,
    IPAddress LocalAddress,
    int LocalPort,
    IPAddress RemoteAddress,
    int RemotePort,
    TcpState? State,
    long Inode,
    string? FlowKey = null,
    string? InnerProcess = null)
{
    public bool HasRemote =>
        !RemoteAddress.Equals(IPAddress.Any)
        && !RemoteAddress.Equals(IPAddress.IPv6Any)
        && (Type == ConnectionType.Icmp || RemotePort != 0);

    /// <summary>Ключ повторов: «PID:адрес:порт», адрес без IPv4-маппинга.</summary>
    public string RemoteKey()
    {
        return Pid + ":" + AddressNormalize.WithoutMapping(RemoteAddress) + ":" + RemotePort;
    }
}

public static class AddressNormalize
{
    /// <summary>Адрес без IPv4-маппинга: «::ffff:8.6.112.5» → «8.6.112.5».</summary>
    public static IPAddress WithoutMapping(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (bytes.Length == 16
            && bytes[10] == 0xFF
            && bytes[11] == 0xFF
            && bytes.Take(10).All(b => b == 0))
        {
            return new IPAddress(bytes.Skip(12).ToArray());
        }
        return address;
    }
}
