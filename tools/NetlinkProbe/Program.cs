using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Peepnet.App;
using Peepnet.Core;

// Диагностическая утилита: читает таблицу conntrack и проверяет обе цепочки
// Peepnet на настоящем ядре — пинг-сокеты и события conntrack.
// Запуск под root: sudo ./NetlinkProbe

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

RunPingTest();
RunEventTest();

// Проверка цепочки ping: запуск ping, сырые таблицы, разбор сканером.
static void RunPingTest()
{
    Console.WriteLine();
    Console.WriteLine("== пинг-тест ==");
    Console.WriteLine($"/proc/net/icmp существует: {File.Exists("/proc/net/icmp")}");
    Console.WriteLine($"/proc/net/icmp6 существует: {File.Exists("/proc/net/icmp6")}");
    try
    {
        var ping = Process.Start(new ProcessStartInfo("ping", "-c 3 -W 2 8.8.8.8"));
        Thread.Sleep(1500);
        PrintFile("/proc/net/icmp");
        PrintFile("/proc/net/raw");
        var scanner = new ConnectionScanner(new RealProcFileSystem(), "/proc");
        var records = scanner.Scan().Where(record => record.Type == ConnectionType.Icmp).ToList();
        Console.WriteLine($"ICMP-записей сканером: {records.Count}");
        foreach (var record in records)
        {
            Console.WriteLine(
                $"  {record.ProcessName} (pid {record.Pid}) {record.LocalAddress} → {record.RemoteAddress}, inode {record.Inode}");
        }
        ping?.WaitForExit(10_000);
    }
    catch (Exception ex)
    {
        Console.WriteLine("пинг-тест не удался: " + ex.Message);
    }
}

// Проверка цепочки событий: подписка, генерация соединений, разбор,
// сопоставление с /proc через насос.
static void RunEventTest()
{
    Console.WriteLine();
    Console.WriteLine("== тест событий conntrack ==");
    var eventReader = new ConntrackEventReader();
    var started = eventReader.Start();
    Console.WriteLine(started
        ? "подписка: запущена"
        : "подписка не удалась: " + (eventReader.LastFailure ?? "причина неизвестна"));
    if (!started)
    {
        return;
    }

    var clients = new List<TcpClient>();
    var connected = 0;
    for (var attempt = 0; attempt < 3; attempt++)
    {
        try
        {
            var client = new TcpClient();
            client.Connect("example.com", 80);
            clients.Add(client);
            connected++;
        }
        catch (Exception ex)
        {
            Console.WriteLine("соединение не удалось: " + ex.Message);
        }
    }
    Console.WriteLine($"открыто соединений: {connected}");

    Thread.Sleep(3000);
    var drained = eventReader.DrainNewFlows();
    Console.WriteLine($"событий получено: {drained.Count}; потери: {eventReader.LostEvents}");
    var tcpUdp = drained.Where(flow => flow.Type is ConnectionType.Tcp or ConnectionType.Udp).ToList();
    Console.WriteLine($"потоков TCP/UDP: {tcpUdp.Count}");
    foreach (var flow in tcpUdp.Take(8))
    {
        Console.WriteLine(
            $"  {flow.Type} {flow.OrigSource}:{flow.OrigSourcePort} > {flow.OrigDestination}:{flow.OrigDestinationPort}");
    }

    // Полный конвейер: разобранные вручную события возвращаются в насос
    // через источник-повтор — насос сканирует /proc и сопоставляет.
    var probeFlows = new Queue<ConntrackFlow>();
    foreach (var flow in tcpUdp)
    {
        probeFlows.Enqueue(flow);
    }
    var replayPump = new ConntrackFlowPump(new ReplaySource(probeFlows), new RealProcFileSystem());
    replayPump.ProcessBatch();
    var records = replayPump.ConsumePending();
    Console.WriteLine($"записей после сопоставления с /proc: {records.Count}");
    foreach (var record in records.Take(10))
    {
        Console.WriteLine(
            $"  {record.ProcessName} (pid {record.Pid}) {record.LocalAddress}:{record.LocalPort} → {record.RemoteAddress}:{record.RemotePort}, inode {record.Inode}");
    }

    foreach (var client in clients)
    {
        client.Dispose();
    }
    eventReader.Dispose();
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

static void PrintFile(string path)
{
    Console.WriteLine($"-- {path} --");
    try
    {
        foreach (var line in File.ReadLines(path).Take(12))
        {
            Console.WriteLine(line);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine("не прочитан: " + ex.Message);
    }
}

internal sealed class ReplaySource(Queue<ConntrackFlow> flows) : IConntrackEventSource
{
    public IReadOnlyList<ConntrackFlow> DrainNewFlows()
    {
        var drained = new List<ConntrackFlow>();
        while (flows.TryDequeue(out var flow))
        {
            drained.Add(flow);
        }
        return drained;
    }
}
