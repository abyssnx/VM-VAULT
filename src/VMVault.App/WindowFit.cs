using Avalonia;
using Avalonia.Controls;

namespace VMVault.App;

/// <summary>
/// Keeps windows inside the working area of the screen they open on. The sizes in XAML are
/// in device-independent pixels, so on a laptop with 125–150 % scaling a 1280×800 window is
/// larger than the screen: the title bar ends up above the top edge and the minimise,
/// maximise and close buttons cannot be reached.
/// </summary>
static class WindowFit
{
    /// <summary>Fits <paramref name="window"/> to its screen once it opens.</summary>
    /// <param name="maximizeIfTooBig">Main window: open maximised when the default size does not fit.</param>
    public static void Attach(Window window, bool maximizeIfTooBig = false)
    {
        void Handler(object? sender, EventArgs e)
        {
            window.Opened -= Handler;
            Fit(window, maximizeIfTooBig);
        }
        window.Opened += Handler;
    }

    static void Fit(Window w, bool maximizeIfTooBig)
    {
        var screen = w.Screens.ScreenFromWindow(w) ?? w.Screens.Primary;
        if (screen is null || w.WindowState != WindowState.Normal) return;

        var area = screen.WorkingArea;
        var scale = screen.Scaling > 0 ? screen.Scaling : 1;
        var client = w.ClientSize;
        var frame = w.FrameSize ?? new Size(client.Width + 16, client.Height + 40);
        var decoW = Math.Max(0, frame.Width - client.Width);
        var decoH = Math.Max(0, frame.Height - client.Height);
        var maxW = Math.Max(200, area.Width / scale - decoW);
        var maxH = Math.Max(200, area.Height / scale - decoH);

        if (w.MinWidth > maxW) w.MinWidth = maxW;
        if (w.MinHeight > maxH) w.MinHeight = maxH;
        // dialogs that grow with their content scroll instead of running off the screen; resizable
        // windows keep no maximum so they can still be maximised on a larger monitor
        if (w.SizeToContent != SizeToContent.Manual)
        {
            if (w.MaxHeight > maxH) w.MaxHeight = maxH;
            if (w.MaxWidth > maxW) w.MaxWidth = maxW;
        }

        var tooBig = client.Width > maxW || client.Height > maxH;
        if (tooBig)
        {
            // windows that size to their content only need the cap; the rest get an explicit size
            if (w.SizeToContent is SizeToContent.Manual or SizeToContent.Height) w.Width = Math.Min(client.Width, maxW);
            if (w.SizeToContent is SizeToContent.Manual or SizeToContent.Width) w.Height = Math.Min(client.Height, maxH);
            if (maximizeIfTooBig && w.CanResize)
            {
                // restoring from maximised then lands on a size that still fits
                w.WindowState = WindowState.Maximized;
                return;
            }
        }

        // keep the whole frame, title bar first, inside the working area
        var fw = (int)Math.Ceiling(Math.Min(double.IsNaN(w.Width) ? client.Width : w.Width, maxW) * scale + decoW * scale);
        var fh = (int)Math.Ceiling(Math.Min(double.IsNaN(w.Height) ? client.Height : w.Height, maxH) * scale + decoH * scale);
        var x = w.Position.X;
        var y = w.Position.Y;
        if (tooBig && w.WindowStartupLocation == WindowStartupLocation.CenterScreen)
        {
            x = area.X + (area.Width - fw) / 2;
            y = area.Y + (area.Height - fh) / 2;
        }
        x = Math.Clamp(x, area.X, Math.Max(area.X, area.Right - fw));
        y = Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - fh));
        if (x != w.Position.X || y != w.Position.Y) w.Position = new PixelPoint(x, y);
    }
}
