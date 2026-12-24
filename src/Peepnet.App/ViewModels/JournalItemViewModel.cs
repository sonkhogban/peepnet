using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Peepnet.Core;

namespace Peepnet.App.ViewModels;

public sealed class JournalItemViewModel : ViewModelBase
{
    public JournalItemViewModel(JournalSummary summary)
    {
        Summary = summary;
    }

    public JournalSummary Summary { get; }

    public string Path => Summary.Path;

    public string FileName => Summary.FileName;

    public string Title => Summary.StartedAt is { } started
        ? started.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
        : Summary.FileName;

    public string CountText => Summary.ConnectionCount.ToString(CultureInfo.CurrentCulture);

    public string SizeText => FileSize.Text(Summary.SizeBytes);

    public string SummaryLine => Localizer.Format(StringKey.HistoryJournalLine, CountText, SizeText);

    public void RefreshLanguage()
    {
        OnPropertyChanged(nameof(SummaryLine));
    }
}
