using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Peepnet.App.ViewModels;
using Peepnet.App.Views;
using Peepnet.Core;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class AboutWindowTests
{
    private static List<string> Texts(AboutWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        return window.GetVisualDescendants().OfType<TextBlock>().Select(textBlock => textBlock.Text).ToList();
    }

    [AvaloniaFact]
    public void Window_ShowsVersionLicenseLinksAndComponents()
    {
        var viewModel = new AboutViewModel();
        var window = new AboutWindow { DataContext = viewModel };

        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Avalonia.Size(520, 640));
        window.Arrange(new Avalonia.Rect(0, 0, 520, 640));
        Dispatcher.UIThread.RunJobs();

        var texts = Texts(window);
        Assert.Contains("Peepnet", texts);
        Assert.Contains(Localizer.Format(StringKey.AboutVersion, PeepnetInfo.Version), texts);
        Assert.Contains(Localizer.Get(StringKey.AboutLicense), texts);
        Assert.Contains(Localizer.Get(StringKey.AboutComponents), texts);
        Assert.Contains("Avalonia", texts);
        Assert.Contains("DB-IP", texts);
        Assert.Contains(Localizer.Get(StringKey.AboutClose), texts);

        var parameters = window.GetVisualDescendants()
            .OfType<Button>()
            .Select(button => button.CommandParameter as string)
            .Where(parameter => parameter is not null)
            .ToList();
        Assert.Contains(AboutViewModel.LicenseLink, parameters);
        Assert.Contains(AboutViewModel.RepositoryLink, parameters);
        Assert.Contains(AboutViewModel.WikiLink, parameters);
        window.Close();
    }

    [AvaloniaFact]
    public void Window_WiresLinkOpenerToViewModel()
    {
        var viewModel = new AboutViewModel();
        var window = new AboutWindow { DataContext = viewModel };

        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(viewModel.LinkOpener);
        window.Close();
    }

    [Fact]
    public void OpenLinkCommand_PassesUriToOpener()
    {
        var viewModel = new AboutViewModel();
        Uri? opened = null;
        viewModel.LinkOpener = uri =>
        {
            opened = uri;
            return Task.CompletedTask;
        };

        viewModel.OpenLinkCommand.Execute(AboutViewModel.RepositoryLink);

        Assert.Equal(new Uri(AboutViewModel.RepositoryLink), opened);
    }

    [Fact]
    public void OpenLinkCommand_WithInvalidUrl_DoesNothing()
    {
        var viewModel = new AboutViewModel();
        Uri? opened = null;
        viewModel.LinkOpener = uri =>
        {
            opened = uri;
            return Task.CompletedTask;
        };

        viewModel.OpenLinkCommand.Execute("не адрес");

        Assert.Null(opened);
    }
}
