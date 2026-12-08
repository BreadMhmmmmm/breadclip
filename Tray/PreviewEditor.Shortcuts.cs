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
            case Keys.Delete or Keys.Back: return DeleteSelection();
            case Keys.Control | Keys.D: if (Timeline.SelectedMotion is { Lane: > 0, Index: >= 0 } chosen) { DuplicateBlock(chosen.Lane); return true; } return false;
            case Keys.Control | Keys.S: _ = SaveAsync(); return true;
            case Keys.Control | Keys.Shift | Keys.S: CompressRequested?.Invoke(); return true;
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
            case Keys.Space: if (_preview.IsPlaying) _preview.Pause(); else _preview.Play(); return true;
            case Keys.I: _start.Value = Math.Clamp((decimal)_preview.Position.TotalSeconds,0,_start.Maximum); return true;
            case Keys.O: _end.Value = Math.Clamp((decimal)_preview.Position.TotalSeconds,0,_end.Maximum); return true;
            case Keys.Control | Keys.Tab:
            case Keys.Control | Keys.Shift | Keys.Tab:
                var order = EditorToolRail.Tools.Select(entry => entry.Tool).ToArray();
                _ = ShowToolAsync(order[(Array.IndexOf(order, _requestedTool) + (keys.HasFlag(Keys.Shift) ? order.Length - 1 : 1)) % order.Length]); return true;
        }
        return false;
    }
}
