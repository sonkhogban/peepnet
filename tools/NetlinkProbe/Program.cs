using System.Net;
using System.Net.Sockets;
using Peepnet.Core;

// Диагностическая утилита: читает таблицу conntrack тем же кодом, что окно
// Peepnet, и печатает результат и причину сбоя. Запуск под root:
// sudo ./NetlinkProbe

var reader = new ConntrackNetlinkReader();
var table = new ConntrackTable(new RealProcFileSystem(), netlink: reader);

Console.WriteLine($"ОС: {Environment.OSVersion.VersionString}");
Console.WriteLine($"пользователь: {Environment.UserName}");
PrintSocketMatrix();
Console.WriteLine($"транспорт: {table.Transport}");
Console.WriteLine($"причина: {table.UnavailabilityReason ?? "—"}");

var flows = table.Read();
Console.WriteLine($"потоков: {flows.Count}");
foreach (var flow in flows.Take(10))
{
    var state = flow.State?.ToString() ?? "без состояния";
    Console.WriteLine(
        $"  {flow.Type} {flow.OrigSource}:{flow.OrigSourcePort} > {flow.OrigDestination}:{flow.OrigDestinationPort} — {state}");
}

// Перебор комбинаций «семейство × тип × протокол»: отделяет ограничение
// .NET от ограничения ядра. 16 — netlink, 17 — packet, 1 — unix.
static void PrintSocketMatrix()
{
    var combinations = new (AddressFamily Family, SocketType Type, ProtocolType Protocol, string Name)[]
    {
        ((AddressFamily)16, SocketType.Raw, (ProtocolType)12, "16 netlink, Raw, 12"),
        ((AddressFamily)16, SocketType.Raw, (ProtocolType)0, "16 netlink, Raw, 0"),
        ((AddressFamily)17, SocketType.Raw, (ProtocolType)0, "17 packet, Raw, 0"),
        (AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified, "1 unix, Stream, 0")
    };
    foreach (var (family, type, protocol, name) in combinations)
    {
        string result;
        try
        {
            using var probe = new Socket(family, type, protocol);
            result = "создаётся";
        }
        catch (SocketException ex)
        {
            result = $"нет: {ex.SocketErrorCode} (код {ex.NativeErrorCode})";
        }
        Console.WriteLine($"сокет({name}): {result}");
    }
}
