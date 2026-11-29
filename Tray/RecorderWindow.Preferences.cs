using System.Text.Json;
namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private sealed record WindowPreferences(Rectangle Bounds, bool Maximized, string[] Opened, bool ToolsOnRight = false, double? TimelineHeight = 360, int EditorLayoutVersion = 0);
    private static bool HasWindowBounds(Rectangle bounds) => bounds.Width > 0 && bounds.Height > 0;
    private readonly HashSet<string> _openedClips=new(StringComparer.OrdinalIgnoreCase);
    private string WindowPreferencesPath=>Path.Combine(_context.AppDirectory,"window.json");
    private static string ClipIdentity(SavedClip clip)=>$"{clip.Path}|{clip.SavedAt.Ticks}|{clip.Bytes}";
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(Point point,uint flags);
    [System.Runtime.InteropServices.DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor,int kind,out uint x,out uint y);
    internal static Rectangle LaunchIntroBounds(string directory,Form? existing=null)
    {
        var work=Screen.PrimaryScreen!.WorkingArea;var center=new Point(work.Left+work.Width/2,work.Top+work.Height/2);
        try
        {
            var path=Path.Combine(directory,"window.json");
            if(File.Exists(path)&&new FileInfo(path).Length<4_000_000)
            {
                var saved=JsonSerializer.Deserialize<WindowPreferences>(File.ReadAllText(path));
                if(saved is not null && HasWindowBounds(saved.Bounds))
                {
                    work=Screen.FromRectangle(saved.Bounds).WorkingArea;
                    var width=Math.Min(saved.Bounds.Width,work.Width);var height=Math.Min(saved.Bounds.Height,work.Height);
                    var left=Math.Clamp(saved.Bounds.Left,work.Left,Math.Max(work.Left,work.Right-width));
                    var top=Math.Clamp(saved.Bounds.Top,work.Top,Math.Max(work.Top,work.Bottom-height));
                    center=saved.Maximized?new(work.Left+work.Width/2,work.Top+work.Height/2):new(left+width/2,top+height/2);
                }
            }
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or JsonException){ }
        if(existing is{IsDisposed:false,IsHandleCreated:true})
        {
            var actual=TransitionSurface.VisibleWindowBounds(existing);work=Screen.FromRectangle(actual).WorkingArea;
            center=new(actual.Left+actual.Width/2,actual.Top+actual.Height/2);
        }
        var monitor=MonitorFromPoint(center,2);var dpi=GetDpiForMonitor(monitor,0,out var x,out _)==0?x:96;
        var fit=Math.Min((work.Width-32)/800d,(work.Height-32)/540d);
        var scale=Math.Max(1,(int)Math.Floor(Math.Min(dpi/96d,fit)));
        return new(center.X-400*scale,center.Y-270*scale,800*scale,540*scale);
    }

    private void InitialiseWindowPreferences()
    {
        WindowPreferences? saved=null;
        try{if(File.Exists(WindowPreferencesPath)&&new FileInfo(WindowPreferencesPath).Length<4_000_000)saved=JsonSerializer.Deserialize<WindowPreferences>(File.ReadAllText(WindowPreferencesPath));}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException){_context.ReportUiError("window_preferences_load_failed",e);}
        if(saved is not null) { _openedClips.UnionWith(saved.Opened??[]); _inspectorRight = saved.EditorLayoutVersion>0&&saved.ToolsOnRight; }
        _gallery.IsUnread=clip=>!_openedClips.Contains(ClipIdentity(clip));
        _dashboard.SetUnreadLookup(_gallery.IsUnread);
        _dashboard.MarkAllSeenRequested+=MarkAllClipsSeen;
        Load+=(_,_)=>
        {
            if(saved is not null && HasWindowBounds(saved.Bounds))
            {
                var work=Screen.FromRectangle(saved.Bounds).WorkingArea;
                var size=new Size(Math.Min(saved.Bounds.Width,work.Width),Math.Min(saved.Bounds.Height,work.Height));
                StartPosition=FormStartPosition.Manual;
                Bounds=new Rectangle(Math.Clamp(saved.Bounds.X,work.Left,Math.Max(work.Left,work.Right-size.Width)),Math.Clamp(saved.Bounds.Y,work.Top,Math.Max(work.Top,work.Bottom-size.Height)),size.Width,size.Height);
                WindowState = saved.Maximized ? FormWindowState.Maximized : FormWindowState.Normal;
            }
            else WindowState = FormWindowState.Maximized;
        };
        ResizeEnd+=(_,_)=>SaveWindowPreferences();
        Load += (_, _) =>
        {
            if (_editorWorkspace is not { } workspace) return;
            var savedTimelineHeight = saved is null || saved.EditorLayoutVersion < 2 ? null : saved.TimelineHeight;
            // Older builds persisted 360 px as the default, even when the user had
            // never resized the timeline. Treat that legacy default as automatic;
            // retain other user-chosen heights.
            if (saved is { EditorLayoutVersion: < 3, TimelineHeight: 360 }) savedTimelineHeight = null;
            workspace.RestoreHeight(savedTimelineHeight);
            workspace.SizeCommitted += SaveWindowPreferences;
        };
    }
    private void MarkAllClipsSeen()
    {
        _gallery.AnimateSeen(_allClips);_dashboard.AnimateSeen(_allClips);
        _openedClips.UnionWith(_allClips.Select(ClipIdentity));
        SaveWindowPreferences();_gallery.Invalidate();_dashboard.RefreshSeenState(_allClips);
    }
    private void MarkClipOpened(SavedClip clip)
    {
        if(!_openedClips.Add(ClipIdentity(clip)))return;
        SaveWindowPreferences();_gallery.Invalidate();_dashboard.RefreshSeenState(_allClips);_dashboard.Invalidate(true);
    }
    private void SaveWindowPreferences()
    {
        if(!IsHandleCreated||WindowState==FormWindowState.Minimized)return;
        var bounds=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
        var path=WindowPreferencesPath;var temporary=path+".tmp";
        try
        {
            Directory.CreateDirectory(_context.AppDirectory);
            var state=new WindowPreferences(bounds,WindowState==FormWindowState.Maximized,_openedClips.TakeLast(20000).ToArray(), _inspectorRight,_editorWorkspace is{} workspace?workspace.SavedHeight:360,3);
            File.WriteAllText(temporary,JsonSerializer.Serialize(state));File.Move(temporary,path,true);
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){_context.ReportUiError("window_preferences_save_failed",e);}
    }
}
