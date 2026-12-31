using System.Globalization;
using System.Text;
using PacketDotNet;
using Peepnet.Core;
using SharpPcap;
using SharpPcap.LibPcap;

namespace Peepnet.App;

/// <summary>
/// Запись полного дампа трафика в pcap-файл. Пакеты всех устройств захвата
/// приводятся к канальному формату Raw (чистый IP), поэтому файл всегда один.
/// </summary>
public sealed class PcapRecorder : IDisposable
{
    private const int FullSnapshotLength = 65536;
    private const int TruncatedSnapshotLength = 512;
    private const int ReadTimeoutMilliseconds = 1000;

    private readonly List<ILiveDevice> _devices = new();
    private readonly object _writeGate = new();
    private readonly CaptureDropCounter _dropCounter = new();
    private readonly RecordingTrafficCounter _trafficCounter = new();
    private CaptureFileWriterDevice? _writer;
    private volatile ProcessTrafficFilter? _processFilter;
    private long _packetsWritten;
    private volatile string? _writeError;

    public bool IsRecording { get; private set; }

    public string? OutputPath { get; private set; }

    public string? Error { get; private set; }

    /// <summary>Первая ошибка записи файла дампа (например, закончилось место
    /// на диске). Читает модель окна раз в секунду и останавливает запись.</summary>
    public string? WriteError => _writeError;

    /// <summary>Усечение пакетов: при включении в дамп пишется только начало
    /// каждого пакета — адреса, порты и домены сохраняются, содержимое
    /// обрезается. Читается при старте записи.</summary>
    public bool TruncatePackets { get; set; }

    internal int EffectiveSnapLength => TruncatePackets ? TruncatedSnapshotLength : FullSnapshotLength;

    public string? ProcessName { get; private set; }

    public int? ProcessPid { get; private set; }

    public long PacketsWritten => _packetsWritten;

    /// <summary>Пакеты, потерянные libpcap с начала записи. Обновляется
    /// раз в секунду вызовом RefreshStatistics из тика окна.</summary>
    public long DroppedPackets => _dropCounter.Dropped;

    /// <summary>Счётчики байт по соединениям записи: пополняется каждым
    /// записанным пакетом, очищается при старте новой записи.</summary>
    public RecordingTrafficCounter TrafficCounter => _trafficCounter;

    /// <summary>Читает статистику libpcap по всем открытым устройствам.
    /// Ошибка чтения счётчиков устройства не мешает остальным.</summary>
    public void RefreshStatistics()
    {
        if (!IsRecording)
        {
            return;
        }
        _dropCounter.Update(_devices.Select(ReadStatistics).Where(statistic => statistic is not null));
    }

    private static ICaptureStatistics? ReadStatistics(ILiveDevice device)
    {
        try
        {
            return (device as PcapDevice)?.Statistics;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Начинает запись всего трафика в новый файл и возвращает его путь (null при неудаче).</summary>
    public string? Start(string directory, DateTime sessionStarted, string? deviceName = null)
    {
        return StartInternal(directory, BuildDumpFileName(sessionStarted, processName: null, pid: null, deviceName), processName: null, pid: null, processFilter: null, deviceName);
    }

    /// <summary>Начинает запись трафика только одной программы (null при неудаче).</summary>
    public string? StartForProcess(string directory, DateTime sessionStarted, string processName, int pid, string? deviceName = null)
    {
        var filter = new ProcessTrafficFilter();
        return StartInternal(directory, BuildDumpFileName(sessionStarted, processName, pid, deviceName), processName, pid, filter, deviceName);
    }

    /// <summary>Имя файла дампа: peepnet-программа-PID-(интерфейс)-дата.pcap;
    /// части без данных опускаются. Неверные для имени файла символы заменяются.</summary>
    internal static string BuildDumpFileName(DateTime sessionStarted, string? processName, int? pid, string? deviceName)
    {
        var builder = new StringBuilder("peepnet");
        if (processName is not null)
        {
            builder.Append('-').Append(string.Join("_", processName.Split(Path.GetInvalidFileNameChars())));
        }
        if (pid is not null)
        {
            builder.Append('-').Append(pid.Value.ToString(CultureInfo.InvariantCulture));
        }
        if (deviceName is not null)
        {
            builder.Append('-').Append('(')
                .Append(string.Join("_", deviceName.Split(Path.GetInvalidFileNameChars())))
                .Append(')');
        }
        builder.Append('-')
            .Append(sessionStarted.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture))
            .Append(".pcap");
        return builder.ToString();
    }

    /// <summary>Обновляет набор сокетов записываемой программы (раз в секунду).</summary>
    public void UpdateProcessEndpoints(IEnumerable<Peepnet.Core.ConnectionRecord> records)
    {
        _processFilter?.Update(records);
    }

    private string? StartInternal(string directory, string fileName, string? processName, int? pid, ProcessTrafficFilter? processFilter, string? deviceName)
    {
        if (IsRecording)
        {
            return OutputPath;
        }
        try
        {
            Error = null;
            var path = Path.Combine(directory, fileName);
            if (!OpenDevices(deviceName))
            {
                return null;
            }
            _writer = new CaptureFileWriterDevice(path, FileMode.Create);
            // LinkLayers.RawLegacy = DLT_RAW (12) — единственный «сырой IP» формат,
            // который libpcap согласен писать в savefile (LinkLayers.Raw = 101
            // отклоняется ошибкой "link-layer type 101 isn't supported in savefiles").
            _writer.Open(new DeviceConfiguration
            {
                LinkLayerType = LinkLayers.RawLegacy,
                Snaplen = EffectiveSnapLength
            });
            _processFilter = processFilter;
            ProcessName = processName;
            ProcessPid = pid;
            OutputPath = path;
            IsRecording = true;
            _packetsWritten = 0;
            _dropCounter.Reset();
            _trafficCounter.Reset();
            _writeError = null;
            DebugLog.Info(processFilter is null
                ? $"pcap: запись начата: {path}"
                : $"pcap: запись программы начата: {processName} ({pid}): {path}");
            return path;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            DebugLog.Info("pcap: не удалось начать запись: " + DebugLog.Describe(ex));
            Stop();
            return null;
        }
    }

    private bool OpenDevices(string? deviceName)
    {
        _deviceOpenError = null;
        var all = CaptureDeviceList.New();
        if (deviceName is not null)
        {
            var selected = all.FirstOrDefault(device => device.Name == deviceName);
            if (selected is null)
            {
                Error = Localizer.Format(StringKey.ReasonInterfaceNotFound, deviceName);
                DebugLog.Info("pcap: устройство «" + deviceName + "» не найдено, запись не начата");
                return false;
            }
            if (!TryOpenDevice(selected))
            {
                Error = Localizer.Format(StringKey.ReasonInterfaceOpenFailed, deviceName);
                if (_deviceOpenError is { } reason)
                {
                    Error += ": " + reason;
                }
                return false;
            }
            DebugLog.Info("pcap: запись на устройстве «" + deviceName + "» (выбрано в меню)");
            return true;
        }
        var any = all.FirstOrDefault(device => device.Name == "any");
        var candidates = any is not null
            ? new[] { any }
            : all.Where(device => device.Name != "any").ToArray();
        foreach (var device in candidates)
        {
            if (TryOpenDevice(device))
            {
                DebugLog.Info($"pcap: устройство «{device.Name}» открыто, формат канала: {device.LinkType}");
            }
        }
        if (_devices.Count == 0)
        {
            Error = Localizer.Get(StringKey.ReasonNoCaptureDevices);
            DebugLog.Info("pcap: устройства захвата не найдены");
            return false;
        }
        return true;
    }

    private string? _deviceOpenError;

    /// <summary>Переводит известные ошибки активации устройства; прочие — как есть.</summary>
    internal static string DescribeDeviceError(Exception ex)
    {
        return ex.Message.Contains("InterfaceNotUp", StringComparison.Ordinal)
            ? Localizer.Get(StringKey.ReasonInterfaceDown)
            : ex.Message;
    }

    private bool TryOpenDevice(ILiveDevice device)
    {
        try
        {
            device.Open(new DeviceConfiguration
            {
                Snaplen = EffectiveSnapLength,
                ReadTimeout = ReadTimeoutMilliseconds
            });
            device.OnPacketArrival += OnPacketArrival;
            device.StartCapture();
            _devices.Add(device);
            return true;
        }
        catch (Exception ex)
        {
            DebugLog.Info($"pcap: устройство «{device.Name}» не открылось: " + DebugLog.Describe(ex));
            if (_deviceOpenError is null)
            {
                _deviceOpenError = DescribeDeviceError(ex);
            }
            try
            {
                device.Dispose();
            }
            catch
            {
            }
            return false;
        }
    }

    private void OnPacketArrival(object sender, PacketCapture capture)
    {
        CaptureFileWriterDevice? writer;
        lock (_writeGate)
        {
            writer = _writer;
        }
        if (writer is null)
        {
            return;
        }
        try
        {
            var raw = capture.GetPacket();
            var ipPacket = DnsPayloadExtractor.TryExtractIpPacket(raw.LinkLayerType, raw.Data);
            if (ipPacket is null)
            {
                return;
            }
            var filter = _processFilter;
            if (filter is not null && !filter.Matches(ipPacket))
            {
                return;
            }
            var record = new RawCapture(LinkLayers.Raw, new PosixTimeval(DateTime.Now), ipPacket, ipPacket.Length);
            lock (_writeGate)
            {
                writer.Write(record);
                _packetsWritten++;
            }
            var endpoint = IpEndpointReader.TryRead(ipPacket);
            if (endpoint is not null)
            {
                _trafficCounter.Add(endpoint);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            if (_writeError is null)
            {
                _writeError = ex.Message;
            }
        }
        catch
        {
        }
    }

    public string? FileSizeText
    {
        get
        {
            if (OutputPath is null)
            {
                return null;
            }
            try
            {
                return FileSize.Text(new FileInfo(OutputPath).Length);
            }
            catch (IOException)
            {
                return null;
            }
        }
    }

    public void Stop()
    {
        var wasRecording = IsRecording;
        lock (_writeGate)
        {
            try
            {
                _writer?.Close();
                _writer?.Dispose();
            }
            catch
            {
            }
            _writer = null;
        }
        ReleaseDevices();
        IsRecording = false;
        _processFilter = null;
        ProcessName = null;
        ProcessPid = null;
        if (wasRecording)
        {
            DebugLog.Info($"pcap: запись остановлена: {OutputPath}, пакетов: {_packetsWritten}, потеряно: {_dropCounter.Dropped}");
        }
    }

    public void Dispose()
    {
        Stop();
    }

    private void ReleaseDevices()
    {
        foreach (var device in _devices)
        {
            try
            {
                device.StopCapture();
                device.Dispose();
            }
            catch
            {
            }
        }
        _devices.Clear();
    }
}
