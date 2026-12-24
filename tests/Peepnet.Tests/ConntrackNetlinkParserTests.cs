using System.Buffers.Binary;
using System.Net;
using Peepnet.Core;
using Xunit;

namespace Peepnet.Tests;

public sealed class ConntrackNetlinkParserTests
{
    // Типы сообщений: (NFNL_SUBSYS_CTNETLINK << 8) | операция.
    private const ushort CtNew = 0x0100;
    private const ushort NlmsgError = 2;
    private const ushort NlmsgDone = 3;
    private const ushort NlmMulti = 0x002;

    private const ushort CtaTupleOrig = 1;
    private const ushort CtaTupleReply = 2;
    private const ushort CtaStatus = 3;
    private const ushort CtaProtoinfo = 4;
    private const ushort CtaTimeout = 7;
    private const ushort CtaMark = 8;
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

    [Fact]
    public void BuildDumpRequest_MatchesLayout()
    {
        var request = ConntrackNetlinkParser.BuildDumpRequest(7);

        Assert.Equal(20, request.Length);
        Assert.Equal(20u, BinaryPrimitives.ReadUInt32LittleEndian(request));
        Assert.Equal(0x0101, BinaryPrimitives.ReadUInt16LittleEndian(request.AsSpan(4)));
        Assert.Equal(0x0301, BinaryPrimitives.ReadUInt16LittleEndian(request.AsSpan(6)));
        Assert.Equal(7u, BinaryPrimitives.ReadUInt32LittleEndian(request.AsSpan(8)));
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(request.AsSpan(12)));
        Assert.Equal(0, request[16]);
        Assert.Equal(0, request[17]);
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(request.AsSpan(18)));
    }

    [Fact]
    public void ParseDatagram_CtNew_ReturnsFlow()
    {
        var flows = new List<ConntrackFlow>();

        var result = ConntrackNetlinkParser.ParseDatagram(
            Message(CtNew, NlmMulti, FlowBody("172.17.0.2", 45124, "140.82.121.4", 443, 6, tcpState: 3)),
            flows);

        Assert.Equal(NetlinkDatagramResult.Continue, result);
        var flow = Assert.Single(flows);
        Assert.Equal(ConnectionType.Tcp, flow.Type);
        Assert.Equal(IPAddress.Parse("172.17.0.2"), flow.OrigSource);
        Assert.Equal(45124, flow.OrigSourcePort);
        Assert.Equal(IPAddress.Parse("140.82.121.4"), flow.OrigDestination);
        Assert.Equal(443, flow.OrigDestinationPort);
        Assert.Equal(IPAddress.Parse("140.82.121.4"), flow.ReplySource);
        Assert.Equal(443, flow.ReplySourcePort);
        Assert.Equal(IPAddress.Parse("172.17.0.2"), flow.ReplyDestination);
        Assert.Equal(45124, flow.ReplyDestinationPort);
        Assert.Equal(TcpState.Established, flow.State);
    }

    [Fact]
    public void ParseDatagram_UdpFlow_HasNoState()
    {
        var flows = new List<ConntrackFlow>();

        var result = ConntrackNetlinkParser.ParseDatagram(
            Message(CtNew, NlmMulti, FlowBody("172.17.0.2", 53000, "8.8.8.8", 53, 17, tcpState: null)),
            flows);

        Assert.Equal(NetlinkDatagramResult.Continue, result);
        var flow = Assert.Single(flows);
        Assert.Equal(ConnectionType.Udp, flow.Type);
        Assert.Null(flow.State);
    }

    [Fact]
    public void ParseDatagram_Ipv6_AddressesParsed()
    {
        var flows = new List<ConntrackFlow>();
        var body = new List<byte>();
        body.AddRange(new byte[4]);
        body.AddRange(Attr(CtaTupleOrig, TupleBytes("2001:db8::1", 51000, "2001:db8::2", 443, 6, ipv6: true)));
        body.AddRange(Attr(CtaTupleReply, TupleBytes("2001:db8::2", 443, "2001:db8::1", 51000, 6, ipv6: true)));

        var result = ConntrackNetlinkParser.ParseDatagram(Message(CtNew, NlmMulti, body.ToArray()), flows);

        Assert.Equal(NetlinkDatagramResult.Continue, result);
        var flow = Assert.Single(flows);
        Assert.Equal(IPAddress.Parse("2001:db8::1"), flow.OrigSource);
        Assert.Equal(IPAddress.Parse("2001:db8::2"), flow.OrigDestination);
        Assert.Null(flow.State);
    }

    [Theory]
    [InlineData(1, TcpState.SynSent)]
    [InlineData(2, TcpState.SynRecv)]
    [InlineData(3, TcpState.Established)]
    [InlineData(5, TcpState.CloseWait)]
    [InlineData(7, TcpState.TimeWait)]
    [InlineData(8, TcpState.Close)]
    [InlineData(9, TcpState.Listen)]
    [InlineData(0, null)]
    [InlineData(99, null)]
    public void ParseDatagram_TcpStates_Mapped(byte state, TcpState? expected)
    {
        var flows = new List<ConntrackFlow>();

        ConntrackNetlinkParser.ParseDatagram(
            Message(CtNew, NlmMulti, FlowBody("10.0.0.1", 1111, "10.0.0.2", 2222, 6, tcpState: state)),
            flows);

        Assert.Equal(expected, Assert.Single(flows).State);
    }

    [Fact]
    public void ParseDatagram_UnknownAttributes_Ignored()
    {
        var flows = new List<ConntrackFlow>();
        var body = new List<byte>();
        body.AddRange(new byte[4]);
        body.AddRange(Attr(CtaStatus, UInt32(8)));
        body.AddRange(Attr(CtaTupleOrig, TupleBytes("172.17.0.2", 45124, "140.82.121.4", 443, 6)));
        body.AddRange(Attr(CtaTimeout, UInt32(90)));
        body.AddRange(Attr(CtaMark, UInt32(0)));
        body.AddRange(Attr(CtaTupleReply, TupleBytes("140.82.121.4", 443, "172.17.0.2", 45124, 6)));

        var result = ConntrackNetlinkParser.ParseDatagram(Message(CtNew, NlmMulti, body.ToArray()), flows);

        Assert.Equal(NetlinkDatagramResult.Continue, result);
        Assert.Single(flows);
    }

    [Fact]
    public void ParseDatagram_MissingReplyTuple_FlowSkipped()
    {
        var flows = new List<ConntrackFlow>();
        var body = new List<byte>();
        body.AddRange(new byte[4]);
        body.AddRange(Attr(CtaTupleOrig, TupleBytes("172.17.0.2", 45124, "140.82.121.4", 443, 6)));

        var result = ConntrackNetlinkParser.ParseDatagram(Message(CtNew, NlmMulti, body.ToArray()), flows);

        Assert.Equal(NetlinkDatagramResult.Continue, result);
        Assert.Empty(flows);
    }

    [Fact]
    public void ParseDatagram_UnknownProtocol_FlowSkipped()
    {
        var flows = new List<ConntrackFlow>();

        ConntrackNetlinkParser.ParseDatagram(
            Message(CtNew, NlmMulti, FlowBody("10.0.0.1", 1111, "10.0.0.2", 2222, 47, tcpState: null)),
            flows);

        Assert.Empty(flows);
    }

    [Fact]
    public void ParseDatagram_Done_EndsDump()
    {
        var flows = new List<ConntrackFlow>();

        var result = ConntrackNetlinkParser.ParseDatagram(Message(NlmsgDone, 0, Array.Empty<byte>()), flows);

        Assert.Equal(NetlinkDatagramResult.Done, result);
    }

    [Fact]
    public void ParseDatagram_Error_AbortsDump()
    {
        var flows = new List<ConntrackFlow>();
        var body = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(body, -1);

        var result = ConntrackNetlinkParser.ParseDatagram(Message(NlmsgError, 0, body), flows);

        Assert.Equal(NetlinkDatagramResult.Error, result);
    }

    [Fact]
    public void ParseDatagram_AckError_Continues()
    {
        var flows = new List<ConntrackFlow>();
        var body = new byte[4];

        var result = ConntrackNetlinkParser.ParseDatagram(Message(NlmsgError, 0, body), flows);

        Assert.Equal(NetlinkDatagramResult.Continue, result);
    }

    [Fact]
    public void ParseDatagram_KernelError_CodeReported()
    {
        var flows = new List<ConntrackFlow>();
        var body = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(body, -95);

        var result = ConntrackNetlinkParser.ParseDatagram(Message(NlmsgError, 0, body), flows, out var kernelError);

        Assert.Equal(NetlinkDatagramResult.Error, result);
        Assert.Equal(-95, kernelError);
    }

    [Fact]
    public void ParseDatagram_AckError_CodeZero()
    {
        var flows = new List<ConntrackFlow>();
        var body = new byte[4];

        var result = ConntrackNetlinkParser.ParseDatagram(Message(NlmsgError, 0, body), flows, out var kernelError);

        Assert.Equal(NetlinkDatagramResult.Continue, result);
        Assert.Equal(0, kernelError);
    }

    [Fact]
    public void ParseDatagram_TruncatedErrorBody_ErrorWithoutKernelCode()
    {
        var flows = new List<ConntrackFlow>();
        var datagram = Message(NlmsgError, 0, new byte[2]);

        var result = ConntrackNetlinkParser.ParseDatagram(datagram, flows, out var kernelError);

        Assert.Equal(NetlinkDatagramResult.Error, result);
        Assert.Equal(0, kernelError);
    }

    [Fact]
    public void ParseDatagram_MultipleMessages_AllFlowsCollected()
    {
        var flows = new List<ConntrackFlow>();
        var datagram = Message(CtNew, NlmMulti, FlowBody("10.0.0.1", 1111, "10.0.0.2", 2222, 6, tcpState: 3))
            .Concat(Message(CtNew, NlmMulti, FlowBody("10.0.0.3", 3333, "10.0.0.4", 4444, 17, tcpState: null)))
            .Concat(Message(NlmsgDone, 0, Array.Empty<byte>()))
            .ToArray();

        var result = ConntrackNetlinkParser.ParseDatagram(datagram, flows);

        Assert.Equal(NetlinkDatagramResult.Done, result);
        Assert.Equal(2, flows.Count);
    }

    [Fact]
    public void ParseDatagram_OtherSubsystem_Ignored()
    {
        var flows = new List<ConntrackFlow>();

        var result = ConntrackNetlinkParser.ParseDatagram(
            Message(0x0300, NlmMulti, FlowBody("10.0.0.1", 1111, "10.0.0.2", 2222, 6, tcpState: 3)),
            flows);

        Assert.Equal(NetlinkDatagramResult.Continue, result);
        Assert.Empty(flows);
    }

    [Fact]
    public void ParseDatagram_TruncatedMessageLength_Error()
    {
        var flows = new List<ConntrackFlow>();
        var datagram = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(datagram, 1000);

        var result = ConntrackNetlinkParser.ParseDatagram(datagram, flows);

        Assert.Equal(NetlinkDatagramResult.Error, result);
    }

    private static byte[] FlowBody(string source, int sourcePort, string destination, int destinationPort, byte protocol, byte? tcpState)
    {
        var reply = new List<byte>
        {
            0, 0, 0, 0
        };
        reply.AddRange(Attr(CtaTupleOrig, TupleBytes(source, sourcePort, destination, destinationPort, protocol)));
        reply.AddRange(Attr(CtaTupleReply, TupleBytes(destination, destinationPort, source, sourcePort, protocol)));
        if (tcpState is { } state)
        {
            reply.AddRange(Attr(CtaProtoinfo, Attr(CtaProtoinfoTcp, Attr(CtaProtoinfoTcpState, new[] { state }))));
        }
        return reply.ToArray();
    }

    private static byte[] TupleBytes(string source, int sourcePort, string destination, int destinationPort, byte protocol, bool ipv6 = false)
    {
        var body = new List<byte>();
        var addresses = new List<byte>();
        if (ipv6)
        {
            addresses.AddRange(Attr(CtaIpV6Src, IPAddress.Parse(source).GetAddressBytes()));
            addresses.AddRange(Attr(CtaIpV6Dst, IPAddress.Parse(destination).GetAddressBytes()));
        }
        else
        {
            addresses.AddRange(Attr(CtaIpV4Src, IPAddress.Parse(source).GetAddressBytes()));
            addresses.AddRange(Attr(CtaIpV4Dst, IPAddress.Parse(destination).GetAddressBytes()));
        }
        body.AddRange(Attr(CtaTupleIp, addresses.ToArray()));
        var protocolAttributes = new List<byte>();
        protocolAttributes.AddRange(Attr(CtaProtoNum, new[] { protocol }));
        protocolAttributes.AddRange(Attr(CtaProtoSrcPort, UInt16BE((ushort)sourcePort)));
        protocolAttributes.AddRange(Attr(CtaProtoDstPort, UInt16BE((ushort)destinationPort)));
        body.AddRange(Attr(CtaTupleProto, protocolAttributes.ToArray()));
        return body.ToArray();
    }

    /// <summary>nlmsghdr (16 байт) + тело сообщения (у потоков — с nfgenmsg).</summary>
    private static byte[] Message(ushort type, ushort flags, byte[] body)
    {
        var length = 16 + body.Length;
        var datagram = new byte[(length + 3) & ~3];
        BinaryPrimitives.WriteUInt32LittleEndian(datagram, (uint)length);
        BinaryPrimitives.WriteUInt16LittleEndian(datagram.AsSpan(4), type);
        BinaryPrimitives.WriteUInt16LittleEndian(datagram.AsSpan(6), flags);
        body.CopyTo(datagram, 16);
        return datagram;
    }

    /// <summary>Атрибут NLA с флагом NLA_F_NESTED и выравниванием до 4 байт,
    /// как сериализует ядро (nla_len — без паддинга, шаг — выровненный).</summary>
    private static byte[] Attr(ushort type, byte[] value)
    {
        var length = 4 + value.Length;
        var attribute = new byte[(length + 3) & ~3];
        BinaryPrimitives.WriteUInt16LittleEndian(attribute, (ushort)length);
        BinaryPrimitives.WriteUInt16LittleEndian(attribute.AsSpan(2), (ushort)(type | 0x8000));
        value.CopyTo(attribute, 4);
        return attribute;
    }

    private static byte[] UInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] UInt16BE(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        return bytes;
    }
}
