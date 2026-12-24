using Avalonia;
using Avalonia.Controls;

namespace Peepnet.App;

public static class ScreenFit
{
    public static void FitToScreen(Window window)
    {
        var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
        if (screen is null)
        {
            return;
        }
        var scale = screen.Scaling;
        var availableWidth = screen.WorkingArea.Width / scale;
        var availableHeight = screen.WorkingArea.Height / scale;
        if (window.Width > availableWidth - 20)
        {
            window.Width = Math.Max(window.MinWidth, availableWidth - 20);
        }
        if (window.Height > availableHeight - 20)
        {
            window.Height = Math.Max(window.MinHeight, availableHeight - 20);
        }
        var left = screen.WorkingArea.X + (availableWidth - window.Width) * scale / 2;
        var top = screen.WorkingArea.Y + (availableHeight - window.Height) * scale / 2;
        window.Position = new PixelPoint((int)Math.Round(left), (int)Math.Round(top));
    }
}
