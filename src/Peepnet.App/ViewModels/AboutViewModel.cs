using CommunityToolkit.Mvvm.Input;
using Peepnet.Core;

namespace Peepnet.App.ViewModels;

public sealed record AboutComponent(string Name, string License);

public partial class AboutViewModel : ViewModelBase
{
    public const string RepositoryLink = "https://github.com/sonkhogban/peepnet";
    public const string WikiLink = "https://github.com/sonkhogban/peepnet/wiki";
    public const string LicenseLink = "https://www.gnu.org/licenses/gpl-3.0.html";

    internal Func<Uri, Task>? LinkOpener { get; set; }

    public string Title => Localizer.Get(StringKey.AboutTitle);

    public string AppName => "Peepnet";

    public string VersionText => Localizer.Format(StringKey.AboutVersion, PeepnetInfo.Version);

    public string LicenseText => Localizer.Get(StringKey.AboutLicense);

    public string LicenseLinkText => Localizer.Get(StringKey.AboutLicenseLink);

    public string RepoLinkText => Localizer.Get(StringKey.AboutRepoLink);

    public string WikiLinkText => Localizer.Get(StringKey.AboutWikiLink);

    public string ComponentsTitle => Localizer.Get(StringKey.AboutComponents);

    public string CloseText => Localizer.Get(StringKey.AboutClose);

    public IReadOnlyList<AboutComponent> Components { get; } = new[]
    {
        new AboutComponent("Avalonia", "MIT"),
        new AboutComponent("SharpPcap", "MIT"),
        new AboutComponent("PacketDotNet", "MPL 2.0"),
        new AboutComponent("CommunityToolkit.Mvvm", "MIT"),
        new AboutComponent("SkiaSharp", "MIT, BSD-3, FTL, IJG, libpng-2.0"),
        new AboutComponent("HarfBuzzSharp", "MIT"),
        new AboutComponent("MaxMind.Db", "Apache 2.0"),
        new AboutComponent("DB-IP", "CC BY 4.0"),
        new AboutComponent("Inter", "SIL OFL 1.1"),
        new AboutComponent(".NET", "MIT")
    };

    [RelayCommand]
    private async Task OpenLink(string? url)
    {
        if (LinkOpener is null || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return;
        }
        await LinkOpener(uri).ConfigureAwait(false);
    }
}
