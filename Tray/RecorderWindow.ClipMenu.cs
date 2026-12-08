using System.Collections.Specialized;
using System.Diagnostics;

namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private static RoundedButton Final(string title, string description, int capsule) => new(title)
        { FinalAction = true, Capsule = capsule, AccessibleDescription = description, AutoSize = false, MinimumSize = Size.Empty, Size = new(130, 34), Margin = Padding.Empty, Visible = false };
    private readonly RoundedButton _quickShare = ShareOriginalButton();
    private static RoundedButton ShareOriginalButton()
    {
        var button = Final("Share original", "Share this clip as-is", 2);
        button.Name = "QuickShareClip";
        return button.WithIcon("\uE72D");
    }
    private const string SaveTip = "Save a full-quality copy to Clips", SaveEditsTip = "Save a copy with your edits to Clips";
    private readonly ToolTip _finalTips = new();
    private readonly RoundedButton _saveEditedHeader = Final("Save copy", SaveTip, 1).WithIcon("\uE74E");
    private readonly RoundedButton _compressHeader = CompressPrimaryButton();
    private static RoundedButton CompressPrimaryButton()
    {
        var button = Final("Compress", "Choose a file size limit", 3);
        button.Margin = new(10, 0, 0, 0);
        button.Name = "CompressClip";
        button.SolidAction = true;
        return button.WithIcon(AppIcons.ShareBox);
    }
    private readonly UiMotion _saveEditedFeedback = new();
    private double _saveEditedTick;

    // Save lights up once there is something to lose.
    private void UpdateSaveEditedGlow()
    {
        var savable = _saveEditedHeader.Visible && EditorHasChanges;
        _saveEditedHeader.AccentTint = WindowTheme.Success; _saveEditedHeader.Emphasized = savable;
        _saveEditedHeader.AccessibleDescription = savable ? SaveEditsTip : SaveTip; if (!_saveEditedFeedback.Running) _saveEditedHeader.Status = "";
        foreach (var button in new[] { _saveEditedHeader, _compressHeader, _quickShare })
            if (_finalTips.GetToolTip(button) != button.AccessibleDescription) _finalTips.SetToolTip(button, button.AccessibleDescription);
    }
    private async Task SaveEditedWithFeedbackAsync()
    {
        if (EditorBusy) return;
        var editor = EnsureEditor();
        await editor.SaveAsync();
        if (IsDisposed || !_saveEditedHeader.Visible) return;
        if (editor.LastExportError is { } error)
        {
            ShowEditedSaveError("Could not save the edited clip", error);
            return;
        }
        if (editor.LastExportPath is null) return;
        _saveEditedHeader.Status = "Saved";
        _saveEditedFeedback.Start(1640, progress =>
        {
            _saveEditedTick = Math.Clamp(Math.Min(progress / .17, (1 - progress) / .17), 0, 1);
            _saveEditedHeader.Invalidate();
        }, () => { if (!IsDisposed) UpdateSaveEditedGlow(); }, easing: progress => progress, interactive: true);
    }

    private void ShowEditedSaveError(string title, string error) =>
        MessageBox.Show(this, error + Environment.NewLine + Environment.NewLine + "Your original clip is still in Clips.",
            title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    private void PaintEditedSaveIcon(Graphics graphics, Rectangle bounds, Color color)
    {
        var state = graphics.Save();
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var size = Math.Min(bounds.Width, bounds.Height) * .85f;
        graphics.TranslateTransform(bounds.Left + (bounds.Width - size) / 2, bounds.Top + (bounds.Height - size) / 2);
        graphics.ScaleTransform(size / 24, size / 24);
        var amount = (float)_saveEditedTick;
        using var ink = new Pen(WindowTheme.Blend(color, WindowTheme.Success, amount), 1.8f)
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round,
            LineJoin = System.Drawing.Drawing2D.LineJoin.Round
        };
        PointF[] save = [new(20, 6), new(20, 21), new(4, 21), new(4, 3), new(17, 3), new(20, 6)];
        PointF[] tick = [new(21, 6), new(21, 6), new(10, 17), new(5, 12), new(5, 12), new(5, 12)];
        var points = save.Select((point, index) => new PointF(
            point.X + (tick[index].X - point.X) * amount, point.Y + (tick[index].Y - point.Y) * amount)).ToArray();
        graphics.DrawLines(ink, points);
        using var details = new Pen(Color.FromArgb((int)(255 * (1 - amount)), color), 1.5f);
        graphics.DrawRectangle(details, 8, 3, 8, 6);
        graphics.DrawRectangle(details, 7, 13, 10, 8);
        graphics.Restore(state);
    }

    private void RevealClipFile(SavedClip clip)
    {
        var path=WindowsStorage.ResolveFile(_library.ValidatePath(clip.Path));
        var start=new ProcessStartInfo("explorer.exe"){UseShellExecute=false};
        start.ArgumentList.Add("/select,");
        start.ArgumentList.Add(path);
        Process.Start(start);
    }
    private void ShowClipMenu(SavedClip clip, Point screenPoint)
    {
        _hoverPreview.Stop();
        var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = false };
        menu.SizeChanged += (_, _) =>
        {
            using var outline = WindowTheme.Round(new Rectangle(0, 0, menu.Width, menu.Height), 10);
            var previous = menu.Region;
            menu.Region = new Region(outline);
            previous?.Dispose();
        };
        // Native menu teardown still accesses its HWND after Closed returns.
        menu.Closed += (_, _) => BeginInvoke(() => menu.Dispose());
        var available = !EditorBusy && !EditorHasChanges && !_deletingClips && _compressionDialog is null;
        void Add(string label, Action action)
        {
            var item = new ToolStripMenuItem(label) { Enabled = available, Padding = new Padding(4, 6, 4, 6) };
            item.Click += (_, _) =>
            {
                try { _library.ValidatePath(clip.Path); action(); }
                catch (Exception error) { ReportError("clip_menu_failed", error); }
            };
            menu.Items.Add(item);
        }
        Add("Edit clip", () => OpenClip(clip));
        Add("Select", () => _ = SelectCardAsync(clip));
        menu.Items.Add(new ToolStripSeparator());
        Add("Quick share · Discord", () => _ = ShareCardAsync(clip, quick: true));
        Add("Compress…", () => _ = ShareCardAsync(clip, quick: false));
        Add("Copy file", () =>
        {
            var files = new StringCollection { WindowsStorage.ResolveFile(clip.Path) };
            Clipboard.SetFileDropList(files);
        });
        Add("Show in folder", () => RevealClipFile(clip));
        menu.Items.Add(new ToolStripSeparator());
        Add("Rename…", () => RenameSelected(clip));
        Add("Delete…", () => DeleteSelected(clip));
        menu.Show(screenPoint);
    }

    private async Task SelectCardAsync(SavedClip clip)
    {
        try
        {
            _search.Text = "";
            _gameFilter.SelectedIndex = 0;
            await Navigate(_libraryPage);
            if (!_gallery.SelectionMode) await ToggleLibrarySelectionAsync(clip);
            else _gallery.MarkPath(clip.Path);
        }
        catch (Exception error) { ReportError("clip_menu_select_failed", error); }
    }

    private async Task ShareCardAsync(SavedClip clip, bool quick)
    {
        if (_compressionDialog is not null || EditorBusy || EditorHasChanges || _deletingClips) return;
        try
        {
            _library.ValidatePath(clip.Path);
            _preview.Pause();
            using var dialog = new CompressionDialog(_context, clip, quick ? new SharingPreset("Discord free") : null, automatic: quick){CopyWhenReady=quick};
            _compressionDialog = dialog;
            await ShareSheet.ShowAsync(this, dialog, new(Cursor.Position, new(1, 1)));
            await RefreshClipsAsync();
        }
        catch (Exception error) { ReportError("clip_menu_share_failed", error); }
        finally { _compressionDialog = null; }
    }
}
