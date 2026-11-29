using System.Drawing;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;

internal static class ArtworkChecks
{
    internal static void Run()
    {
        using var canvas = new Bitmap(600, 500);
        using var graphics = Graphics.FromImage(canvas);
        graphics.Clear(Color.Transparent);

        AppBrand.DrawQualityBread(graphics, Rectangle.Empty, RecordingQuality.Balanced, "Original");
        AppBrand.DrawQualityBread(graphics, new Rectangle(0, 0, -1, 20), RecordingQuality.Balanced, "Original");

        var mascots = AppearancePresets.Themes.Select(theme => theme.Name).Append("Original").Append("Toaster");
        var qualities = Enum.GetValues<RecordingQuality>();
        var index = 0;
        foreach (var mascot in mascots)
        foreach (var quality in qualities)
        {
            var x = (index % 10) * 60;
            var y = (index / 10) * 60;
            AppBrand.DrawQualityBread(graphics, new Rectangle(x, y, 48, 48), quality, mascot);
            index++;
        }

        var disposedGraphics = Graphics.FromImage(canvas);
        disposedGraphics.Dispose();
        AppBrand.DrawQualityBread(disposedGraphics, new Rectangle(0, 0, 48, 48), RecordingQuality.Uhd, "Original");
    }
}
