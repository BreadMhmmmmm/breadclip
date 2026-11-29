namespace InstantReplay.Tray;

internal static class WindowDpiLayout
{
    internal static Size MinimumForArea(Size logicalMinimum, int dpi, Size area) => new(
        Math.Min((int)Math.Round(logicalMinimum.Width * dpi / 96d), area.Width),
        Math.Min((int)Math.Round(logicalMinimum.Height * dpi / 96d), area.Height));

    internal static void Fit(Form form, Rectangle workArea, Size logicalMinimum)
    {
        form.MinimumSize = MinimumForArea(logicalMinimum, form.DeviceDpi, workArea.Size);
        if (form.WindowState != FormWindowState.Normal) return;
        var width = Math.Min(form.Width, workArea.Width);
        var height = Math.Min(form.Height, workArea.Height);
        form.Bounds = new Rectangle(
            Math.Clamp(form.Left, workArea.Left, workArea.Right - width),
            Math.Clamp(form.Top, workArea.Top, workArea.Bottom - height), width, height);
    }
}
