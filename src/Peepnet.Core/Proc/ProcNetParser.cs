using System.Globalization;
using System.Net;

namespace Peepnet.Core;

internal sealed record SocketEntry(
    ConnectionType Type,
    IPAddress LocalAddress,
    int LocalPort,
    IPAddress RemoteAddress,
    int RemotePort,
    int State,
    long Inode);

internal static class ProcNetParser
{
    public static SocketEntry? ParseLine(string line, ConnectionType type)
    {
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 10)
        {
            return null;
        }
        if (!TryParseEndpoint(parts[1], out var localAddress, out var localPort))
        {
            return null;
        }
        if (!TryParseEndpoint(parts[2], out var remoteAddress, out var remotePort))
        {
            return null;
        }
        if (!int.TryParse(parts[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var state))
        {
            return null;
        }
        if (!long.TryParse(parts[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out var inode))
        {
            return null;
        }
        return new SocketEntry(type, localAddress, localPort, remoteAddress, remotePort, state, inode);
    }

    public static TcpState? ParseTcpState(int code)
    {
        return code switch
        {
            0x01 => TcpState.Established,
            0x02 => TcpState.SynSent,
            0x03 => TcpState.SynRecv,
            0x04 => TcpState.FinWait1,
            0x05 => TcpState.FinWait2,
            0x06 => TcpState.TimeWait,
            0x07 => TcpState.Close,
            0x08 => TcpState.CloseWait,
            0x09 => TcpState.LastAck,
            0x0A => TcpState.Listen,
            0x0B => TcpState.Closing,
            _ => null
        };
    }

    private static bool TryParseEndpoint(string field, out IPAddress address, out int port)
    {
        address = IPAddress.None;
        port = 0;
        var separator = field.IndexOf(':');
        if (separator <= 0 || field.Length - separator < 2)
        {
            return false;
        }
        var addressHex = field[..separator];
        var portHex = field[(separator + 1)..];
        var bytes = ParseAddressBytes(addressHex);
        if (bytes is null)
        {
            return false;
        }
        if (!int.TryParse(portHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out port))
        {
            return false;
        }
        address = new IPAddress(bytes);
        if (IsIpv4Mapped(address))
        {
            address = address.MapToIPv4();
        }
        return true;
    }

    private static bool IsIpv4Mapped(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (bytes.Length != 16)
        {
            return false;
        }
        for (var i = 0; i < 10; i++)
        {
            if (bytes[i] != 0)
            {
                return false;
            }
        }
        return bytes[10] == 0xFF && bytes[11] == 0xFF;
    }

    private static byte[]? ParseAddressBytes(string hex)
    {
        return hex.Length switch
        {
            8 => ParseIpv4Bytes(hex),
            32 => ParseIpv6Bytes(hex),
            _ => null,
        };
    }

    private static byte[]? ParseIpv4Bytes(string hex)
    {
        var bytes = new byte[4];
        for (var i = 0; i < 4; i++)
        {
            if (!byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
            {
                return null;
            }
            bytes[3 - i] = value;
        }
        return bytes;
    }

    private static byte[]? ParseIpv6Bytes(string hex)
    {
        var bytes = new byte[16];
        for (var group = 0; group < 4; group++)
        {
            for (var position = 0; position < 4; position++)
            {
                if (!byte.TryParse(hex.Substring((group * 4 + position) * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
                {
                    return null;
                }
                bytes[group * 4 + (3 - position)] = value;
            }
        }
        return bytes;
    }
}
