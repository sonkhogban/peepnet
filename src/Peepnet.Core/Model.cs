using System.Net;

namespace Peepnet.Core;

public enum ConnectionType
{
    Tcp,
    Udp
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
        RemotePort != 0
        && !RemoteAddress.Equals(IPAddress.Any)
        && !RemoteAddress.Equals(IPAddress.IPv6Any);
}
