using System.Net;

namespace Peepnet.Core;

/// <summary>
/// Событие connect(), пойманное eBPF-программой в момент системного вызова.
/// Пришло раньше, чем сокет попал в /proc: процесс и адрес уже известны.
/// Поля после ProcessName заполняет EbpfEventEnricher в момент прихода
/// события, пока процесс жив: дескриптор fd разбирается из строки, сокет
/// и cgroup дочитываются из /proc. Необогащённое событие оставляет их
/// пустыми — работает запасной путь насоса.
/// </summary>
public sealed record EbpfConnectEvent(
    int Pid,
    IPAddress RemoteAddress,
    int RemotePort,
    string ProcessName,
    int Fd = 0,
    long Inode = 0,
    ConnectionType? SocketType = null,
    IPAddress? LocalAddress = null,
    int? LocalPort = null,
    TcpState? State = null,
    string ProcessPath = "")
{
    /// <summary>
    /// Разбирает строку помощника peepnet-ebpf:
    /// «connect tgid=3393 tid=3393 uid=1001 fd=4 af=IPv4 addr=127.0.0.1 port=8099 comm=curl».
    /// Имя процесса берётся целиком до конца строки — comm ядра допускает пробелы.
    /// </summary>
    public static bool TryParse(string line, out EbpfConnectEvent? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }
        var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 2 || fields[0] != "connect")
        {
            return false;
        }
        int pid = 0;
        int port = 0;
        int fd = 0;
        IPAddress? address = null;
        string? process = null;
        foreach (var field in fields.Skip(1))
        {
            if (process is not null)
            {
                // имя процесса с пробелами — склеиваем обратно
                process += " " + field;
                continue;
            }
            var separator = field.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }
            var key = field[..separator];
            var value = field[(separator + 1)..];
            switch (key)
            {
                case "tgid":
                    int.TryParse(value, out pid);
                    break;
                case "addr":
                    IPAddress.TryParse(value, out address);
                    break;
                case "port":
                    int.TryParse(value, out port);
                    break;
                case "fd":
                    int.TryParse(value, out fd);
                    break;
                case "comm":
                    process = value;
                    break;
            }
        }
        if (pid <= 0 || address is null || port <= 0 || string.IsNullOrEmpty(process))
        {
            return false;
        }
        parsed = new EbpfConnectEvent(pid, address, port, process, fd);
        return true;
    }
}
