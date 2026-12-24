using System.Net;

namespace Peepnet.Core;

/// <summary>
/// Один поток из учётной таблицы ядра conntrack: прямое и обратное
/// направления с адресами и портами, состояние TCP.
/// </summary>
public sealed record ConntrackFlow(
    ConnectionType Type,
    IPAddress OrigSource,
    int OrigSourcePort,
    IPAddress OrigDestination,
    int OrigDestinationPort,
    IPAddress ReplySource,
    int ReplySourcePort,
    IPAddress ReplyDestination,
    int ReplyDestinationPort,
    TcpState? State);
