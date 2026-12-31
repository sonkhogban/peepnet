using System.Net;
using Peepnet.Core;

namespace Peepnet.App.ViewModels;

public partial class ConnectionRowViewModel : ViewModelBase
{
    private static readonly TimeSpan HighlightTime = TimeSpan.FromSeconds(3);

    private bool _isNew = true;
    private bool _isRemoved;
    private bool _isClosedRecent;

    public ConnectionRowViewModel(ConnectionRecord record, DateTime firstSeen)
    {
        Record = record;
        FirstSeen = firstSeen;
    }

    public ConnectionRecord Record { get; }

    public DateTime FirstSeen { get; }

    public DateTime? RemovedAt { get; private set; }

    public bool IsNew
    {
        get => _isNew;
        private set => SetProperty(ref _isNew, value);
    }

    /// <summary>Строка закрыта: серый фон и состояние «закрыто».</summary>
    public bool IsRemoved
    {
        get => _isRemoved;
        private set => SetProperty(ref _isRemoved, value);
    }

    /// <summary>Закрыта недавно: красная вспышка первых трёх секунд.</summary>
    public bool IsClosedRecent
    {
        get => _isClosedRecent;
        private set => SetProperty(ref _isClosedRecent, value);
    }

    public string ProcessName => Record.ProcessName;

    public int Pid => Record.Pid;

    /// <summary>Строки группы контейнера свёрнуты из многих процессов:
    /// один PID невозможен, прочерк вместо вводящего в заблуждение 0.</summary>
    public string PidText => Record.Pid > 0 ? Record.Pid.ToString() : "—";

    public string Local => Record.Type == ConnectionType.Icmp
        ? Record.LocalAddress.ToString()
        : Record.LocalAddress.Equals(IPAddress.Any) && Record.LocalPort == 0
            ? "—"
            : $"{Record.LocalAddress}:{Record.LocalPort}";

    public string RemoteAddressText => Record.HasRemote ? Record.RemoteAddress.ToString() : "—";

    public string RemotePortText => Record.Type == ConnectionType.Icmp || !Record.HasRemote
        ? "—"
        : Record.RemotePort.ToString();

    public string RemoteFull => Record.Type == ConnectionType.Icmp
        ? RemoteAddressText
        : Record.HasRemote ? $"{Record.RemoteAddress}:{Record.RemotePort}" : "—";

    private string _domainText = "—";

    public string DomainText
    {
        get => _domainText;
        private set => SetProperty(ref _domainText, value);
    }

    /// <summary>Домен колонки «Домен» с источником: «example.org (SNI)».</summary>
    public string DomainWithSourceText => HasDomain
        ? DomainText + " ("
            + (DomainFromSni ? DomainSource.Sni : DomainFromPtr ? DomainSource.Ptr : DomainSource.Dns)
            + ")"
        : "—";

    private string _alsoKnownAsText = string.Empty;

    /// <summary>Другие имена того же адреса (общие адреса CDN), через запятую.</summary>
    public string AlsoKnownAsText
    {
        get => _alsoKnownAsText;
        private set => SetProperty(ref _alsoKnownAsText, value);
    }

    public bool HasAlsoKnownAs => AlsoKnownAsText.Length > 0;

    private string _ptrText = "—";

    public string PtrText
    {
        get => _ptrText;
        private set => SetProperty(ref _ptrText, value);
    }

    private string _containerInnerProcessesText = string.Empty;

    /// <summary>Процессы внутри контейнера для этой строки: «15214: wget», через перевод строки.</summary>
    public string ContainerInnerProcessesText
    {
        get => _containerInnerProcessesText;
        private set => SetProperty(ref _containerInnerProcessesText, value);
    }

    public bool HasContainerInnerProcesses => ContainerInnerProcessesText.Length > 0;

    public void SetContainerInnerProcesses(IReadOnlyList<string> processes)
    {
        var text = string.Join("\n", processes);
        if (ContainerInnerProcessesText == text)
        {
            return;
        }
        ContainerInnerProcessesText = text;
        OnPropertyChanged(nameof(HasContainerInnerProcesses));
    }

    public string TypeText => Record.Type switch
    {
        ConnectionType.Tcp => "TCP",
        ConnectionType.Udp => "UDP",
        ConnectionType.Icmp => "ICMP",
        _ => "—"
    };

    public string StateText => IsRemoved ? Localizer.Get(StringKey.StateClosed) : Localizer.StateOf(Record.State);

    public string FirstSeenText => FirstSeen.ToString("yyyy-MM-dd HH:mm:ss");

    public string ClosedAtText => RemovedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? "—";

    private long _sentBytes;
    private long _receivedBytes;
    private bool _hasTraffic;

    /// <summary>Счётчики байт записи дампа: наполняются только во время
    /// записи, после остановки остаются до конца сеанса.</summary>
    public void SetTraffic(long sent, long received)
    {
        if (_sentBytes == sent && _receivedBytes == received)
        {
            return;
        }
        _sentBytes = sent;
        _receivedBytes = received;
        _hasTraffic = true;
        OnPropertyChanged(nameof(TrafficText));
        OnPropertyChanged(nameof(SentBytesText));
        OnPropertyChanged(nameof(ReceivedBytesText));
    }

    public bool HasTraffic => _hasTraffic;

    /// <summary>Колонка «Объём»: отправлено и получено байт по записи.</summary>
    public string TrafficText => _hasTraffic
        ? "↑ " + FileSize.Text(_sentBytes) + " · ↓ " + FileSize.Text(_receivedBytes)
        : "—";

    public string SentBytesText => _hasTraffic ? FileSize.Text(_sentBytes) : "—";

    public string ReceivedBytesText => _hasTraffic ? FileSize.Text(_receivedBytes) : "—";

    public void MarkRemoved(DateTime at)
    {
        RemovedAt = at;
        IsRemoved = true;
        IsNew = false;
        IsClosedRecent = true;
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(ClosedAtText));
    }

    public void SetDomain(string host)
    {
        DomainText = host;
        HasDomain = true;
        DomainFromPtr = false;
        DomainFromSni = false;
        OnPropertyChanged(nameof(DomainWithSourceText));
    }

    /// <summary>
    /// Точное имя из TLS-рукопожатия. DNS-ответ и PTR его больше не
    /// перезаписывают: имя назвал сам сервер рукопожатия.
    /// </summary>
    public void SetSniDomain(string host)
    {
        DomainText = host;
        HasDomain = true;
        DomainFromPtr = false;
        DomainFromSni = true;
        OnPropertyChanged(nameof(DomainWithSourceText));
    }

    /// <summary>
    /// Заполняет колонку «Домен» обратным DNS-именем, только если настоящего
    /// домена из сниффера DNS ещё нет. Настоящий домен позже перезапишет PTR.
    /// </summary>
    public void SetPtrDomainIfEmpty(string host)
    {
        if (HasDomain)
        {
            return;
        }
        DomainText = host;
        HasDomain = true;
        DomainFromPtr = true;
        OnPropertyChanged(nameof(DomainWithSourceText));
    }

    /// <summary>Другие имена того же адреса; показанный домен исключается.</summary>
    public void SetAlsoKnownAs(IReadOnlyList<string> names)
    {
        AlsoKnownAsText = string.Join(", ",
            names.Where(name => !name.Equals(DomainText, StringComparison.Ordinal)));
    }

    public void SetPtrName(string host)
    {
        PtrText = host;
    }

    private GeoIpInfo? _geoInfo;

    public void SetGeoInfo(GeoIpInfo? info)
    {
        _geoInfo = info;
        OnPropertyChanged(nameof(CountryText));
        OnPropertyChanged(nameof(OrganizationText));
    }

    public string CountryText => _geoInfo is null
        ? "—"
        : _geoInfo.CountryName(Localizer.Language == Language.Russian);

    public string OrganizationText => _geoInfo?.Organization ?? "—";

    public bool HasDomain { get; private set; }

    public bool DomainFromPtr { get; private set; }

    /// <summary>Домен из TLS-рукопожатия: точное имя соединения.</summary>
    public bool DomainFromSni { get; private set; }

    public void RefreshLanguage()
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(CountryText));
    }

    public void RefreshHighlight(DateTime now)
    {
        IsNew = RemovedAt is null && now - FirstSeen < HighlightTime;
        IsClosedRecent = RemovedAt is { } closed && now - closed < HighlightTime;
    }
}
