using System.Net;
using PacketDotNet;
using Peepnet.Core;
using SharpPcap;

namespace Peepnet.App;

public sealed class DnsSniffer : IDisposable
{
    private const int SnapLength = 65536;
    private const int ReadTimeoutMilliseconds = 1000;

    private readonly SniffedDnsCache _cache;
    private readonly List<ILiveDevice> _devices = new();
    private readonly HashSet<LinkLayers> _loggedParseFailures = new();
    private readonly object _gate = new();
    private readonly HashSet<IPAddress> _loggedSniAddresses = new();
    private int _packetsSeen;
    private int _answersSeen;
    private int _sniSeen;

    public DnsSniffer(SniffedDnsCache cache)
    {
        _cache = cache;
    }

    public bool IsRunning { get; private set; }

    public string? Error { get; private set; }

    public int PacketsSeen => _packetsSeen;

    public int AnswersSeen => _answersSeen;

    /// <summary>Имён из TLS-рукопожатий разобрано. Для диагностики.</summary>
    public int SniSeen => _sniSeen;

    public void Start()
    {
        Start(deviceName: null);
    }

    /// <summary>
    /// Запускает наблюдение на выбранном устройстве; null — «Все» (устройство
    /// «any», при неудаче — все устройства по отдельности). Выбранное устройство
    /// не открылось — запасной вариант «Все», наблюдение не выключается.
    /// </summary>
    public void Start(string? deviceName)
    {
        lock (_gate)
        {
            try
            {
                var all = CaptureDeviceList.New();
                DebugLog.Info($"sniffer: платформа {Environment.OSVersion}, устройств найдено: {all.Count}");
                if (deviceName is not null)
                {
                    var selected = all.FirstOrDefault(device => device.Name == deviceName);
                    if (selected is not null && TryOpenDevice(selected))
                    {
                        DebugLog.Info($"sniffer: захват на устройстве «{deviceName}» (выбрано в меню)");
                        FinishStart();
                        return;
                    }
                    DebugLog.Info($"sniffer: устройство «{deviceName}» не открылось, запас — «Все»");
                }
                var any = all.FirstOrDefault(device => device.Name == "any");
                if (any is not null && TryOpenDevice(any))
                {
                    DebugLog.Info("sniffer: захват на устройстве «any»");
                }
                else
                {
                    foreach (var device in all.Where(device => device.Name != "any"))
                    {
                        if (TryOpenDevice(device))
                        {
                            DebugLog.Info($"sniffer: захват на устройстве «{device.Name}»");
                        }
                    }
                }
                FinishStart();
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                DebugLog.Info("sniffer: ошибка запуска: " + DebugLog.Describe(ex));
                ReleaseDevices();
            }
        }
    }

    /// <summary>Перезапускает наблюдение на выбранном устройстве.</summary>
    public void Restart(string? deviceName)
    {
        lock (_gate)
        {
            ReleaseDevices();
            Error = null;
        }
        Start(deviceName);
    }

    private void FinishStart()
    {
        IsRunning = _devices.Count > 0;
        if (!IsRunning)
        {
            Error = "no capture devices";
            DebugLog.Info("sniffer: устройства захвата не найдены");
        }
    }

    private bool TryOpenDevice(ILiveDevice device)
    {
        try
        {
            device.Open(new DeviceConfiguration
            {
                Snaplen = SnapLength,
                ReadTimeout = ReadTimeoutMilliseconds
            });
            device.Filter = "port 53 or (tcp dst port 443)";
            device.OnPacketArrival += OnPacketArrival;
            device.StartCapture();
            _devices.Add(device);
            DebugLog.Info($"sniffer: «{device.Name}» открыт, формат канала: {device.LinkType}");
            return true;
        }
        catch (Exception ex)
        {
            DebugLog.Info($"sniffer: устройство «{device.Name}» не открылось: {DebugLog.Describe(ex)}");
            try
            {
                device.Close();
            }
            catch
            {
            }
            return false;
        }
    }

    private void OnPacketArrival(object sender, PacketCapture capture)
    {
        try
        {
            Interlocked.Increment(ref _packetsSeen);
            var raw = capture.GetPacket();
            var payload = DnsPayloadExtractor.TryExtractUdpPayload(raw.LinkLayerType, raw.Data);
            if (payload is not null && payload.Length > 0)
            {
                var stored = _cache.OnMessage(payload);
                if (stored > 0)
                {
                    var answers = Interlocked.Add(ref _answersSeen, stored);
                    if (answers % 50 < stored)
                    {
                        DebugLog.Info($"sniffer: DNS-ответов разобрано: {answers}, пакетов: {_packetsSeen}");
                    }
                }
                return;
            }
            TryReadClientHello(raw);
        }
        catch
        {
        }
    }

    /// <summary>
    /// Имя сайта из TLS-рукопожатия исходящего HTTPS-соединения: точное имя
    /// для кэша, приоритетнее DNS-ответа. Не-рукопожатие — обычное дело,
    /// молча пропускаем.
    /// </summary>
    private void TryReadClientHello(RawCapture raw)
    {
        var segment = DnsPayloadExtractor.TryExtractTcpPayload(raw.LinkLayerType, raw.Data);
        if (segment is null)
        {
            LogParseFailure(raw.LinkLayerType);
            return;
        }
        var name = TlsClientHelloParser.TryParseServerName(segment.Data);
        if (name is null)
        {
            return;
        }
        _cache.RememberSni(segment.Destination, name);
        var seen = Interlocked.Increment(ref _sniSeen);
        lock (_loggedSniAddresses)
        {
            if (_loggedSniAddresses.Add(segment.Destination))
            {
                DebugLog.Info($"sni: {segment.Destination} → {name} (имён: {seen})");
            }
        }
    }

    private void LogParseFailure(LinkLayers linkLayerType)
    {
        lock (_loggedParseFailures)
        {
            if (!_loggedParseFailures.Add(linkLayerType))
            {
                return;
            }
        }
            DebugLog.Info("sniffer: пакет не разобран (формат канала: " + linkLayerType + ")");
    }

    public void Dispose()
    {
        lock (_gate)
        {
            ReleaseDevices();
        }
    }

    private void ReleaseDevices()
    {
        foreach (var device in _devices)
        {
            try
            {
                device.StopCapture();
                device.Close();
            }
            catch
            {
            }
        }
        _devices.Clear();
        IsRunning = false;
    }
}
