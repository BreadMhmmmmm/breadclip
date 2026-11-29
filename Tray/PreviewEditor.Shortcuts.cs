using System.Collections.Specialized;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    // One command route is shared by the pane, timeline and native video host.
    // The owning window leaves native text/number/combobox editing alone.
    internal bool HandleEditorShortcut(Keys keys)
    {
        if (Busy || _preview.LoadedPath is null || _preview.Duration<=TimeSpan.Zero) return false;
        switch (keys)
        {
            case Keys.Control | Keys.Z: NavigateHistory(-1); return true;
            case Keys.Control | Keys.Y:
            case Keys.Control | Keys.Shift | Keys.Z: NavigateHistory(1); return true;
            case Keys.Control | Keys.S: _ = SaveAsync(); return true;
            case Keys.Control | Keys.Shift | Keys.S: _shareButton?.PerformClick(); return true;
            case Keys.Control | Keys.C:
                try
                {
                    var path = WindowsStorage.ResolveFile(new ClipLibrary(_context.ClipsDirectory).ValidatePath(_preview.LoadedPath));
                    if (new FileInfo(path).Length == 0) throw new IOException("The clip is empty.");
                    Clipboard.SetFileDropList(new StringCollection { path });
                    _status.Text = "Original clip copied. Export to include edits.";
                }
                catch (Exception error) { _context.ReportUiError("copy_clip_failed",error); _status.Text = "Could not copy this clip. Try again."; }
                return true;
            case Keys.I: _start.Value = Math.Clamp((decimal)_preview.Position.TotalSeconds,0,_start.Maximum); return true;
            case Keys.O: _end.Value = Math.Clamp((decimal)_preview.Position.TotalSeconds,0,_end.Maximum); return true;
            case Keys.Control | Keys.Tab:
            case Keys.Control | Keys.Shift | Keys.Tab:
                _ = ShowSectionAsync((_requestedSection + (keys.HasFlag(Keys.Shift) ? 3 : 1)) % 4); return true;
        }
        return false;
    }
}
