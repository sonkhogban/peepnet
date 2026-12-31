using System.Collections.ObjectModel;
using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Peepnet.Core;

namespace Peepnet.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase, IDisposable
{
    private static readonly TimeSpan ClosedRowLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan DnsCacheLifetime = TimeSpan.FromDays(14);
    private static readonly TimeSpan InnerProcessLifetime = TimeSpan.FromSeconds(10);
    internal const long LowSpaceThresholdBytes = 5L * 1024 * 1024 * 1024;
    internal const long LargeFolderThresholdBytes = 20L * 1024 * 1024 * 1024;
    internal const int MaxNotifications = 100;

    private ConnectionMonitor? _monitor;
    private readonly DomainCache _domainCache;
    private readonly SniffedDnsCache _sniffedCache;
    private readonly DnsSniffer? _sniffer;
    private readonly GeoIpService _geoIp = GeoIpService.LoadFromDefaultLocations();
    private readonly GeoIpUpdater _geoIpUpdater = new();
    private PcapRecorder _recorder = new();
    private readonly ContainerFlowSource _containerFlowSource = new(new RealProcFileSystem(), netlink: new ConntrackNetlinkReader());
    private ContainerCgroups _containerCgroups = new(new RealProcFileSystem());
    private readonly object _innerGate = new();
    private readonly Dictionary<string, List<ContainerInnerHit>> _innerProcesses = new();
    private IReadOnlyDictionary<string, string> _dockerIdNames = new Dictionary<string, string>();

    /// <summary>Для тестов: подменить рекордер записи.</summary>
    internal PcapRecorder Recorder
    {
        set => _recorder = value;
    }

    /// <summary>Для тестов: подменить источник cgroup.</summary>
    internal ContainerCgroups ContainerCgroups
    {
        set => _containerCgroups = value;
    }

    /// <summary>Для тестов: подменить карту «ID → имя».</summary>
    internal IReadOnlyDictionary<string, string> DockerIdNames
    {
        set => _dockerIdNames = value;
    }
    private readonly ContainerScanThrottle _containerScan;
    private readonly ConntrackFlowPump _flowPump;
    private readonly EbpfConnectPump _ebpfPump;
    private readonly DockerContainerNames _dockerNames = new();
    private readonly List<ConnectionRowViewModel> _rows = new();
    private readonly Dictionary<(string Name, int Pid), ProcessGroupViewModel> _groupIndex = new();
    private readonly DispatcherTimer _timer;
    private readonly ConnectionInterfaceResolver _resolver;
    private readonly bool _hasInjectedResolver;
    private bool _polling;
    private readonly int _ownPid = Environment.ProcessId;
    private string _sessionDirectory = AppPaths.HomeDirectory;
    private (string ProcessName, int Pid)? _recordingGroupKey;
    private string? _recordingInterface;
    private string? _selectedInterface;
    private IReadOnlyList<(string Name, string? Description)> _interfaceDevices = Array.Empty<(string, string?)>();
    private IReadOnlyDictionary<string, bool> _interfaceStates = new Dictionary<string, bool>();
    private string _interfaceMenuSignature = string.Empty;
    private bool _interfaceRefreshing;
    private string? _recordingStoppedReason;
    private string? _diskSpaceWarning;
    private string? _folderSizeWarning;
    private int _diskSpaceTick;
    private readonly List<NotificationViewModel> _notifications = new();
    private int _unreadNotifications;
    private bool _containerUnavailableNotified;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private ObservableCollection<ProcessGroupViewModel> _groups = new();

    [ObservableProperty]
    private ConnectionRowViewModel? _detailsRow;

    [ObservableProperty]
    private ProcessGroupViewModel? _selectedGroup;

    [ObservableProperty]
    private bool _hasDetails;

    [ObservableProperty]
    private IReadOnlyList<MenuItem> _interfaceMenuItems = new List<MenuItem>();

    [ObservableProperty]
    private IReadOnlyList<object> _notificationMenuItems = new List<object>();

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private StringsViewModel _text = new();

    public string SessionDirectory
    {
        get => _sessionDirectory;
        private set
        {
            if (SetProperty(ref _sessionDirectory, value))
            {
                OnPropertyChanged(nameof(FolderMenuHeader));
            }
        }
    }

    internal Func<Task<string?>>? FolderPicker { get; set; }

    internal Func<string, long?>? FreeSpaceBytesProvider { get; set; }

    internal Func<IReadOnlyDictionary<string, bool>>? InterfaceStatesProvider { get; set; }

    internal Action? HistoryOpener { get; set; }

    internal Action? AboutOpener { get; set; }

    public bool IsSessionStarted => _monitor is not null;

    public bool IsRecording => _recorder.IsRecording;

    public string? SelectedInterface => _selectedInterface;

    public string FolderMenuHeader => Localizer.Format(StringKey.MenuFolder, FolderName());

    public string CaptureMenuHeader
    {
        get
        {
            if (_recorder.IsRecording)
            {
                return Localizer.Get(StringKey.CaptureStop);
            }
            var process = SelectedGroup?.ProcessName;
            var interfaceName = _selectedInterface;
            if (process is null && interfaceName is null)
            {
                return Localizer.Get(StringKey.CaptureStart);
            }
            if (process is null)
            {
                return Localizer.Format(StringKey.CaptureInterfaceOnly, interfaceName!);
            }
            if (interfaceName is null)
            {
                return Localizer.Format(StringKey.CaptureProcess, process);
            }
            return Localizer.Format(StringKey.CaptureInterface, process, interfaceName);
        }
    }

    public bool IsThemeAuto => ThemeManager.Current == ThemeMode.Auto;

    public bool IsThemeLight => ThemeManager.Current == ThemeMode.Light;

    public bool IsThemeDark => ThemeManager.Current == ThemeMode.Dark;

    public bool IsLanguageRussian => Localizer.Language == Language.Russian;

    public bool IsLanguageEnglish => Localizer.Language == Language.English;

    public bool IsTruncationOn => TruncationSetting.Current;

    public bool IsTruncationOff => !TruncationSetting.Current;

    public bool IsHideLocalDns => LocalDnsSetting.Current;

    public string NotificationsMenuHeader => _unreadNotifications > 0
        ? Localizer.Format(StringKey.MenuNotificationsCount, _unreadNotifications)
        : Localizer.Get(StringKey.MenuNotifications);

    internal IReadOnlyList<NotificationViewModel> Notifications => _notifications;

    public string GeoIpUpdateButtonText => Localizer.Get(StringKey.GeoIpUpdateButton);

    public MainWindowViewModel()
        : this(resolver: null)
    {
    }

    internal MainWindowViewModel(ConnectionInterfaceResolver? resolver)
    {
        TruncationSetting.Initialize();
        LocalDnsSetting.Initialize();
        _resolver = resolver ?? new ConnectionInterfaceResolver();
        _hasInjectedResolver = resolver is not null;
        _domainCache = new DomainCache(new SystemHostResolver());
        _sniffedCache = new SniffedDnsCache();
        var savedDomains = DnsCacheFile.Load(AppPaths.DnsCachePath, DateTime.Now, DnsCacheLifetime);
        var savedSni = new Dictionary<IPAddress, string>();
        var savedDns = new Dictionary<IPAddress, string>();
        foreach (var (address, cached) in savedDomains)
        {
            if (cached.FromSni)
            {
                savedSni[address] = cached.Domain;
            }
            else
            {
                savedDns[address] = cached.Domain;
            }
        }
        if (savedSni.Count > 0)
        {
            _sniffedCache.ImportSni(savedSni);
        }
        if (savedDns.Count > 0)
        {
            _sniffedCache.Import(savedDns);
        }
        DebugLog.Info($"dns-кэш: загружено записей: {savedDomains.Count} (SNI: {savedSni.Count}), файл: {AppPaths.DnsCachePath}");
        _flowPump = new ConntrackFlowPump(new ConntrackEventReader(), new RealProcFileSystem());
        _ebpfPump = CreateEbpfPump();
        _containerScan = new ContainerScanThrottle(_containerFlowSource.Scan);
        if (AppPaths.TryGetSavedSessionDirectory(out var savedDirectory))
        {
            StartSession(savedDirectory);
        }
        else
        {
            DebugLog.Info("папка сеанса: выбор ещё не сделан, журнал не начат");
        }
        _ = CheckFolderSizeAsync();
        _sniffer = StartSniffer();
        if (!_flowPump.Start())
        {
            DebugLog.Info("события conntrack: подписка не удалась, короткоживущие соединения видит только опрос: "
                + (_flowPump.LastFailure ?? "причина неизвестна"));
        }
        else
        {
            DebugLog.Info("события conntrack: подписка работает");
        }
        if (!_ebpfPump.Start())
        {
            DebugLog.Info("ebpf: подписка не удалась, соединения короче опроса видит только опрос и conntrack: "
                + (_ebpfPump.LastFailure ?? "причина неизвестна"));
        }
        else
        {
            DebugLog.Info("ebpf: помощник запущен, готовность видна в счётчиках раз в 30 с");
        }
        DebugLog.Info($"запуск: peepnet {PeepnetInfo.Version}, root={Posix.IsRunningAsRoot()}, язык={Localizer.Language}");
        RebuildInterfaceMenu();
        RebuildNotificationMenu();
        _ = RefreshInterfaceDataAsync();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += OnTimerTick;
        _timer.Start();
        UpdateStatus();
    }

    private void StartSession(string directory)
    {
        SessionDirectory = directory;
        _monitor = new ConnectionMonitor(
            new RealProcFileSystem(),
            "/proc",
            directory,
            DateTime.Now,
            journalHeader: Localizer.CsvHeader,
            domainLookup: LookupDomain,
            geoLookup: GeoColumnsForJournal,
            ptrLookup: _domainCache.Resolve,
            containerScanner: _containerScan.Tick,
            eventRecords: CollectEventRecords,
            recordFilter: ShouldHideRecord,
            recordTransform: TransformRecord);
        DebugLog.Info($"папка сеанса: {directory}, журнал: {_monitor.JournalPath}");
        OnPropertyChanged(nameof(JournalMenuHeader));
        OnPropertyChanged(nameof(IsSessionStarted));
        ToggleCaptureCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Записи из обоих источников событий: conntrack и eBPF.</summary>
    private IReadOnlyList<ConnectionRecord> CollectEventRecords()
    {
        var conntrack = _flowPump.ConsumePending();
        var ebpf = _ebpfPump.ConsumePending();
        if (conntrack.Count == 0)
        {
            return ebpf;
        }
        if (ebpf.Count == 0)
        {
            return conntrack;
        }
        return conntrack.Concat(ebpf).ToList();
    }

    private EbpfConnectPump CreateEbpfPump()
    {
        EbpfConnectEventSource source;
        if (AppPaths.TryLocateEbpfHelper(out var helper, out var bpfObject))
        {
            var enricher = new EbpfEventEnricher(
                new RealProcFileSystem(),
                containerIdLookup: pid => _containerCgroups.GetContainerId(pid));
            source = new EbpfConnectEventSource(helper, bpfObject, line => DebugLog.Info("ebpf-помощник: " + line), enricher.Enrich);
        }
        else
        {
            source = new EbpfConnectEventSource(string.Empty, string.Empty);
        }
        return new EbpfConnectPump(source, new RealProcFileSystem());
    }

    public async Task RequestSessionFolderOnFirstRunAsync()
    {
        if (!IsSessionStarted)
        {
            await PickSessionDirectoryAsync(firstRun: true);
        }
    }

    private DnsSniffer? StartSniffer()
    {
        var sniffer = new DnsSniffer(_sniffedCache);
        sniffer.Start();
        if (sniffer.Error is { } error)
        {
            DebugLog.Info("запуск сниффера не удался, DNS-наблюдение отключено: " + error);
            AddNotification(isError: true, Localizer.Get(StringKey.StatusDnsUnavailable));
        }
        return sniffer;
    }

    private DomainInfo? LookupDomain(IPAddress address)
    {
        var sni = _sniffedCache.TryGetSni(address);
        if (sni is not null)
        {
            return new DomainInfo(sni, DomainSource.Sni);
        }
        var dns = _sniffedCache.TryGetDns(address);
        return dns is null ? null : new DomainInfo(dns, DomainSource.Dns);
    }

    private (string Country, string Organization) GeoColumnsForJournal(IPAddress address)
    {
        var info = _geoIp.Find(address);
        if (info is null)
        {
            return (string.Empty, string.Empty);
        }
        return (info.CountryName(Localizer.Language == Language.Russian), info.Organization ?? string.Empty);
    }

    public string WindowTitle => "Peepnet " + PeepnetInfo.Version;

    /// <summary>Пункт «Справка» → «Журнал»: путь CSV-файла сеанса;
    /// «—» до выбора папки.</summary>
    public string JournalMenuHeader =>
        Localizer.Format(StringKey.MenuJournalPath, _monitor?.JournalPath ?? Localizer.Get(StringKey.StateNone));

    /// <summary>Пункт «Справка» → «Лог»: путь debug.log.</summary>
    public string LogMenuHeader => Localizer.Format(StringKey.MenuLogPath, DebugLog.Path);

    /// <summary>Имя файла дампа рядом с кнопкой остановки записи;
    /// null — записи нет.</summary>
    public string? RecordingFileLabel =>
        _recorder.IsRecording && _recorder.OutputPath is { } path ? Path.GetFileName(path) : null;

    private string FolderName()
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(SessionDirectory));
        return string.IsNullOrEmpty(name) ? SessionDirectory : name;
    }

    public void OpenDetails(ConnectionRowViewModel row)
    {
        DetailsRow = row;
        HasDetails = true;
        row.SetContainerInnerProcesses(GetContainerInnerProcesses(row));
    }

    internal void SelectGroup(ProcessGroupViewModel group)
    {
        SelectedGroup = group;
    }

    internal void ClearSelection()
    {
        SelectedGroup = null;
    }

    partial void OnSelectedGroupChanged(ProcessGroupViewModel? oldValue, ProcessGroupViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }
        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }
        OnPropertyChanged(nameof(CaptureMenuHeader));
    }

    [RelayCommand]
    private void SetInterface(string? name)
    {
        if (string.Equals(_selectedInterface, name))
        {
            return;
        }
        _selectedInterface = name;
        DebugLog.Info("интерфейс: выбран " + (name ?? "«Все»"));
        OnPropertyChanged(nameof(SelectedInterface));
        OnPropertyChanged(nameof(CaptureMenuHeader));
        ClearSelection();
        Refilter();
        RebuildInterfaceMenu();
        UpdateStatus();
        RestartSniffer();
    }

    private void RestartSniffer()
    {
        if (_sniffer is null)
        {
            return;
        }
        var name = _selectedInterface;
        Task.Run(() => _sniffer.Restart(name));
    }

    private void RebuildInterfaceMenu()
    {
        var items = new List<MenuItem>();
        var all = new MenuItem
        {
            Header = Localizer.Get(StringKey.InterfaceAll),
            Command = SetInterfaceCommand,
            CommandParameter = null,
            IsChecked = _selectedInterface is null,
            ToggleType = MenuItemToggleType.Radio
        };
        items.Add(all);
        foreach (var device in _interfaceDevices)
        {
            var item = new MenuItem
            {
                Header = BuildInterfaceMenuItemHeader(
                    device.Name,
                    _interfaceStates.TryGetValue(device.Name, out var down) && down),
                Command = SetInterfaceCommand,
                CommandParameter = device.Name,
                IsChecked = _selectedInterface == device.Name,
                ToggleType = MenuItemToggleType.Radio
            };
            if (!string.IsNullOrWhiteSpace(device.Description))
            {
                ToolTip.SetTip(item, device.Description);
            }
            items.Add(item);
        }
        InterfaceMenuItems = items;
    }

    /// <summary>Добавляет уведомление (ошибка или предупреждение) в список
    /// меню «Уведомления». Максимум 100 записей, старые вытесняются.</summary>
    internal void AddNotification(bool isError, string text)
    {
        _notifications.Add(new NotificationViewModel(DateTime.Now, isError, text));
        if (_notifications.Count > MaxNotifications)
        {
            _notifications.RemoveRange(0, _notifications.Count - MaxNotifications);
        }
        _unreadNotifications++;
        RebuildNotificationMenu();
        OnPropertyChanged(nameof(NotificationsMenuHeader));
    }

    /// <summary>Открытие списка снимает счётчик непрочитанных.</summary>
    internal void MarkNotificationsRead()
    {
        if (_unreadNotifications == 0)
        {
            return;
        }
        _unreadNotifications = 0;
        OnPropertyChanged(nameof(NotificationsMenuHeader));
    }

    [RelayCommand]
    private void ClearNotifications()
    {
        if (_notifications.Count == 0)
        {
            return;
        }
        _notifications.Clear();
        _unreadNotifications = 0;
        RebuildNotificationMenu();
        OnPropertyChanged(nameof(NotificationsMenuHeader));
    }

    private void RebuildNotificationMenu()
    {
        var items = new List<object>();
        if (_notifications.Count == 0)
        {
            items.Add(new MenuItem
            {
                Header = Localizer.Get(StringKey.NotificationsEmpty),
                IsEnabled = false
            });
        }
        else
        {
            for (var index = _notifications.Count - 1; index >= 0; index--)
            {
                items.Add(BuildNotificationItem(_notifications[index]));
            }
            items.Add(new Separator());
            items.Add(new MenuItem
            {
                Header = Localizer.Get(StringKey.NotificationsClear),
                Command = ClearNotificationsCommand
            });
        }
        NotificationMenuItems = items;
    }

    private static MenuItem BuildNotificationItem(NotificationViewModel notification)
    {
        var marker = new TextBlock
        {
            Text = "●",
            FontSize = 11,
            Foreground = notification.Marker,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0)
        };
        var text = new TextBlock
        {
            Text = notification.TimeText + "  " + notification.Text,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 440
        };
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            MaxWidth = 460
        };
        panel.Children.Add(marker);
        panel.Children.Add(text);
        return new MenuItem { Header = panel };
    }

    [RelayCommand]
    private void CloseDetails()
    {
        DetailsRow = null;
        HasDetails = false;
    }

    [RelayCommand(CanExecute = nameof(CanToggleCapture))]
    private void ToggleCapture()
    {
        DebugLog.Info("pcap: пункт меню записи выбран, запись идёт: " + _recorder.IsRecording);
        if (_recorder.IsRecording)
        {
            _recorder.Stop();
            ApplyFinalTraffic();
            _captureError = null;
            _recordingStoppedReason = null;
            _recordingGroupKey = null;
            _recordingInterface = null;
            _diskSpaceWarning = null;
        }
        else
        {
            _recorder.TruncatePackets = TruncationSetting.Current;
            _recordingStoppedReason = null;
            _recordingInterface = _selectedInterface;
            if (SelectedGroup is { } selected)
            {
                StartProcessRecording(selected.ProcessName, selected.Pid, _selectedInterface);
            }
            else
            {
                var path = _recorder.Start(SessionDirectory, DateTime.Now, _selectedInterface);
                if (path is null)
                {
                    var failure = _recorder.Error ?? "неизвестная ошибка";
                    _captureError = failure;
                    _recordingInterface = null;
                    DebugLog.Info("pcap: запись не началась: " + failure);
                    AddNotification(isError: true, Localizer.Format(StringKey.StatusRecordingFailed, failure));
                }
                else
                {
                    _captureError = null;
                }
            }
        }
        OnPropertyChanged(nameof(CaptureMenuHeader));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(RecordingFileLabel));
        UpdateStatus();
    }

    private void StartProcessRecording(string processName, int pid, string? deviceName)
    {
        var path = _recorder.StartForProcess(SessionDirectory, DateTime.Now, processName, pid, deviceName);
        if (path is not null)
        {
            _captureError = null;
            _recordingGroupKey = (processName, pid);
            UpdateProcessEndpoints();
        }
        else
        {
            var failure = _recorder.Error ?? "неизвестная ошибка";
            _captureError = failure;
            _recordingInterface = null;
            DebugLog.Info("pcap: запись программы не началась: " + failure);
            AddNotification(isError: true, Localizer.Format(StringKey.StatusRecordingFailed, failure));
        }
    }

    private void UpdateProcessEndpoints()
    {
        if (_recordingGroupKey is not { } key)
        {
            return;
        }
        _recorder.UpdateProcessEndpoints(_rows
            .Where(row => (row.ProcessName, row.Pid) == key)
            .Select(row => row.Record));
    }

    private void StopRecordingIf((string ProcessName, int Pid) key)
    {
        if (_recordingGroupKey != key || !_recorder.IsRecording)
        {
            return;
        }
        DebugLog.Info($"pcap: активных соединений программы больше нет, запись остановлена: {key.ProcessName} ({key.Pid})");
        _recorder.Stop();
        ApplyFinalTraffic();
        _recordingGroupKey = null;
        _recordingInterface = null;
        OnPropertyChanged(nameof(CaptureMenuHeader));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(RecordingFileLabel));
    }

    /// <summary>Запись дампа программы останавливается, когда у программы
    /// не осталось активных (незакрытых) строк.</summary>
    private void StopRecordingIfNoActiveRows()
    {
        if (_recordingGroupKey is not { } key)
        {
            return;
        }
        var hasActiveRows = _rows.Any(row => (row.ProcessName, row.Pid) == key && row.RemovedAt is null);
        if (!hasActiveRows)
        {
            StopRecordingIf(key);
        }
    }

    /// <summary>Останавливает запись по инициативе программы: причина
    /// показывается в строке состояния и пишется в debug.log.</summary>
    internal void StopRecording(string reason)
    {
        DebugLog.Info("pcap: запись остановлена: " + reason);
        _recorder.Stop();
        ApplyFinalTraffic();
        _recordingGroupKey = null;
        _recordingInterface = null;
        _recordingStoppedReason = reason;
        _diskSpaceWarning = null;
        AddNotification(isError: true, Localizer.Format(StringKey.StatusRecordingStopped, reason));
        OnPropertyChanged(nameof(CaptureMenuHeader));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(RecordingFileLabel));
        UpdateStatus();
    }

    internal static bool IsInterfaceGone(
        bool isRecording,
        string? recordingInterface,
        IReadOnlyList<(string Name, string? Description)> devices)
    {
        return isRecording
            && recordingInterface is not null
            && !devices.Any(device => device.Name == recordingInterface);
    }

    internal void StopRecordingIfInterfaceGone(IReadOnlyList<(string Name, string? Description)> devices)
    {
        if (IsInterfaceGone(_recorder.IsRecording, _recordingInterface, devices))
        {
            StopRecording(Localizer.Format(StringKey.ReasonInterfaceGone, _recordingInterface!));
        }
    }

    internal static string BuildInterfaceMenuItemHeader(string deviceName, bool isDown)
    {
        return isDown
            ? deviceName + " " + Localizer.Get(StringKey.InterfaceDownMarker)
            : deviceName;
    }

    internal static bool ShouldStopForInterfaceState(bool isRecording, string? recordingInterface, bool? interfaceIsDown)
    {
        return isRecording && recordingInterface is not null && interfaceIsDown == true;
    }

    internal void StopRecordingIfInterfaceDown(IReadOnlyDictionary<string, bool> interfaceStates)
    {
        bool? isDown = null;
        if (_recorder.IsRecording
            && _recordingInterface is not null
            && interfaceStates.TryGetValue(_recordingInterface, out var down))
        {
            isDown = down;
        }
        if (ShouldStopForInterfaceState(_recorder.IsRecording, _recordingInterface, isDown))
        {
            StopRecording(Localizer.Format(StringKey.ReasonInterfaceWentDown, _recordingInterface!));
        }
    }

    internal void UpdateInterfaceMenuData(
        IReadOnlyList<(string Name, string? Description)> devices,
        IReadOnlyDictionary<string, bool> states)
    {
        _interfaceDevices = devices;
        _interfaceStates = states;
        RebuildInterfaceMenu();
    }

    internal static bool ShouldStopForWriteError(bool isRecording, string? writeError)
    {
        return isRecording && writeError is not null;
    }

    private void CheckRecorderWriteError()
    {
        if (ShouldStopForWriteError(_recorder.IsRecording, _recorder.WriteError))
        {
            StopRecording(Localizer.Format(StringKey.ReasonWriteError, _recorder.WriteError!));
        }
    }

    private int _recordingInfoTick;

    /// <summary>Раз в секунду во время записи: статистика потерь libpcap,
    /// счётчики байт в строках таблицы, строка состояния с размером файла.</summary>
    private void RefreshRecordingInfo()
    {
        _recordingInfoTick++;
        if (_recordingInfoTick % 10 != 0 || !_recorder.IsRecording)
        {
            return;
        }
        _recorder.RefreshStatistics();
        ApplyTrafficToRows(_recorder.TrafficCounter.Snapshot());
        UpdateStatus();
    }

    /// <summary>Переносит счётчики байт записи в строки таблицы: строкам
    /// с известным локальным портом — точные значения, остальным — суммы
    /// по удалённому концу.</summary>
    private void ApplyTrafficToRows(TrafficSnapshot snapshot)
    {
        foreach (var row in _rows)
        {
            if (!row.Record.HasRemote)
            {
                continue;
            }
            var localPort = row.Record.LocalPort == 0
                || row.Record.LocalAddress.Equals(IPAddress.Any)
                || row.Record.LocalAddress.Equals(IPAddress.IPv6Any)
                ? (int?)null
                : row.Record.LocalPort;
            var traffic = snapshot.Lookup(row.Record.Type, row.Record.RemoteAddress, row.Record.RemotePort, localPort);
            if (traffic is { } amount)
            {
                row.SetTraffic(amount.Sent, amount.Received);
            }
        }
    }

    /// <summary>Итоговые счётчики байт при остановке записи: значения
    /// остаются в строках до конца сеанса.</summary>
    private void ApplyFinalTraffic()
    {
        ApplyTrafficToRows(_recorder.TrafficCounter.Snapshot());
    }

    private void UpdateDiskSpaceWarningIfNeeded()
    {
        _diskSpaceTick++;
        if (_diskSpaceTick % 100 != 0)
        {
            return;
        }
        UpdateDiskSpaceWarning();
    }

    internal void UpdateDiskSpaceWarning()
    {
        string? warning = null;
        if (_recorder.IsRecording)
        {
            var path = _recorder.OutputPath ?? SessionDirectory;
            var freeBytes = FreeSpaceBytesProvider is { } provider
                ? provider(path)
                : TryGetFreeSpace(path);
            warning = DiskSpaceWarning(freeBytes);
        }
        if (warning == _diskSpaceWarning)
        {
            return;
        }
        _diskSpaceWarning = warning;
        if (warning is not null)
        {
            AddNotification(isError: false, warning);
        }
        UpdateStatus();
    }

    internal static string? DiskSpaceWarning(long? freeBytes)
    {
        return freeBytes is < LowSpaceThresholdBytes
            ? Localizer.Format(StringKey.StatusLowDiskSpace, FileSize.Text(freeBytes.Value))
            : null;
    }

    internal static long? TryGetFreeSpace(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(root))
            {
                return null;
            }
            var drive = new DriveInfo(root);
            return drive.IsReady ? drive.TotalFreeSpace : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private async Task CheckFolderSizeAsync()
    {
        var directory = SessionDirectory;
        var size = await Task.Run(() => SumPeepnetFilesSize(directory));
        DebugLog.Info($"папка: журналы и дампы занимают {FileSize.Text(size)}");
        var warning = FolderSizeWarning(size);
        if (warning is null || _disposed)
        {
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            _folderSizeWarning = warning;
            AddNotification(isError: false, warning);
            UpdateStatus();
        });
    }

    internal static string? FolderSizeWarning(long size)
    {
        return size > LargeFolderThresholdBytes
            ? Localizer.Format(StringKey.StatusFolderLarge, FileSize.Text(size))
            : null;
    }

    /// <summary>Суммарный размер файлов Peepnet (журналы CSV и дампы .pcap)
    /// в папке, без вложенных папок. Папка может быть домашней — полный её
    /// пересчёт занял бы минуты, поэтому считаем только файлы программы.</summary>
    internal static long SumPeepnetFilesSize(string directory)
    {
        try
        {
            var dir = new DirectoryInfo(directory);
            if (!dir.Exists)
            {
                return 0;
            }
            long total = 0;
            foreach (var file in dir.EnumerateFiles())
            {
                var name = file.Name;
                if (!name.StartsWith("peepnet-", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (!name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
                    && !name.EndsWith(".pcap", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                total += file.Length;
            }
            return total;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private string? _captureError;
    private string? _folderPickerError;

    private bool CanToggleCapture() => IsSessionStarted;

    [RelayCommand]
    private Task ChooseSessionDirectory()
    {
        return PickSessionDirectoryAsync(firstRun: false);
    }

    private async Task PickSessionDirectoryAsync(bool firstRun)
    {
        _folderPickerError = null;
        string? picked = null;
        if (FolderPicker is not null)
        {
            try
            {
                picked = await FolderPicker();
            }
            catch (Exception ex)
            {
                _folderPickerError = ex.Message;
                DebugLog.Info("папка сеанса: диалог не открылся: " + DebugLog.Describe(ex));
                AddNotification(isError: true, Localizer.Format(StringKey.FolderPickerFailed, ex.Message));
            }
        }
        var applied = AppPaths.ApplySessionDirectory(picked);
        if (applied is null)
        {
            if (!firstRun)
            {
                UpdateStatus();
                return;
            }
            applied = AppPaths.ApplySessionDirectory(AppPaths.HomeDirectory)!;
            DebugLog.Info($"папка сеанса: выбор не сделан, запомнена домашняя папка {applied}");
        }
        if (!IsSessionStarted)
        {
            StartSession(applied);
        }
        else
        {
            SessionDirectory = applied;
            DebugLog.Info($"папка сеанса: выбрана {applied}; дамп — сразу, журнал — со следующего запуска");
            OnPropertyChanged(nameof(JournalMenuHeader));
        }
        _folderSizeWarning = null;
        _ = CheckFolderSizeAsync();
        UpdateStatus();
    }

    [RelayCommand]
    private void OpenHistory()
    {
        HistoryOpener?.Invoke();
    }

    [RelayCommand]
    private void OpenAbout()
    {
        AboutOpener?.Invoke();
    }

    /// <summary>Для тестов: подменить открывалку папок.</summary>
    internal Func<string, Task<bool>>? FolderOpener { get; set; }

    [RelayCommand]
    private async Task OpenLogFolderAsync()
    {
        await OpenFolderAsync(Path.GetDirectoryName(DebugLog.Path) ?? AppPaths.ConfigDirectory());
    }

    [RelayCommand]
    private async Task OpenJournalFolderAsync()
    {
        await OpenFolderAsync(SessionDirectory);
    }

    /// <summary>Открывает папку файловым менеджером пользователя стола;
    /// при неудаче — уведомление с путём, молчания нет.</summary>
    private async Task OpenFolderAsync(string directory)
    {
        Task<bool> Open(string folder)
        {
            var uri = new UriBuilder { Scheme = Uri.UriSchemeFile, Path = folder }.Uri;
            return DesktopLinkOpener.TryOpenAsync(uri);
        }
        var opener = FolderOpener ?? Open;
        bool opened;
        try
        {
            opened = await opener(directory);
        }
        catch (Exception ex)
        {
            DebugLog.Info("справка: открытие папки не удалось: " + DebugLog.Describe(ex));
            opened = false;
        }
        if (!opened)
        {
            AddNotification(isError: false, Localizer.Format(StringKey.NotificationFolderOpenFailed, directory));
        }
    }

    private bool _updatingGeoIp;
    private string? _geoIpStatus;

    [RelayCommand(CanExecute = nameof(CanUpdateGeoIp))]
    private async Task UpdateGeoIpAsync()
    {
        if (_updatingGeoIp)
        {
            return;
        }
        _updatingGeoIp = true;
        UpdateGeoIpCommand.NotifyCanExecuteChanged();
        _geoIpStatus = Localizer.Get(StringKey.GeoIpUpdating);
        UpdateStatus();
        try
        {
            var result = await _geoIpUpdater.UpdateAsync(Path.Combine(AppPaths.ConfigDirectory(), "geoip"));
            if (result.Success && AppPaths.TryLocateGeoIp(out var countryPath, out var asnPath))
            {
                _geoIp.Replace(new GeoIpDatabase(countryPath, asnPath));
                RefreshGeoColumns();
                _geoIpStatus = Localizer.Format(StringKey.GeoIpUpdated, result.BuiltAtUtc?.ToString("yyyy-MM-dd") ?? string.Empty);
            }
            else
            {
                _geoIpStatus = Localizer.Format(StringKey.GeoIpUpdateFailed, result.Error ?? string.Empty);
                AddNotification(isError: true, _geoIpStatus);
            }
        }
        catch (Exception ex)
        {
            _geoIpStatus = Localizer.Format(StringKey.GeoIpUpdateFailed, ex.Message);
            AddNotification(isError: true, _geoIpStatus);
            DebugLog.Info("geoip: сбой обновления: " + DebugLog.Describe(ex));
        }
        finally
        {
            _updatingGeoIp = false;
            UpdateGeoIpCommand.NotifyCanExecuteChanged();
            UpdateStatus();
        }
    }

    private bool CanUpdateGeoIp() => !_updatingGeoIp;

    private void RefreshGeoColumns()
    {
        foreach (var row in _rows)
        {
            if (row.Record.HasRemote)
            {
                row.SetGeoInfo(_geoIp.Find(row.Record.RemoteAddress));
            }
        }
    }

    [RelayCommand]
    private void SetAppLanguage(Language language)
    {
        if (Localizer.Language == language)
        {
            return;
        }
        Localizer.SetLanguage(language);
        Text = new StringsViewModel();
        foreach (var row in _rows)
        {
            row.RefreshLanguage();
        }
        foreach (var group in _groupIndex.Values)
        {
            group.RefreshLanguage();
        }
        UpdateStatus();
        OnPropertyChanged(nameof(JournalMenuHeader));
        OnPropertyChanged(nameof(LogMenuHeader));
        OnPropertyChanged(nameof(CaptureMenuHeader));
        OnPropertyChanged(nameof(FolderMenuHeader));
        OnPropertyChanged(nameof(GeoIpUpdateButtonText));
        OnPropertyChanged(nameof(IsLanguageRussian));
        OnPropertyChanged(nameof(IsLanguageEnglish));
        RebuildInterfaceMenu();
        RebuildNotificationMenu();
        OnPropertyChanged(nameof(NotificationsMenuHeader));
    }

    [RelayCommand]
    private void SetTheme(ThemeMode mode)
    {
        if (ThemeManager.Current == mode)
        {
            return;
        }
        ThemeManager.Set(mode);
        Text = new StringsViewModel();
        OnPropertyChanged(nameof(IsThemeAuto));
        OnPropertyChanged(nameof(IsThemeLight));
        OnPropertyChanged(nameof(IsThemeDark));
    }

    [RelayCommand]
    private void SetTruncation(string? mode)
    {
        var enabled = mode == "on";
        if (TruncationSetting.Current == enabled)
        {
            return;
        }
        TruncationSetting.Set(enabled);
        OnPropertyChanged(nameof(IsTruncationOn));
        OnPropertyChanged(nameof(IsTruncationOff));
    }

    [RelayCommand]
    private void ToggleHideLocalDns()
    {
        var enabled = !LocalDnsSetting.Current;
        LocalDnsSetting.Set(enabled);
        OnPropertyChanged(nameof(IsHideLocalDns));
        if (enabled)
        {
            HideLocalDnsRows();
        }
        DebugLog.Info("локальные DNS-запросы: " + (enabled ? "скрыты" : "показываются"));
    }

    private void HideLocalDnsRows()
    {
        for (var index = _rows.Count - 1; index >= 0; index--)
        {
            var row = _rows[index];
            if (ShouldHideRecord(row.Record))
            {
                RemoveRow(row);
            }
        }
        UpdateStatus();
    }

    /// <summary>Свои DNS-запросы скрыты всегда; прочие локальные — по настройке.
    /// Строки системного резолвера (systemd-resolve) — служебный трафик
    /// пересылки чужих запросов, не несут информации и убираются всегда.</summary>
    internal bool ShouldHideRecord(ConnectionRecord record)
    {
        if (record.ProcessName == "systemd-resolve")
        {
            return true;
        }
        if (LocalDnsFilter.IsOwnDns(record, _ownPid))
        {
            return true;
        }
        return LocalDnsSetting.Current && LocalDnsFilter.IsLocalDns(record);
    }

    /// <summary>Процесс контейнера Docker: строка сворачивается в группу
    /// контейнера, конкретика «PID: имя» уходит в журнал и панель сведений.
    /// Контейнер виден по cgroup процесса, имя — через Docker API,
    /// без имени — короткий идентификатор.</summary>
    internal ConnectionRecord TransformRecord(ConnectionRecord record)
    {
        if (record.Pid <= 0 || record.InnerProcess is not null)
        {
            return record;
        }
        var id = _containerCgroups.GetContainerId(record.Pid);
        if (id is null)
        {
            return record;
        }
        var label = _dockerIdNames.TryGetValue(id, out var name)
            ? "Docker: " + name
            : "Docker: " + id[..12];
        var inner = record.Pid + ": " + record.ProcessName;
        RememberInnerProcess(label, record, inner);
        return record with
        {
            ProcessName = label,
            Pid = 0,
            ProcessPath = string.Empty,
            InnerProcess = inner
        };
    }

    private void RememberInnerProcess(string label, ConnectionRecord record, string inner)
    {
        var remote = NormalizeAddress(record.RemoteAddress);
        lock (_innerGate)
        {
            var now = DateTime.Now;
            if (!_innerProcesses.TryGetValue(label, out var hits))
            {
                hits = new List<ContainerInnerHit>();
                _innerProcesses[label] = hits;
            }
            hits.RemoveAll(hit => hit.Matches(record.Type, remote, record.RemotePort, inner) || now - hit.At >= InnerProcessLifetime);
            hits.Add(new ContainerInnerHit(inner, record.Type, remote, record.RemotePort, now));
        }
    }

    private IReadOnlyList<string> GetContainerInnerProcesses(ConnectionRowViewModel row)
    {
        var result = new List<string>();
        if (!row.ProcessName.StartsWith("Docker: ", StringComparison.Ordinal))
        {
            return result;
        }
        var remote = NormalizeAddress(row.Record.RemoteAddress);
        lock (_innerGate)
        {
            var now = DateTime.Now;
            foreach (var hit in _innerProcesses.GetValueOrDefault(row.ProcessName) ?? Enumerable.Empty<ContainerInnerHit>())
            {
                if (now - hit.At < InnerProcessLifetime
                    && hit.Matches(row.Record.Type, remote, row.Record.RemotePort, null)
                    && !result.Contains(hit.Process))
                {
                    result.Add(hit.Process);
                }
            }
        }
        return result;
    }

    private static string NormalizeAddress(IPAddress address)
    {
        return AddressNormalize.WithoutMapping(address).ToString();
    }

    private sealed record ContainerInnerHit(string Process, ConnectionType Type, string RemoteAddress, int Port, DateTime At)
    {
        public bool Matches(ConnectionType type, string remoteAddress, int port, string? process)
        {
            return Type == type
                && RemoteAddress == remoteAddress
                && Port == port
                && (process is null || Process == process);
        }
    }

    private int _interfaceDataTick;

    private async Task RefreshInterfaceDataIfNeededAsync()
    {
        _interfaceDataTick++;
        if (_interfaceDataTick % 100 != 0)
        {
            return;
        }
        await RefreshInterfaceDataAsync();
    }

    private async Task RefreshInterfaceDataAsync()
    {
        if (_hasInjectedResolver)
        {
            return;
        }
        if (_interfaceRefreshing)
        {
            return;
        }
        _interfaceRefreshing = true;
        try
        {
            var snapshot = await Task.Run(InterfaceSnapshotReader.ReadAll);
            var previousNames = string.Join(";", _resolver.InterfaceNames());
            _resolver.Update(snapshot);
            _containerFlowSource.UpdateInterfaces(snapshot);
            var containers = await _dockerNames.ReadContainersAsync();
            _containerFlowSource.UpdateNames(containers.ByAddress);
            _dockerIdNames = containers.ById;
            await LogContainerStateAsync();
            var devices = await Task.Run(CaptureDevices.List);
            var states = await Task.Run(() => InterfaceStatesProvider?.Invoke() ?? InterfaceStateReader.ReadAll());
            var menuSignature = string.Join(";", devices.Select(device =>
                device.Name + (states.TryGetValue(device.Name, out var down) && down ? ":down" : string.Empty)));
            var menuChanged = menuSignature != _interfaceMenuSignature;
            _interfaceDevices = devices;
            _interfaceStates = states;
            _interfaceMenuSignature = menuSignature;
            StopRecordingIfInterfaceGone(devices);
            StopRecordingIfInterfaceDown(states);
            if (menuChanged)
            {
                RebuildInterfaceMenu();
            }
            var currentNames = string.Join(";", _resolver.InterfaceNames());
            if (currentNames != previousNames)
            {
                DebugLog.Info($"интерфейсы (снимок): {currentNames}");
                Refilter();
                UpdateStatus();
            }
        }
        finally
        {
            _interfaceRefreshing = false;
        }
    }

    private string? _lastContainerState;

    /// <summary>
    /// Логирует состояние таблицы conntrack: первая запись — при запуске,
    /// далее — только при изменении. Проверка может занять до двух секунд,
    /// поэтому выполняется в фоне.
    /// </summary>
    private async Task LogContainerStateAsync()
    {
        var state = await Task.Run(DescribeContainerState);
        if (state == _lastContainerState)
        {
            return;
        }
        _lastContainerState = state;
        DebugLog.Info("контейнеры: " + state);
        if (!_containerUnavailableNotified && _containerFlowSource.Transport == ConntrackTransport.None)
        {
            _containerUnavailableNotified = true;
            AddNotification(
                isError: false,
                Localizer.Format(StringKey.NotificationContainersUnavailable, _containerFlowSource.UnavailabilityReason ?? string.Empty));
        }
    }

    private string DescribeContainerState()
    {
        var transportText = _containerFlowSource.Transport switch
        {
            ConntrackTransport.Netlink => "таблица conntrack читается через netlink",
            ConntrackTransport.ProcFile => "таблица conntrack читается из файла /proc/net/nf_conntrack",
            _ => "таблица conntrack недоступна — " + (_containerFlowSource.UnavailabilityReason ?? "причина неизвестна")
        };
        return transportText + ", Docker API " + (_dockerNames.IsAvailable ? "доступен" : "недоступен");
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        await RefreshInterfaceDataIfNeededAsync();
        CheckRecorderWriteError();
        RefreshRecordingInfo();
        UpdateDiskSpaceWarningIfNeeded();
        var monitor = _monitor;
        if (_polling || monitor is null)
        {
            return;
        }
        _polling = true;
        try
        {
            var events = await Task.Run(monitor.Poll);
            LogJournalError(monitor);
            ApplyEvents(events);
            UpdateProcessEndpoints();
            LogDnsSummary();
            SaveDnsCacheTick();
        }
        finally
        {
            _polling = false;
        }
    }

    private Exception? _journalErrorLogged;

    private void LogJournalError(ConnectionMonitor monitor)
    {
        if (monitor.JournalError is { } error && !ReferenceEquals(error, _journalErrorLogged))
        {
            _journalErrorLogged = error;
            DebugLog.Info("журнал: не удалось записать строку: " + DebugLog.Describe(error));
            AddNotification(isError: true, Localizer.Format(StringKey.NotificationJournalWriteFailed, error.Message));
        }
    }

    private int _dnsLogTick;
    private int _dnsSaveTick;

    private void LogDnsSummary()
    {
        if (_sniffer is null)
        {
            return;
        }
        _dnsLogTick++;
        if (_dnsLogTick % 300 != 0)
        {
            return;
        }
        DebugLog.Info($"DNS: доменов в кэше: {_sniffedCache.Count}, "
            + $"пакетов: {_sniffer.PacketsSeen}, ответов: {_sniffer.AnswersSeen}");
    }

    private void SaveDnsCacheTick()
    {
        _dnsSaveTick++;
        if (_dnsSaveTick % 100 != 0)
        {
            return;
        }
        SaveDnsCache();
    }

    private void SaveDnsCache()
    {
        if (DnsCacheFile.Save(AppPaths.DnsCachePath, _sniffedCache.SnapshotWithSources(), DateTime.Now))
        {
            return;
        }
        DebugLog.Info("dns-кэш: не удалось сохранить файл " + AppPaths.DnsCachePath);
    }

    private void ApplyEvents(IReadOnlyList<ConnectionEvent> events)
    {
        ApplyEvents(events, DateTime.Now);
    }

    internal void ApplyEvents(IReadOnlyList<ConnectionEvent> events, DateTime now)
    {
        foreach (var journalEvent in events)
        {
            if (journalEvent.Change == ConnectionChange.Appeared)
            {
                AddRow(journalEvent.Connection, now);
            }
            else
            {
                MarkRemoved(journalEvent.Connection.Inode, now);
            }
        }
        PruneRemoved(now);
        RefreshHighlights(now);
        StopRecordingIfNoActiveRows();
        FillDomains();
        UpdateStatus();
    }

    internal void AddRow(ConnectionRecord record, DateTime seenAt)
    {
        var row = new ConnectionRowViewModel(record, seenAt);
        if (record.HasRemote)
        {
            row.SetGeoInfo(_geoIp.Find(record.RemoteAddress));
        }
        _rows.Add(row);
        if (IsVisibleInCurrentView(row))
        {
            AddToGroup(row);
        }
        ResolvePtrName(row);
    }

    private void AddToGroup(ConnectionRowViewModel row)
    {
        var key = (row.ProcessName, row.Pid);
        if (!_groupIndex.TryGetValue(key, out var group))
        {
            group = new ProcessGroupViewModel(row.ProcessName, row.Pid)
            {
                Owner = this
            };
            _groupIndex[key] = group;
        }
        if (!Groups.Contains(group))
        {
            InsertGroupSorted(group);
        }
        group.AddRow(row);
    }

    private void InsertGroupSorted(ProcessGroupViewModel group)
    {
        var index = 0;
        while (index < Groups.Count && CompareGroups(Groups[index], group) < 0)
        {
            index++;
        }
        Groups.Insert(index, group);
    }

    private static int CompareGroups(ProcessGroupViewModel left, ProcessGroupViewModel right)
    {
        var byName = string.Compare(left.ProcessName, right.ProcessName, StringComparison.OrdinalIgnoreCase);
        return byName != 0 ? byName : left.Pid.CompareTo(right.Pid);
    }

    private void RemoveRow(ConnectionRowViewModel row)
    {
        if (Equals(DetailsRow, row))
        {
            CloseDetails();
        }
        _rows.Remove(row);
        var key = (row.ProcessName, row.Pid);
        if (_groupIndex.TryGetValue(key, out var group))
        {
            group.RemoveRow(row);
            if (group.Rows.Count == 0)
            {
                if (Equals(SelectedGroup, group))
                {
                    SelectedGroup = null;
                }
                Groups.Remove(group);
                _groupIndex.Remove(key);
                StopRecordingIf(key);
            }
        }
    }

    private readonly HashSet<IPAddress> _ptrLoggedAddresses = new();

    private void ResolvePtrName(ConnectionRowViewModel row)
    {
        if (!row.Record.HasRemote)
        {
            return;
        }
        var address = row.Record.RemoteAddress;
        _domainCache.Resolve(address).ContinueWith(task =>
        {
            var host = task.IsFaulted ? null : task.Result;
            LogPtrAnswer(address, host);
            if (host is null || _disposed)
            {
                return;
            }
            Dispatcher.UIThread.Post(() =>
            {
                row.SetPtrName(host);
                row.SetPtrDomainIfEmpty(host);
            });
        });
    }

    private void LogPtrAnswer(IPAddress address, string? host)
    {
        lock (_ptrLoggedAddresses)
        {
            if (!_ptrLoggedAddresses.Add(address))
            {
                return;
            }
        }
        DebugLog.Info("ptr: " + address + " → " + (host is null ? "(нет записи)" : host));
    }

    private void FillDomains()
    {
        foreach (var row in _rows)
        {
            if (!row.Record.HasRemote)
            {
                continue;
            }
            if (row.DomainFromSni)
            {
                FillAlsoKnownAs(row);
                continue;
            }
            var address = row.Record.RemoteAddress;
            var sni = _sniffedCache.TryGetSni(address);
            if (sni is not null)
            {
                row.SetSniDomain(sni);
                if (_domainLogCount < 20)
                {
                    _domainLogCount++;
                    DebugLog.Info($"sni-домен: {address} → {sni}");
                }
            }
            else
            {
                var domain = _sniffedCache.TryGetDns(address);
                if (domain is not null && (!row.HasDomain || row.DomainFromPtr))
                {
                    row.SetDomain(domain);
                    if (_domainLogCount < 20)
                    {
                        _domainLogCount++;
                        DebugLog.Info($"домен: {address} → {domain}");
                    }
                }
            }
            FillAlsoKnownAs(row);
        }
    }

    private void FillAlsoKnownAs(ConnectionRowViewModel row)
    {
        var names = _sniffedCache.TryGetAll(row.Record.RemoteAddress);
        if (names.Count > 1)
        {
            row.SetAlsoKnownAs(names);
        }
        else if (row.HasAlsoKnownAs)
        {
            row.SetAlsoKnownAs(Array.Empty<string>());
        }
    }

    private int _domainLogCount;

    private void MarkRemoved(long inode, DateTime at)
    {
        var row = _rows.FirstOrDefault(candidate => candidate.Record.Inode == inode);
        if (row is null)
        {
            return;
        }
        row.MarkRemoved(at);
        if (_groupIndex.TryGetValue((row.ProcessName, row.Pid), out var group))
        {
            group.RefreshCounters();
        }
    }

    private void PruneRemoved(DateTime now)
    {
        for (var index = _rows.Count - 1; index >= 0; index--)
        {
            var row = _rows[index];
            if (row.RemovedAt is not { } removed || now - removed < ClosedRowLifetime)
            {
                continue;
            }
            RemoveRow(row);
        }
    }

    private void RefreshHighlights(DateTime now)
    {
        foreach (var row in _rows)
        {
            row.RefreshHighlight(now);
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        Refilter();
    }

    private void Refilter()
    {
        Groups.Clear();
        foreach (var group in _groupIndex.Values)
        {
            group.ClearRows();
        }
        foreach (var row in _rows.Where(IsVisibleInCurrentView))
        {
            AddToGroup(row);
        }
        UpdateStatus();
    }

    private bool IsVisibleInCurrentView(ConnectionRowViewModel row)
    {
        return MatchesSearch(row) && MatchesView(row);
    }

    private bool MatchesView(ConnectionRowViewModel row)
    {
        return _selectedInterface is null || _resolver.Resolve(row.Record) == _selectedInterface;
    }

    private bool MatchesSearch(ConnectionRowViewModel row)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }
        var search = SearchText.Trim();
        return row.ProcessName.Contains(search, StringComparison.OrdinalIgnoreCase)
            || row.RemoteAddressText.Contains(search, StringComparison.OrdinalIgnoreCase)
            || row.DomainText.Contains(search, StringComparison.OrdinalIgnoreCase)
            || row.CountryText.Contains(search, StringComparison.OrdinalIgnoreCase)
            || row.OrganizationText.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateStatus()
    {
        var visibleCount = Groups.Sum(group => group.Rows.Count);
        var closedCount = Groups.Sum(group => group.Rows.Count(row => row.IsRemoved));
        var text = Localizer.Format(StringKey.StatusClosedConnections, visibleCount, closedCount);
        if (_sniffer is { IsRunning: true })
        {
            text += " · " + Localizer.Format(StringKey.StatusDnsCount, _sniffedCache.Count);
        }
        else if (_sniffer is { IsRunning: false })
        {
            text += " · " + Localizer.Get(StringKey.StatusDnsUnavailable);
        }
        var interfaceShown = _recorder.IsRecording ? _recordingInterface : _selectedInterface;
        if (interfaceShown is { } interfaceName)
        {
            text += " · " + Localizer.Format(StringKey.StatusInterface, interfaceName);
        }
        if (_recorder.IsRecording)
        {
            var sizeText = _recorder.FileSizeText ?? "0 КБ";
            text += _recorder.ProcessName is { } processName
                ? " · " + Localizer.Format(StringKey.StatusRecordingProcess, processName, _recorder.ProcessPid ?? 0, sizeText)
                : " · " + Localizer.Format(StringKey.StatusRecording, sizeText);
            text += " · " + Localizer.Format(StringKey.StatusRecordingDropped, _recorder.DroppedPackets);
            if (_diskSpaceWarning is { } diskWarning)
            {
                text += " · " + diskWarning;
            }
        }
        else if (_recordingStoppedReason is { } stoppedReason)
        {
            text += " · " + Localizer.Format(StringKey.StatusRecordingStopped, stoppedReason);
        }
        else if (_captureError is { } captureError)
        {
            text += " · " + Localizer.Format(StringKey.StatusRecordingFailed, captureError);
        }
        if (_monitor is not null
            && !AppPaths.SameDirectory(SessionDirectory, Path.GetDirectoryName(_monitor.JournalPath)))
        {
            text += " · " + Localizer.Get(StringKey.FolderJournalPending);
        }
        if (_folderSizeWarning is { } folderWarning)
        {
            text += " · " + folderWarning;
        }
        if (_folderPickerError is { } folderPickerError)
        {
            text += " · " + Localizer.Format(StringKey.FolderPickerFailed, folderPickerError);
        }
        if (_geoIpStatus is { } geoIpStatus)
        {
            text += " · " + geoIpStatus;
        }
        StatusText = text;
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _timer.Stop();
        SaveDnsCache();
        _monitor?.Dispose();
        _sniffer?.Dispose();
        _recorder.Dispose();
        _dockerNames.Dispose();
        _flowPump.Dispose();
        _ebpfPump.Dispose();
        _geoIp.Dispose();
    }
}
