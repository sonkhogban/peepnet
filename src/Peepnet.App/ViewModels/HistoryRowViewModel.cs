using Peepnet.Core;

namespace Peepnet.App.ViewModels;

public sealed class HistoryRowViewModel
{
    public HistoryRowViewModel(JournalEntry entry)
    {
        Entry = entry;
    }

    public JournalEntry Entry { get; }

    public string ProcessName => Entry.ProcessName;

    /// <summary>Контейнерные строки без PID показывают прочерк, как таблица.</summary>
    public string PidText => Entry.Pid > 0 ? Entry.Pid.ToString() : "—";

    public string SeenAt => Entry.SeenAt;

    public string Type => Entry.Type;

    public string RemoteAddress => Entry.RemoteAddress;

    public string Domain => string.IsNullOrEmpty(Entry.Domain) ? "—" : Entry.Domain;

    public string DomainSource => Entry.DomainSource;

    public string Country => string.IsNullOrEmpty(Entry.Country) ? "—" : Entry.Country;

    public string Organization => string.IsNullOrEmpty(Entry.Organization) ? "—" : Entry.Organization;

    /// <summary>Процесс внутри контейнера («15214: wget»), «—» для обычных строк.</summary>
    public string ContainerProcess => string.IsNullOrEmpty(Entry.ContainerProcess) ? "—" : Entry.ContainerProcess;

    public bool Matches(string search)
    {
        return Entry.ProcessName.Contains(search, StringComparison.OrdinalIgnoreCase)
            || Entry.RemoteAddress.Contains(search, StringComparison.OrdinalIgnoreCase)
            || Entry.Domain.Contains(search, StringComparison.OrdinalIgnoreCase)
            || Entry.Country.Contains(search, StringComparison.OrdinalIgnoreCase)
            || Entry.Organization.Contains(search, StringComparison.OrdinalIgnoreCase)
            || Entry.ContainerProcess.Contains(search, StringComparison.OrdinalIgnoreCase);
    }
}
