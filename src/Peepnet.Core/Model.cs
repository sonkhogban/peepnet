using System.Net;

namespace Peepnet.Core;

public enum ConnectionType
{
    Tcp,
    Udp,
    Icmp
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
    string? FlowKey = null)
{
    public bool HasRemote =>
        !RemoteAddress.Equals(IPAddress.Any)
        && !RemoteAddress.Equals(IPAddress.IPv6Any)
        && (Type == ConnectionType.Icmp || RemotePort != 0);
}
