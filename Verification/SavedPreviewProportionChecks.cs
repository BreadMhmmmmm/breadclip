using System.Reflection;
using InstantReplay.Tray;

internal static class SavedPreviewProportionChecks
{
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var gallery = window.Controls.Find("DashboardSavedClips", true).OfType<ClipGallery>().Single();
        var dashboard = window.Controls.Find("Dashboard", true).OfType<DashboardView>().Single();
        await dashboard.PrepareVisibleAsync();
        var clip = gallery.Clips.First();
        SavedClip? contextClip = null;
        gallery.ClipMenuRequested += (selected, _) => contextClip = selected;
        var cardBounds = gallery.VisibleClipBounds(clip) ?? throw new InvalidDataException("Home clip is not visible.");
        var point = gallery.PointToClient(new Point(cardBounds.Left + 20, cardBounds.Top + 20));
        typeof(ClipGallery).GetMethod("OnMouseUp", fields)!.Invoke(gallery,
            [new MouseEventArgs(MouseButtons.Right, 1, point.X, point.Y, 0)]);
        if (contextClip?.Path != clip.Path || window.EditorVisible)
            throw new InvalidDataException("Right-click failed to target the Home card or unexpectedly opened the editor.");
        // Escape dismisses the menu before resizing the gallery below.
        System.Windows.Forms.SendKeys.SendWait("{ESC}");
        var layout = typeof(ClipGallery).GetField("_cardLayout", fields)!;
        var posterBounds = typeof(ClipGallery).GetMethod("PosterBounds", fields)!;
        foreach (var size in new[] { new Size(1060, 760), new Size(1360, 920), Screen.PrimaryScreen!.WorkingArea.Size })
        {
            window.ClientSize = size;
            await Task.Delay(500);
            var cards = (Rectangle[])layout.GetValue(gallery)!;
            if (cards.Length == 0) throw new InvalidDataException("Saved clips were not populated.");
            foreach (var card in cards)
            {
                var poster = (Rectangle)posterBounds.Invoke(gallery, [card])!;
                if (Math.Abs(poster.Height - poster.Width * 9d / 16) >= 1)
                    throw new InvalidDataException($"Saved preview was flattened at {size}: {poster.Size}.");
            }
            using var snapshot = UiTransition.Snapshot(window, includeWindowFrame: true);
            snapshot!.Image.Save(Path.Combine(evidence, $"saved-{size.Width}x{size.Height}.png"));
            File.AppendAllText(Path.Combine(evidence, "proportions.txt"),
                $"PASS {size}: {cards.Length} saved cards retain 16:9 previews.{Environment.NewLine}");
        }
        var shareReady = false;
        using var finishShare = new System.Windows.Forms.Timer { Interval = 30 };
        finishShare.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.OfType<CompressionDialog>().SingleOrDefault();
            if (dialog?.Preview.Ready != true || dialog.Busy) return;
            shareReady = dialog.Result is { Bytes: > 0 };
            dialog.Close();
        };
        finishShare.Start();
        await ((Task)typeof(RecorderWindow).GetMethod("ShareCardAsync", fields)!.Invoke(window, [clip, true])!)
            .WaitAsync(TimeSpan.FromSeconds(90));
        finishShare.Stop();
        if (!shareReady) throw new InvalidDataException("Card Quick Share did not automatically create a reviewable copy.");
        await (Task)typeof(RecorderWindow).GetMethod("SelectCardAsync", fields)!.Invoke(window, [clip])!;
        if (!window.Gallery.SelectionMode || !window.Gallery.MarkedClips.Any(marked => marked.Path == clip.Path))
            throw new InvalidDataException("Home card Select did not mark the same clip in the library.");
        File.AppendAllText(Path.Combine(evidence, "proportions.txt"), "PASS Home context target, Escape dismissal, Quick Share ready copy and library selection.\n");
    }
}
