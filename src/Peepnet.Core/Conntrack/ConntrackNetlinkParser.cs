using System.Buffers.Binary;
using System.Net;

namespace Peepnet.Core;

public enum NetlinkDatagramResult
{
    Continue,
    Done,
    Error
}

/// <summary>
/// Разбор сообщений netlink подсистемы ctnetlink (NETLINK_NETFILTER).
/// Значения констант — из заголовков ядра Linux:
/// include/uapi/linux/netfilter/nfnetlink.h и nfnetlink_conntrack.h.
/// Названия атрибутов CTA_* соответствуют enum ctattr_type.
/// </summary>
public static class ConntrackNetlinkParser
{
    private const ushort NlmsgError = 2;
    private const ushort NlmsgDone = 3;
    private const ushort NlmsgHeaderSize = 16;
    private const ushort NfgenmsgSize = 4;
    private const ushort NlmRequest = 0x001;
    private const ushort NlmDump = 0x300;

    private const ushort NfnlSubsysConntrack = 1;
    private const ushort IpctnlMsgCtGet = 1;
    private const ushort IpctnlMsgCtNew = 0;

    private const ushort CtaTupleOrig = 1;
    private const ushort CtaTupleReply = 2;
    private const ushort CtaProtoinfo = 4;

    private const ushort CtaTupleIp = 1;
    private const ushort CtaTupleProto = 2;
    private const ushort CtaIpV4Src = 1;
    private const ushort CtaIpV4Dst = 2;
    private const ushort CtaIpV6Src = 3;
    private const ushort CtaIpV6Dst = 4;
    private const ushort CtaProtoNum = 1;
    private const ushort CtaProtoSrcPort = 2;
    private const ushort CtaProtoDstPort = 3;

    private const ushort CtaProtoinfoTcp = 1;
    private const ushort CtaProtoinfoTcpState = 1;

    private const ushort NlaHeaderSize = 4;
    private const ushort NlaTypeMask = 0x3FFF;

    /// <summary>
    /// Запрос дампа всей таблицы conntrack:
    /// nlmsghdr (16 байт) + nfgenmsg (4 байта).
    /// </summary>
    public static byte[] BuildDumpRequest(uint sequence)
    {
        var message = new byte[NlmsgHeaderSize + NfgenmsgSize];
        BinaryPrimitives.WriteUInt32LittleEndian(message, (uint)message.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(4), (ushort)(NfnlSubsysConntrack << 8 | IpctnlMsgCtGet));
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(6), NlmRequest | NlmDump);
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(8), sequence);
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(12), 0);
        // nfgenmsg: семейство AF_UNSPEC, версия NFNETLINK_V0, res_id 0.
        return message;
    }

    /// <summary>
    /// Разбирает датаграмму netlink: сообщение NLMSG_DONE завершает дамп,
    /// NLMSG_ERROR с кодом — прерывает, IPCTNL_MSG_CT_NEW даёт поток.
    /// Понятные потоки добавляются в список.
    /// </summary>
    public static NetlinkDatagramResult ParseDatagram(ReadOnlySpan<byte> datagram, List<ConntrackFlow> flows)
    {
        return ParseDatagram(datagram, flows, out _);
    }

    /// <summary>
    /// То же, но код NLMSG_ERROR (отрицательный errno ядра) возвращается
    /// наружу: ноль — ошибки ядра в датаграмме не было.
    /// </summary>
    public static NetlinkDatagramResult ParseDatagram(ReadOnlySpan<byte> datagram, List<ConntrackFlow> flows, out int kernelError)
    {
        kernelError = 0;
        var offset = 0;
        while (offset + NlmsgHeaderSize <= datagram.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(datagram.Slice(offset));
            if (length < NlmsgHeaderSize || offset + length > datagram.Length)
            {
                return NetlinkDatagramResult.Error;
            }
            var type = BinaryPrimitives.ReadUInt16LittleEndian(datagram.Slice(offset + 4));
            if (type == NlmsgDone)
            {
                return NetlinkDatagramResult.Done;
            }
            if (type == NlmsgError)
            {
                if (length < NlmsgHeaderSize + sizeof(int))
                {
                    return NetlinkDatagramResult.Error;
                }
                var code = BinaryPrimitives.ReadInt32LittleEndian(datagram.Slice(offset + NlmsgHeaderSize));
                if (code != 0)
                {
                    kernelError = code;
                    return NetlinkDatagramResult.Error;
                }
                return NetlinkDatagramResult.Continue;
            }
            if (IsConntrackMessage(type) && length >= NlmsgHeaderSize + NfgenmsgSize)
            {
                var attributes = datagram.Slice(
                    offset + NlmsgHeaderSize + NfgenmsgSize,
                    length - NlmsgHeaderSize - NfgenmsgSize);
                if (ParseFlow(attributes) is { } flow)
                {
                    flows.Add(flow);
                }
            }
            offset += Align(length);
        }
        return NetlinkDatagramResult.Continue;
    }

    private static bool IsConntrackMessage(ushort type)
    {
        return (type >> 8) == NfnlSubsysConntrack && (type & 0xFF) == IpctnlMsgCtNew;
    }

    private static ConntrackFlow? ParseFlow(ReadOnlySpan<byte> attributes)
    {
        FlowTuple? orig = null;
        FlowTuple? reply = null;
        TcpState? state = null;
        var cursor = new AttributeCursor(attributes);
        while (cursor.Next(out var type, out var value))
        {
            switch (type)
            {
                case CtaTupleOrig:
                    orig ??= ParseTuple(value);
                    break;
                case CtaTupleReply:
                    reply ??= ParseTuple(value);
                    break;
                case CtaProtoinfo:
                    state ??= ParseTcpState(value);
                    break;
            }
        }
        if (orig is null || reply is null)
        {
            return null;
        }
        if (ToConnectionType(orig.Value.Protocol) is not { } connectionType)
        {
            return null;
        }
        return new ConntrackFlow(
            connectionType,
            orig.Value.Source, orig.Value.SourcePort, orig.Value.Destination, orig.Value.DestinationPort,
            reply.Value.Source, reply.Value.SourcePort, reply.Value.Destination, reply.Value.DestinationPort,
            state);
    }

    private static ConnectionType? ToConnectionType(byte protocol)
    {
        return protocol switch
        {
            6 => ConnectionType.Tcp,
            17 => ConnectionType.Udp,
            1 => ConnectionType.Icmp,
            _ => null
        };
    }

    private static FlowTuple? ParseTuple(ReadOnlySpan<byte> attributes)
    {
        IPAddress? source = null;
        IPAddress? destination = null;
        var sourcePort = 0;
        var destinationPort = 0;
        byte protocol = 0;
        var cursor = new AttributeCursor(attributes);
        while (cursor.Next(out var type, out var value))
        {
            switch (type)
            {
                case CtaTupleIp:
                    if (ParseAddresses(value) is { } parsed)
                    {
                        source = parsed.Source;
                        destination = parsed.Destination;
                    }
                    break;
                case CtaTupleProto:
                    if (ParseProtocol(value) is { } parsedProtocol)
                    {
                        protocol = parsedProtocol.Protocol;
                        sourcePort = parsedProtocol.SourcePort;
                        destinationPort = parsedProtocol.DestinationPort;
                    }
                    break;
            }
        }
        if (source is null || destination is null)
        {
            return null;
        }
        return new FlowTuple(source, sourcePort, destination, destinationPort, protocol);
    }

    private static (IPAddress Source, IPAddress Destination)? ParseAddresses(ReadOnlySpan<byte> attributes)
    {
        IPAddress? source = null;
        IPAddress? destination = null;
        var cursor = new AttributeCursor(attributes);
        while (cursor.Next(out var type, out var value))
        {
            switch (type)
            {
                case CtaIpV4Src when value.Length == 4:
                    source = new IPAddress(value);
                    break;
                case CtaIpV4Dst when value.Length == 4:
                    destination = new IPAddress(value);
                    break;
                case CtaIpV6Src when value.Length == 16:
                    source = new IPAddress(value);
                    break;
                case CtaIpV6Dst when value.Length == 16:
                    destination = new IPAddress(value);
                    break;
            }
        }
        return source is null || destination is null ? null : (source, destination);
    }

    private static (byte Protocol, int SourcePort, int DestinationPort)? ParseProtocol(ReadOnlySpan<byte> attributes)
    {
        byte protocol = 0;
        var sourcePort = 0;
        var destinationPort = 0;
        var cursor = new AttributeCursor(attributes);
        while (cursor.Next(out var type, out var value))
        {
            switch (type)
            {
                case CtaProtoNum when value.Length == 1:
                    protocol = value[0];
                    break;
                case CtaProtoSrcPort when value.Length == 2:
                    sourcePort = BinaryPrimitives.ReadUInt16BigEndian(value);
                    break;
                case CtaProtoDstPort when value.Length == 2:
                    destinationPort = BinaryPrimitives.ReadUInt16BigEndian(value);
                    break;
            }
        }
        return protocol == 0 ? null : (protocol, sourcePort, destinationPort);
    }

    private static TcpState? ParseTcpState(ReadOnlySpan<byte> attributes)
    {
        var cursor = new AttributeCursor(attributes);
        while (cursor.Next(out var type, out var value))
        {
            if (type != CtaProtoinfoTcp)
            {
                continue;
            }
            var tcp = new AttributeCursor(value);
            while (tcp.Next(out var tcpType, out var tcpValue))
            {
                if (tcpType == CtaProtoinfoTcpState && tcpValue.Length == 1)
                {
                    return MapTcpState(tcpValue[0]);
                }
            }
        }
        return null;
    }

    /// <summary>Значения enum tcp_conntrack из include/uapi/linux/netfilter/nf_conntrack_tcp.h.</summary>
    private static TcpState? MapTcpState(byte state)
    {
        return state switch
        {
            1 => TcpState.SynSent,
            2 => TcpState.SynRecv,
            3 => TcpState.Established,
            4 => TcpState.FinWait1,
            5 => TcpState.CloseWait,
            6 => TcpState.LastAck,
            7 => TcpState.TimeWait,
            8 => TcpState.Close,
            9 => TcpState.Listen,
            _ => null
        };
    }

    private static int Align(int length) => (length + 3) & ~3;

    private readonly record struct FlowTuple(
        IPAddress Source,
        int SourcePort,
        IPAddress Destination,
        int DestinationPort,
        byte Protocol);

    /// <summary>Последовательный обход атрибутов NLA внутри сообщения.</summary>
    private ref struct AttributeCursor
    {
        private readonly ReadOnlySpan<byte> _span;
        private int _offset;

        public AttributeCursor(ReadOnlySpan<byte> span)
        {
            _span = span;
            _offset = 0;
        }

        public bool Next(out ushort type, out ReadOnlySpan<byte> value)
        {
            type = 0;
            value = ReadOnlySpan<byte>.Empty;
            if (_offset + NlaHeaderSize > _span.Length)
            {
                return false;
            }
            var length = BinaryPrimitives.ReadUInt16LittleEndian(_span.Slice(_offset));
            type = (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(_span.Slice(_offset + 2)) & NlaTypeMask);
            if (length < NlaHeaderSize || _offset + length > _span.Length)
            {
                return false;
            }
            value = _span.Slice(_offset + NlaHeaderSize, length - NlaHeaderSize);
            _offset += Align(length);
            return true;
        }
    }
}
