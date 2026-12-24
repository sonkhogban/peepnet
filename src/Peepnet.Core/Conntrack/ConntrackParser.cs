using System.Net;

namespace Peepnet.Core;

/// <summary>
/// Разбор строки таблицы /proc/net/nf_conntrack. Формат строки:
/// ipv4 2 tcp 6 90 ESTABLISHED src=… dst=… sport=… dport=…
/// src=… dst=… sport=… dport=… [ASSURED] mark=… use=…
/// Для UDP состояние отсутствует. Непонятная строка даёт null.
/// </summary>
public static class ConntrackParser
{
    public static ConntrackFlow? ParseLine(string line)
    {
        var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 2 || (tokens[0] != "ipv4" && tokens[0] != "ipv6"))
        {
            return null;
        }
        var protoIndex = Array.FindIndex(tokens, token => token is "tcp" or "udp");
        if (protoIndex < 0)
        {
            return null;
        }
        var type = tokens[protoIndex] == "tcp" ? ConnectionType.Tcp : ConnectionType.Udp;
        var state = ReadState(tokens, protoIndex + 1);
        var tuples = new List<(IPAddress Source, int SourcePort, IPAddress Destination, int DestinationPort)>();
        var index = protoIndex + 1;
        while (index + 3 < tokens.Length && tuples.Count < 2)
        {
            if (tokens[index].StartsWith("src=")
                && tokens[index + 1].StartsWith("dst=")
                && tokens[index + 2].StartsWith("sport=")
                && tokens[index + 3].StartsWith("dport="))
            {
                var source = ParseAddress(tokens[index]["src=".Length..]);
                var destination = ParseAddress(tokens[index + 1]["dst=".Length..]);
                if (source is null || destination is null)
                {
                    return null;
                }
                if (!int.TryParse(tokens[index + 2]["sport=".Length..], out var sourcePort)
                    || !int.TryParse(tokens[index + 3]["dport=".Length..], out var destinationPort))
                {
                    return null;
                }
                tuples.Add((source, sourcePort, destination, destinationPort));
                index += 4;
            }
            else
            {
                index++;
            }
        }
        if (tuples.Count < 2)
        {
            return null;
        }
        return new ConntrackFlow(
            type,
            tuples[0].Source, tuples[0].SourcePort, tuples[0].Destination, tuples[0].DestinationPort,
            tuples[1].Source, tuples[1].SourcePort, tuples[1].Destination, tuples[1].DestinationPort,
            state);
    }

    private static TcpState? ReadState(string[] tokens, int from)
    {
        for (var index = from; index < tokens.Length; index++)
        {
            if (tokens[index].StartsWith("src="))
            {
                return null;
            }
            if (tokens[index].Length > 0 && IsStateToken(tokens[index]))
            {
                return MapState(tokens[index]);
            }
        }
        return null;
    }

    private static bool IsStateToken(string token)
    {
        return token.Length > 0
            && token.All(character =>
                (character >= 'A' && character <= 'Z') || character == '_' || char.IsDigit(character))
            && token.Any(character => character >= 'A' && character <= 'Z');
    }

    private static TcpState? MapState(string token)
    {
        return token switch
        {
            "ESTABLISHED" => TcpState.Established,
            "SYN_SENT" or "SYN_SENT2" => TcpState.SynSent,
            "SYN_RECV" => TcpState.SynRecv,
            "FIN_WAIT" => TcpState.FinWait1,
            "CLOSE_WAIT" => TcpState.CloseWait,
            "LAST_ACK" => TcpState.LastAck,
            "TIME_WAIT" => TcpState.TimeWait,
            "CLOSE" => TcpState.Close,
            "LISTEN" => TcpState.Listen,
            _ => null
        };
    }

    private static IPAddress? ParseAddress(string value)
    {
        return IPAddress.TryParse(value, out var address) ? address : null;
    }
}
