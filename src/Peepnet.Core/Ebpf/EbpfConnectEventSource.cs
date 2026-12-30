using System.Collections.Concurrent;
using System.Diagnostics;

namespace Peepnet.Core;

/// <summary>
/// Источник событий connect() для мгновенной передачи потребителю.
/// </summary>
public interface IEbpfConnectSource
{
    /// <summary>Забрать накопленные события и очистить накопитель.</summary>
    IReadOnlyList<EbpfConnectEvent> DrainConnects();
}

/// <summary>
/// Запускает нативного помощника peepnet-ebpf и читает его события.
/// Помощник грузит BPF-программу на трейспоинт sys_enter_connect и печатает
/// по строке на каждое соединение. Работает в Linux под root; при любой
/// недоступности тихо молчит: основной путь остаётся периодический опрос.
/// Диагностические строки помощника (stderr) уходят в колбэк — обычно debug.log.
/// </summary>
public sealed class EbpfConnectEventSource : IEbpfConnectSource, IDisposable
{
    private const string ReadyLine = "ready";

    private readonly string _helperPath;
    private readonly string _bpfObjectPath;
    private readonly Action<string>? _diagnostic;
    private readonly Func<EbpfConnectEvent, EbpfConnectEvent>? _enrichor;
    private readonly ConcurrentQueue<EbpfConnectEvent> _pending = new();
    private readonly object _gate = new();
    private Process? _process;
    private bool _disposed;

    /// <summary>Причина, по которой события недоступны. null — работает или ещё не запускалась.</summary>
    public string? LastFailure { get; private set; }

    /// <summary>true — помощник запущен и подписка работает.</summary>
    public bool IsReady { get; private set; }

    /// <summary>Событий получено с момента старта. Для диагностики.</summary>
    public long TotalEvents { get; private set; }

    public EbpfConnectEventSource(
        string helperPath,
        string bpfObjectPath,
        Action<string>? diagnostic = null,
        Func<EbpfConnectEvent, EbpfConnectEvent>? enrichor = null)
    {
        _helperPath = helperPath;
        _bpfObjectPath = bpfObjectPath;
        _diagnostic = diagnostic;
        _enrichor = enrichor;
    }

    /// <summary>Запускает помощника. false — события недоступны, причина в LastFailure.</summary>
    public bool Start()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }
            if (_process is not null)
            {
                return true;
            }
            if (!OperatingSystem.IsLinux())
            {
                LastFailure = "события connect доступны только в Linux";
                return false;
            }
            if (!File.Exists(_helperPath) || !File.Exists(_bpfObjectPath))
            {
                LastFailure = "файлы помощника eBPF не найдены";
                return false;
            }
            try
            {
                return StartProcess();
            }
            catch (Exception ex)
            {
                LastFailure = "запуск помощника eBPF: " + ex.Message;
                return false;
            }
        }
    }

    private bool StartProcess()
    {
        var info = new ProcessStartInfo
        {
            FileName = _helperPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.ArgumentList.Add(_bpfObjectPath);
        _process = Process.Start(info);
        if (_process is null)
        {
            LastFailure = "помощник eBPF не запустился";
            return false;
        }
        _process.OutputDataReceived += OnOutputLine;
        _process.ErrorDataReceived += OnErrorLine;
        _process.Exited += OnExited;
        _process.EnableRaisingEvents = true;
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
        return true;
    }

    private void OnOutputLine(object sender, DataReceivedEventArgs e)
    {
        var line = e.Data;
        if (string.IsNullOrEmpty(line))
        {
            return;
        }
        if (line == ReadyLine)
        {
            IsReady = true;
            return;
        }
        if (EbpfConnectEvent.TryParse(line, out var parsed) && parsed is not null)
        {
            if (_enrichor is not null)
            {
                // чтение /proc в момент события: процесс точно жив, сбой оставляет поля пустыми
                try
                {
                    parsed = _enrichor(parsed);
                }
                catch (Exception)
                {
                }
            }
            TotalEvents++;
            _pending.Enqueue(parsed);
        }
    }

    private void OnErrorLine(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is { Length: > 0 } text)
        {
            _diagnostic?.Invoke(text);
        }
    }

    private void OnExited(object? sender, EventArgs e)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            var code = _process?.ExitCode.ToString() ?? "?";
            IsReady = false;
            LastFailure = "помощник eBPF завершился: код " + code;
            _diagnostic?.Invoke("завершён: код " + code + " — подписка остановлена, работает только опрос");
            _process = null;
        }
    }

    public IReadOnlyList<EbpfConnectEvent> DrainConnects()
    {
        if (_pending.IsEmpty)
        {
            return Array.Empty<EbpfConnectEvent>();
        }
        var events = new List<EbpfConnectEvent>();
        while (_pending.TryDequeue(out var parsed))
        {
            events.Add(parsed);
        }
        return events;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            if (_process is not null)
            {
                try
                {
                    if (!_process.HasExited)
                    {
                        _process.Kill(true);
                    }
                    _process.Dispose();
                }
                catch (Exception)
                {
                    // процесс уже умер — нечего останавливать
                }
                _process = null;
            }
            _pending.Clear();
        }
    }
}
