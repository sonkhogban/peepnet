using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Peepnet.App.ViewModels;
using Peepnet.App.Views;
using Xunit;

namespace Peepnet.App.Tests;

public sealed class LinkFailedWindowTests
{
    [AvaloniaFact]
    public void Window_ShowsMessageUrlAndButtons()
    {
        var window = new LinkFailedWindow(AboutViewModel.RepositoryLink);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Measure(new Avalonia.Size(500, 240));
        window.Arrange(new Avalonia.Rect(0, 0, 500, 240));
        Dispatcher.UIThread.RunJobs();

        var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(textBlock => textBlock.Text).ToList();
        Assert.Contains(Localizer.Get(StringKey.AboutLinkFailedText), texts);

        var urlBox = Assert.Single(window.GetVisualDescendants().OfType<TextBox>());
        Assert.Equal(AboutViewModel.RepositoryLink, urlBox.Text);

        var buttons = window.GetVisualDescendants().OfType<Button>().Select(button => button.Content?.ToString()).ToList();
        Assert.Contains(Localizer.Get(StringKey.AboutLinkCopy), buttons);
        Assert.Contains(Localizer.Get(StringKey.AboutClose), buttons);
        window.Close();
    }
}
