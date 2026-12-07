namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    internal async Task OpenRecentClipAsync()
    {
        try
        {
            await RefreshClipsAsync();
            if (IsDisposed) return;
            var recent = _allClips.OrderByDescending(clip => clip.SavedAt).FirstOrDefault();
            if (recent is null) ShowPage(settings: false);
            else OpenClip(recent);
        }
        catch (Exception error) { _context.ReportUiError("desktop_companion_open_recent_failed", error); }
    }
}
