using System.Globalization;

namespace Peepnet.App;

public enum Language
{
    Russian,
    English
}

public enum StringKey
{
    SearchLabel,
    SearchWatermark,
    MenuActions,
    MenuSettings,
    MenuHistory,
    MenuTheme,
    ThemeModeAuto,
    ThemeModeLight,
    ThemeModeDark,
    MenuLanguage,
    LanguageRussian,
    LanguageEnglish,
    MenuFolder,
    MenuUpdateBase,
    MenuInterface,
    InterfaceAll,
    StatusInterface,
    CaptureInterface,
    CaptureInterfaceOnly,
    CaptureProcess,
    ColumnProcess,
    ColumnPid,
    ColumnLocal,
    ColumnRemote,
    ColumnDomain,
    ColumnPort,
    ColumnType,
    ColumnState,
    StatusConnections,
    StatusClosedConnections,
    MenuLogPath,
    MenuJournalPath,
    NotificationFolderOpenFailed,
    ColumnContainerProcess,
    DetailsTitle,
    DetailsClose,
    DetailsProcess,
    DetailsPath,
    DetailsPid,
    DetailsType,
    DetailsState,
    DetailsLocal,
    DetailsRemote,
    DetailsDomain,
    DetailsAlsoKnown,
    DetailsPtr,
    DetailsFirstSeen,
    DetailsClosedAt,
    StateEstablished,
    StateListen,
    StateSynSent,
    StateSynRecv,
    StateClosing,
    StateTimeWait,
    StateClosed,
    StateNone,
    CsvHeader,
    RootRequiredTitle,
    RootRequiredMessage,
    RootRequiredOk,
    StatusDnsUnavailable,
    StatusDnsCount,
    StatusRecording,
    StatusRecordingFailed,
    StatusRecordingDropped,
    ColumnTraffic,
    DetailsSentBytes,
    DetailsReceivedBytes,
    GroupConnections,
    GroupClosedConnections,
    StatusRecordingProcess,
    CaptureStart,
    CaptureStop,
    FolderPickerTitle,
    FolderJournalPending,
    FolderPickerFailed,
    HistoryOpen,
    HistoryTitle,
    HistoryFolder,
    HistoryJournalLine,
    HistoryEmpty,
    HistoryLoading,
    HistoryNoSelection,
    HistoryRefresh,
    HistoryLoadFailed,
    HistoryReadFailed,
    ColumnTime,
    ColumnAddress,
    ColumnDomainSource,
    ColumnCountry,
    ColumnOrganization,
    DetailsCountry,
    DetailsOrganization,
    GeoIpUpdateButton,
    GeoIpUpdating,
    GeoIpUpdated,
    GeoIpUpdateFailed,
    MenuHelp,
    HelpAbout,
    AboutTitle,
    AboutVersion,
    AboutLicense,
    AboutLicenseLink,
    AboutRepoLink,
    AboutWikiLink,
    AboutComponents,
    AboutClose,
    AboutLinkFailedTitle,
    AboutLinkFailedText,
    AboutLinkCopy,
    LinkCopied,
    MenuTruncation,
    TruncationOn,
    TruncationOff,
    MenuHideLocalDns,
    DetailsContainerInner,
    StatusRecordingStopped,
    ReasonInterfaceGone,
    ReasonInterfaceWentDown,
    InterfaceDownMarker,
    ReasonWriteError,
    StatusLowDiskSpace,
    StatusFolderLarge,
    MenuNotifications,
    MenuNotificationsCount,
    NotificationsEmpty,
    NotificationsClear,
    NotificationJournalWriteFailed,
    NotificationContainersUnavailable,
    ReasonInterfaceNotFound,
    ReasonInterfaceOpenFailed,
    ReasonInterfaceDown,
    ReasonNoCaptureDevices
}

public static class Localizer
{
    private static readonly Dictionary<StringKey, string> Russian = new()
    {
        [StringKey.SearchLabel] = "Поиск:",
        [StringKey.SearchWatermark] = "Программа, адрес или домен",
        [StringKey.MenuActions] = "Действия",
        [StringKey.MenuSettings] = "Настройки",
        [StringKey.MenuHistory] = "История",
        [StringKey.MenuTheme] = "Тема",
        [StringKey.ThemeModeAuto] = "Авто",
        [StringKey.ThemeModeLight] = "Светлая",
        [StringKey.ThemeModeDark] = "Тёмная",
        [StringKey.MenuLanguage] = "Язык",
        [StringKey.LanguageRussian] = "Русский",
        [StringKey.LanguageEnglish] = "English",
        [StringKey.MenuFolder] = "Папка журнала и дампов: {0}",
        [StringKey.MenuUpdateBase] = "Обновить базу",
        [StringKey.MenuInterface] = "Сетевой интерфейс",
        [StringKey.InterfaceAll] = "Все",
        [StringKey.StatusInterface] = "интерфейс: {0}",
        [StringKey.CaptureInterface] = "Запись трафика: {0} ({1})",
        [StringKey.CaptureInterfaceOnly] = "Запись трафика ({0})",
        [StringKey.CaptureProcess] = "Запись трафика: {0}",
        [StringKey.ColumnProcess] = "Программа",
        [StringKey.ColumnPid] = "PID",
        [StringKey.ColumnLocal] = "Локальный адрес",
        [StringKey.ColumnRemote] = "Удалённый IP",
        [StringKey.ColumnDomain] = "Домен",
        [StringKey.ColumnPort] = "Порт",
        [StringKey.ColumnType] = "Тип",
        [StringKey.ColumnState] = "Состояние",
        [StringKey.StatusConnections] = "Соединений: {0}",
        [StringKey.StatusClosedConnections] = "Соединений: {0}, закрытых: {1}",
        [StringKey.MenuJournalPath] = "Журнал: {0}",
        [StringKey.DetailsTitle] = "Сведения о соединении",
        [StringKey.DetailsClose] = "Закрыть",
        [StringKey.DetailsProcess] = "Программа:",
        [StringKey.DetailsPath] = "Путь программы:",
        [StringKey.DetailsPid] = "PID:",
        [StringKey.DetailsType] = "Тип:",
        [StringKey.DetailsState] = "Состояние:",
        [StringKey.DetailsLocal] = "Локальный адрес:",
        [StringKey.DetailsRemote] = "Удалённый адрес:",
        [StringKey.DetailsCountry] = "Страна:",
        [StringKey.DetailsOrganization] = "Организация:",
        [StringKey.DetailsDomain] = "Домен:",
        [StringKey.DetailsAlsoKnown] = "Также известен:",
        [StringKey.DetailsPtr] = "Обратный DNS (PTR):",
        [StringKey.DetailsFirstSeen] = "Первое появление:",
        [StringKey.DetailsClosedAt] = "Время закрытия:",
        [StringKey.StateEstablished] = "установлено",
        [StringKey.StateListen] = "слушает",
        [StringKey.StateSynSent] = "подключается",
        [StringKey.StateSynRecv] = "входящее подключение",
        [StringKey.StateClosing] = "закрывается",
        [StringKey.StateTimeWait] = "закрыто (пауза)",
        [StringKey.StateClosed] = "закрыто",
        [StringKey.StateNone] = "—",
        [StringKey.CsvHeader] = "Имя процесса,PID,Дата и время,Тип,IP-адрес,Домен,Источник домена,Страна,Организация,Процесс в контейнере",
        [StringKey.RootRequiredTitle] = "Peepnet — нужны права администратора",
        [StringKey.RootRequiredMessage] = "Программе нужны права администратора, чтобы видеть соединения всех программ и их домены.\n\nЗапустите в терминале:",
        [StringKey.RootRequiredOk] = "Понятно",
        [StringKey.StatusDnsUnavailable] = "DNS-наблюдение недоступно",
        [StringKey.StatusDnsCount] = "DNS: {0}",
        [StringKey.StatusRecording] = "Запись pcap: {0}",
        [StringKey.StatusRecordingFailed] = "Запись pcap не началась: {0}",
        [StringKey.StatusRecordingDropped] = "потеряно пакетов: {0}",
        [StringKey.ColumnTraffic] = "Объём",
        [StringKey.DetailsSentBytes] = "Отправлено:",
        [StringKey.DetailsReceivedBytes] = "Получено:",
        [StringKey.MenuLogPath] = "Лог: {0}",
        [StringKey.NotificationFolderOpenFailed] = "не удалось открыть папку: {0}",
        [StringKey.ColumnContainerProcess] = "Процесс в контейнере",
        [StringKey.GroupConnections] = "соединений: {0}",
        [StringKey.GroupClosedConnections] = "соединений: {0}, закрытых: {1}",
        [StringKey.StatusRecordingProcess] = "Запись pcap: {0} (PID {1}): {2}",
        [StringKey.CaptureStart] = "Запись трафика",
        [StringKey.CaptureStop] = "Остановить запись",
        [StringKey.FolderPickerTitle] = "Папка для журнала и дампов",
        [StringKey.FolderJournalPending] = "Журнал пишется в новую папку со следующего запуска",
        [StringKey.FolderPickerFailed] = "Не удалось открыть выбор папки: {0}",
        [StringKey.HistoryOpen] = "История",
        [StringKey.HistoryTitle] = "История журналов",
        [StringKey.HistoryFolder] = "Папка журнала и дампов: {0}",
        [StringKey.HistoryJournalLine] = "{0} соединений · {1}",
        [StringKey.HistoryEmpty] = "В папке нет журналов",
        [StringKey.HistoryLoading] = "Загрузка…",
        [StringKey.HistoryNoSelection] = "Выберите журнал в списке",
        [StringKey.HistoryRefresh] = "Обновить",
        [StringKey.HistoryLoadFailed] = "Не удалось прочитать папку: {0}",
        [StringKey.HistoryReadFailed] = "Не удалось прочитать журнал: {0}",
        [StringKey.ColumnTime] = "Дата и время",
        [StringKey.ColumnAddress] = "IP-адрес",
        [StringKey.ColumnDomainSource] = "Источник домена",
        [StringKey.ColumnCountry] = "Страна",
        [StringKey.ColumnOrganization] = "Организация",
        [StringKey.GeoIpUpdateButton] = "Обновить базу",
        [StringKey.GeoIpUpdating] = "Обновление базы GeoIP…",
        [StringKey.GeoIpUpdated] = "База GeoIP обновлена: {0}",
        [StringKey.GeoIpUpdateFailed] = "Не удалось обновить базу: {0}",
        [StringKey.MenuHelp] = "Справка",
        [StringKey.HelpAbout] = "О программе",
        [StringKey.AboutTitle] = "О программе Peepnet",
        [StringKey.AboutVersion] = "Версия: {0}",
        [StringKey.AboutLicense] = "Лицензия: GNU GPL, версия 3 или новее",
        [StringKey.AboutLicenseLink] = "Текст лицензии",
        [StringKey.AboutRepoLink] = "Страница проекта",
        [StringKey.AboutWikiLink] = "Вики проекта",
        [StringKey.AboutComponents] = "Встроенные компоненты",
        [StringKey.AboutClose] = "Закрыть",
        [StringKey.AboutLinkFailedTitle] = "Не удалось открыть ссылку",
        [StringKey.AboutLinkFailedText] = "Откройте ссылку в браузере вручную:",
        [StringKey.AboutLinkCopy] = "Скопировать ссылку",
        [StringKey.LinkCopied] = "Скопировано",
        [StringKey.MenuTruncation] = "Усечение пакетов",
        [StringKey.TruncationOn] = "Включено",
        [StringKey.TruncationOff] = "Выключено",
        [StringKey.MenuHideLocalDns] = "Скрывать локальные DNS-запросы",
        [StringKey.DetailsContainerInner] = "Внутри контейнера",
        [StringKey.StatusRecordingStopped] = "Запись остановлена: {0}",
        [StringKey.ReasonInterfaceGone] = "сетевой интерфейс {0} пропал",
        [StringKey.ReasonInterfaceWentDown] = "сетевой интерфейс {0} выключен",
        [StringKey.InterfaceDownMarker] = "(выключен)",
        [StringKey.ReasonWriteError] = "ошибка записи: {0}",
        [StringKey.StatusLowDiskSpace] = "мало места: свободно {0}",
        [StringKey.StatusFolderLarge] = "журналы и дампы занимают {0} — освободите место",
        [StringKey.MenuNotifications] = "Уведомления",
        [StringKey.MenuNotificationsCount] = "Уведомления: {0}",
        [StringKey.NotificationsEmpty] = "Нет уведомлений",
        [StringKey.NotificationsClear] = "Очистить",
        [StringKey.NotificationJournalWriteFailed] = "не удалось записать строку журнала: {0}",
        [StringKey.NotificationContainersUnavailable] = "соединения контейнеров недоступны: {0}",
        [StringKey.ReasonInterfaceNotFound] = "интерфейс «{0}» не найден",
        [StringKey.ReasonInterfaceOpenFailed] = "интерфейс «{0}» не открылся",
        [StringKey.ReasonInterfaceDown] = "интерфейс выключен",
        [StringKey.ReasonNoCaptureDevices] = "устройства захвата не найдены"
    };

    private static readonly Dictionary<StringKey, string> English = new()
    {
        [StringKey.SearchLabel] = "Search:",
        [StringKey.SearchWatermark] = "Program, address or domain",
        [StringKey.MenuActions] = "Actions",
        [StringKey.MenuSettings] = "Settings",
        [StringKey.MenuHistory] = "History",
        [StringKey.MenuTheme] = "Theme",
        [StringKey.ThemeModeAuto] = "Auto",
        [StringKey.ThemeModeLight] = "Light",
        [StringKey.ThemeModeDark] = "Dark",
        [StringKey.MenuLanguage] = "Language",
        [StringKey.LanguageRussian] = "Русский",
        [StringKey.LanguageEnglish] = "English",
        [StringKey.MenuFolder] = "Journal and dump folder: {0}",
        [StringKey.MenuUpdateBase] = "Update database",
        [StringKey.MenuInterface] = "Network interface",
        [StringKey.InterfaceAll] = "All",
        [StringKey.StatusInterface] = "interface: {0}",
        [StringKey.CaptureInterface] = "Record traffic: {0} ({1})",
        [StringKey.CaptureInterfaceOnly] = "Record traffic ({0})",
        [StringKey.CaptureProcess] = "Record traffic: {0}",
        [StringKey.ColumnProcess] = "Process",
        [StringKey.ColumnPid] = "PID",
        [StringKey.ColumnLocal] = "Local address",
        [StringKey.ColumnRemote] = "Remote IP",
        [StringKey.ColumnDomain] = "Domain",
        [StringKey.ColumnPort] = "Port",
        [StringKey.ColumnType] = "Type",
        [StringKey.ColumnState] = "State",
        [StringKey.StatusConnections] = "Connections: {0}",
        [StringKey.StatusClosedConnections] = "Connections: {0}, closed: {1}",
        [StringKey.MenuJournalPath] = "Journal: {0}",
        [StringKey.DetailsTitle] = "Connection details",
        [StringKey.DetailsClose] = "Close",
        [StringKey.DetailsProcess] = "Process:",
        [StringKey.DetailsPath] = "Program path:",
        [StringKey.DetailsPid] = "PID:",
        [StringKey.DetailsType] = "Type:",
        [StringKey.DetailsState] = "State:",
        [StringKey.DetailsLocal] = "Local address:",
        [StringKey.DetailsRemote] = "Remote address:",
        [StringKey.DetailsCountry] = "Country:",
        [StringKey.DetailsOrganization] = "Organization:",
        [StringKey.DetailsDomain] = "Domain:",
        [StringKey.DetailsAlsoKnown] = "Also known as:",
        [StringKey.DetailsPtr] = "Reverse DNS (PTR):",
        [StringKey.DetailsFirstSeen] = "First seen:",
        [StringKey.DetailsClosedAt] = "Closed at:",
        [StringKey.StateEstablished] = "established",
        [StringKey.StateListen] = "listening",
        [StringKey.StateSynSent] = "connecting",
        [StringKey.StateSynRecv] = "incoming",
        [StringKey.StateClosing] = "closing",
        [StringKey.StateTimeWait] = "closed (wait)",
        [StringKey.StateClosed] = "closed",
        [StringKey.StateNone] = "—",
        [StringKey.CsvHeader] = "Process,PID,Date and time,Type,IP address,Domain,Domain source,Country,Organization,Container process",
        [StringKey.RootRequiredTitle] = "Peepnet — administrator rights required",
        [StringKey.RootRequiredMessage] = "The program needs administrator rights to see the connections of all programs and their domains.\n\nRun in the terminal:",
        [StringKey.RootRequiredOk] = "OK",
        [StringKey.StatusDnsUnavailable] = "DNS watching unavailable",
        [StringKey.StatusDnsCount] = "DNS: {0}",
        [StringKey.StatusRecording] = "PCAP recording: {0}",
        [StringKey.StatusRecordingFailed] = "PCAP recording failed to start: {0}",
        [StringKey.StatusRecordingDropped] = "packets dropped: {0}",
        [StringKey.ColumnTraffic] = "Traffic",
        [StringKey.DetailsSentBytes] = "Sent:",
        [StringKey.DetailsReceivedBytes] = "Received:",
        [StringKey.MenuLogPath] = "Log: {0}",
        [StringKey.NotificationFolderOpenFailed] = "failed to open folder: {0}",
        [StringKey.ColumnContainerProcess] = "Container process",
        [StringKey.GroupConnections] = "connections: {0}",
        [StringKey.GroupClosedConnections] = "connections: {0}, closed: {1}",
        [StringKey.StatusRecordingProcess] = "PCAP recording: {0} (PID {1}): {2}",
        [StringKey.CaptureStart] = "Record traffic",
        [StringKey.CaptureStop] = "Stop recording",
        [StringKey.FolderPickerTitle] = "Folder for journals and dumps",
        [StringKey.FolderJournalPending] = "Journal is written to the new folder from the next launch",
        [StringKey.FolderPickerFailed] = "Failed to open folder selection: {0}",
        [StringKey.HistoryOpen] = "History",
        [StringKey.HistoryTitle] = "Journal history",
        [StringKey.HistoryFolder] = "Journal and dump folder: {0}",
        [StringKey.HistoryJournalLine] = "{0} connections · {1}",
        [StringKey.HistoryEmpty] = "No journals in the folder",
        [StringKey.HistoryLoading] = "Loading…",
        [StringKey.HistoryNoSelection] = "Select a journal from the list",
        [StringKey.HistoryRefresh] = "Refresh",
        [StringKey.HistoryLoadFailed] = "Failed to read the folder: {0}",
        [StringKey.HistoryReadFailed] = "Failed to read the journal: {0}",
        [StringKey.ColumnTime] = "Date and time",
        [StringKey.ColumnAddress] = "IP address",
        [StringKey.ColumnDomainSource] = "Domain source",
        [StringKey.ColumnCountry] = "Country",
        [StringKey.ColumnOrganization] = "Organization",
        [StringKey.GeoIpUpdateButton] = "Update database",
        [StringKey.GeoIpUpdating] = "Updating GeoIP database…",
        [StringKey.GeoIpUpdated] = "GeoIP database updated: {0}",
        [StringKey.GeoIpUpdateFailed] = "Failed to update the database: {0}",
        [StringKey.MenuHelp] = "Help",
        [StringKey.HelpAbout] = "About",
        [StringKey.AboutTitle] = "About Peepnet",
        [StringKey.AboutVersion] = "Version: {0}",
        [StringKey.AboutLicense] = "License: GNU GPL, version 3 or later",
        [StringKey.AboutLicenseLink] = "License text",
        [StringKey.AboutRepoLink] = "Project page",
        [StringKey.AboutWikiLink] = "Project wiki",
        [StringKey.AboutComponents] = "Included components",
        [StringKey.AboutClose] = "Close",
        [StringKey.AboutLinkFailedTitle] = "Could not open link",
        [StringKey.AboutLinkFailedText] = "Open the link in your browser manually:",
        [StringKey.AboutLinkCopy] = "Copy link",
        [StringKey.LinkCopied] = "Copied",
        [StringKey.MenuTruncation] = "Packet truncation",
        [StringKey.TruncationOn] = "Enabled",
        [StringKey.TruncationOff] = "Disabled",
        [StringKey.MenuHideLocalDns] = "Hide local DNS requests",
        [StringKey.DetailsContainerInner] = "Inside container",
        [StringKey.StatusRecordingStopped] = "Recording stopped: {0}",
        [StringKey.ReasonInterfaceGone] = "network interface {0} disappeared",
        [StringKey.ReasonInterfaceWentDown] = "network interface {0} is down",
        [StringKey.InterfaceDownMarker] = "(down)",
        [StringKey.ReasonWriteError] = "write error: {0}",
        [StringKey.StatusLowDiskSpace] = "low disk space: {0} free",
        [StringKey.StatusFolderLarge] = "journals and dumps take {0} — free up space",
        [StringKey.MenuNotifications] = "Notifications",
        [StringKey.MenuNotificationsCount] = "Notifications: {0}",
        [StringKey.NotificationsEmpty] = "No notifications",
        [StringKey.NotificationsClear] = "Clear",
        [StringKey.NotificationJournalWriteFailed] = "failed to write journal row: {0}",
        [StringKey.NotificationContainersUnavailable] = "container connections unavailable: {0}",
        [StringKey.ReasonInterfaceNotFound] = "interface \"{0}\" not found",
        [StringKey.ReasonInterfaceOpenFailed] = "interface \"{0}\" failed to open",
        [StringKey.ReasonInterfaceDown] = "interface is down",
        [StringKey.ReasonNoCaptureDevices] = "no capture devices found"
    };

    public static event Action? LanguageChanged;

    public static Language Language { get; private set; } = Language.Russian;

    public static void Initialize()
    {
        Language = ReadSavedLanguage() ?? DetectSystemLanguage();
    }

    public static void Toggle()
    {
        SetLanguage(Language == Language.Russian ? Language.English : Language.Russian);
    }

    public static void SetLanguage(Language language)
    {
        if (Language == language)
        {
            return;
        }
        Language = language;
        SaveLanguage(language);
        LanguageChanged?.Invoke();
    }

    /// <summary>Меняет язык без записи файла и событий — только для тестов.</summary>
    internal static void ResetForTests(Language language)
    {
        Language = language;
    }

    public static string Get(StringKey key)
    {
        return Language == Language.Russian ? Russian[key] : English[key];
    }

    public static string Format(StringKey key, object argument)
    {
        return string.Format(CultureInfo.CurrentCulture, Get(key), argument);
    }

    public static string Format(StringKey key, object argument, object secondArgument)
    {
        return string.Format(CultureInfo.CurrentCulture, Get(key), argument, secondArgument);
    }

    public static string Format(StringKey key, object argument, object secondArgument, object thirdArgument)
    {
        return string.Format(CultureInfo.CurrentCulture, Get(key), argument, secondArgument, thirdArgument);
    }

    public static string StateOf(Peepnet.Core.TcpState? state)
    {
        return state switch
        {
            Peepnet.Core.TcpState.Established => Get(StringKey.StateEstablished),
            Peepnet.Core.TcpState.Listen => Get(StringKey.StateListen),
            Peepnet.Core.TcpState.SynSent => Get(StringKey.StateSynSent),
            Peepnet.Core.TcpState.SynRecv => Get(StringKey.StateSynRecv),
            Peepnet.Core.TcpState.FinWait1 or Peepnet.Core.TcpState.FinWait2
                or Peepnet.Core.TcpState.Closing or Peepnet.Core.TcpState.CloseWait
                or Peepnet.Core.TcpState.LastAck => Get(StringKey.StateClosing),
            Peepnet.Core.TcpState.TimeWait => Get(StringKey.StateTimeWait),
            Peepnet.Core.TcpState.Close => Get(StringKey.StateClosed),
            _ => Get(StringKey.StateNone)
        };
    }

    public static string CsvHeader => Get(StringKey.CsvHeader);

    private static string LanguageFilePath => Path.Combine(AppPaths.ConfigDirectory(), "language.txt");

    private static Language? ReadSavedLanguage()
    {
        try
        {
            if (!File.Exists(LanguageFilePath))
            {
                return null;
            }
            var value = File.ReadAllText(LanguageFilePath).Trim();
            return value switch
            {
                "ru" => Language.Russian,
                "en" => Language.English,
                _ => null
            };
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static Language DetectSystemLanguage()
    {
        var name = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return name == "ru" ? Language.Russian : Language.English;
    }

    private static void SaveLanguage(Language language)
    {
        try
        {
            var path = LanguageFilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, language == Language.Russian ? "ru" : "en");
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
