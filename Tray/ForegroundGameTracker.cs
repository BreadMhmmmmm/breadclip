using System.Diagnostics;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

internal sealed record GameTarget(int Id, DateTime Started, string Title)
{
    internal string ExecutablePath { get; init; } = "";
    internal nint WindowHandle { get; init; }
    internal bool IsCaptureWindowAvailable
    {
        get
        {
            try
            {
                using var process=Process.GetProcessById(Id);
                return !process.HasExited && process.StartTime==Started && WindowHandle!=0 &&
                    process.MainWindowHandle==WindowHandle;
            }
            catch(Exception error) when(error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { return false; }
        }
    }
    public override string ToString() => Title;
    internal bool Alive { get { try { using var process=Process.GetProcessById(Id);return !process.HasExited&&process.StartTime==Started; } catch { return false; } } }
}

internal sealed class ForegroundGameTracker : IDisposable
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    private delegate void WinEvent(nint hook,uint kind,nint window,int objectId,int child,uint thread,uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min,uint max,nint module,WinEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };
    private readonly WinEvent _foreground;
    private nint _hook;
    private uint _process;
    private nint _window,_monitor;
    private readonly RecordedApplicationHistory _history=new();
    [DllImport("user32.dll")]private static extern nint MonitorFromWindow(nint window,uint flags);
    [DllImport("user32.dll")]private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")]private static extern bool IsWindow(nint window);
    private sealed record CachedProcessInfo(GameTarget? Target, string Application, string? Executable);
    private readonly Dictionary<uint, CachedProcessInfo> _pidCache = [];
    internal ReplayActivity CaptureActivity(nint monitor,TimeSpan source){Sample();return _history.Capture(monitor,source);}
    private int _ticks;
    private Task<GameTarget?>? _runningScan;
    private GameTarget? _runningFallback;
    private long _lastScan;
    internal GameTarget? DisplayTarget => CurrentTarget ?? LastTarget ?? _runningFallback;

    private void PollRunningGame()
    {
        var previous=DisplayTarget;
        if(_runningScan is {IsCompleted:true} scan)
        {
            _runningScan=null;
            if(scan.IsCompletedSuccessfully)_runningFallback=scan.Result;
            else _=scan.Exception;
        }

        if(_runningFallback is {} fallback && _ticks%4==0 && !fallback.Alive)
            _runningFallback=null;
        if(DisplayTarget!=previous)Changed?.Invoke();

        if(DisplayTarget is null && _runningScan is null &&
            (_lastScan==0||Stopwatch.GetElapsedTime(_lastScan).TotalSeconds>=4))
        {
            _lastScan=Stopwatch.GetTimestamp();
            _runningScan=Task.Run(()=>FindRunning().FirstOrDefault());
        }
    }
    internal GameTarget? CurrentTarget { get; private set; }
    internal GameTarget? LastTarget { get; private set; }
    internal string LastGame => LastTarget?.Title ?? "";
    internal string CurrentGame => CurrentTarget?.Title ?? "";
    internal event Action? Changed;
    internal event Action? ForegroundSampled;
    internal ForegroundGameTracker() { _foreground=(_,_,_,_,_,_,_)=>Sample();_timer.Tick+=(_,_)=>Sample(); }
    internal void SetEnabled(bool enabled)
    {
        if(enabled==_timer.Enabled)return;
        if(enabled)
        {
            LastTarget=null;CurrentTarget=null;_runningFallback=null;_lastScan=0;_process=0;
            _hook=SetWinEventHook(3,3,0,_foreground,0,0,0); // Foreground change; timer is the bounded fallback.
            _timer.Start();Sample();Changed?.Invoke();
        }
        else { _timer.Stop();if(_hook!=0){UnhookWinEvent(_hook);_hook=0;}CurrentTarget=LastTarget=_runningFallback=null;_process=0;Changed?.Invoke(); }
    }
    internal static string Identify(string name,string path,string description="")
    {
        if(name.Equals("cod",StringComparison.OrdinalIgnoreCase))return "Call of Duty";
        if(name.Length>2&&name.StartsWith("FC",StringComparison.OrdinalIgnoreCase)&&name.Skip(2).All(char.IsDigit))return "EA Sports "+name.ToUpperInvariant();
        var known=name.ToLowerInvariant() switch{"forhonor"=>"For Honor","afop"=>"Avatar: Frontiers of Pandora","projectzomboid64"=>"Project Zomboid","cs2"=>"Counter-Strike 2","dota2"=>"Dota 2","rocketleague"=>"Rocket League","fortniteclient-win64-shipping"=>"Fortnite","valorant-win64-shipping"=>"VALORANT","r5apex"=>"Apex Legends",_=>""};
        if(known.Length>0)return known;
        if(new[]{"steam","steamwebhelper","epicgameslauncher","eadesktop","riotclientservices","battle.net","unitycrashhandler64","crashreportclient","easyanticheat","easyanticheat_eos","beservice"}.Contains(name,StringComparer.OrdinalIgnoreCase))return "";
        if(!new[]{"steamapps\\common\\","Epic Games\\","EA Games\\","XboxGames\\","Riot Games\\","Battle.net\\"}.Any(part=>path.Contains(part,StringComparison.OrdinalIgnoreCase)))return "";
        var title=string.IsNullOrWhiteSpace(description)?name:description.Trim();return title.Length>60?title[..60]:title;
    }

    internal static GameTarget[] FindRunning()
    {
        var result=new List<GameTarget>();
        foreach(var process in Process.GetProcesses())using(process)
        { var target=Read(process);if(target is not null)result.Add(target); }
        return result.OrderByDescending(game=>game.Started).ToArray();
    }
    private static GameTarget? Read(Process process)
    {
        try
        {
            if(process.MainWindowHandle==0)return null;
            var name=process.ProcessName;var title=Identify(name,"");
            if(title.Length==0)
            {var path=process.MainModule?.FileName??"";title=Identify(name,path);if(title.Length>0)title=Identify(name,path,FileVersionInfo.GetVersionInfo(path).FileDescription??"");}
            if(title.Length==0)return null;
            var executable="";
            try{executable=process.MainModule?.FileName??"";}
            catch(Exception error) when(error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException or IOException or UnauthorizedAccessException or System.Security.SecurityException){}
            return new(process.Id,process.StartTime,title){ExecutablePath=executable,WindowHandle=process.MainWindowHandle};
        }
        catch(Exception error) when(error is ArgumentException or InvalidOperationException or IOException or System.ComponentModel.Win32Exception or NotSupportedException or UnauthorizedAccessException or System.Security.SecurityException){return null;}
    }
    private static bool IsTargetAliveFast(GameTarget target) =>
        target.WindowHandle != 0 ? IsWindow(target.WindowHandle) : target.Alive;

    private CachedProcessInfo ResolveProcessInfo(uint id)
    {
        if (id == 0) return new(null, "Desktop", null);
        if (_pidCache.TryGetValue(id, out var cached) && (cached.Target is null || IsTargetAliveFast(cached.Target)))
            return cached;
        GameTarget? target = null;
        var application = "Desktop";
        string? executable = null;
        try
        {
            using var process = Process.GetProcessById((int)id);
            target = Read(process);
            executable = target?.ExecutablePath;
            var name = process.ProcessName;
            if (!new[] { "explorer", "shellexperiencehost", "startmenuexperiencehost" }.Contains(name, StringComparer.OrdinalIgnoreCase))
                application = name;
            if (application != "Desktop" && string.IsNullOrEmpty(executable))
                executable = process.MainModule?.FileName;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or UnauthorizedAccessException) { }
        if (application.Length > 60) application = application[..60];
        var info = new CachedProcessInfo(target, application, executable);
        if (_pidCache.Count >= 64) _pidCache.Clear();
        _pidCache[id] = info;
        return info;
    }

    private void Sample()
    {
        if(!_timer.Enabled)return;
        var changed=false;
        if(++_ticks%4==0 && LastTarget is{} last && !IsTargetAliveFast(last)){_pidCache.Remove((uint)last.Id);LastTarget=null;changed=true;_history.EndGame(last.Title);}
        if(_ticks%4==0&&LastTarget is{} running)
        {
            if (running.WindowHandle != 0)
            {
                if (IsIconic(running.WindowHandle)) _history.EndGame(running.Title);
            }
            else
            {
                try{using var process=Process.GetProcessById(running.Id);if(IsIconic(process.MainWindowHandle))_history.EndGame(running.Title);}
                catch(Exception error)when(error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){}
            }
        }
        var window=GetForegroundWindow();var monitor=MonitorFromWindow(window,2);
        GetWindowThreadProcessId(window,out var id);
        if(id!=_process || window!=_window || monitor!=_monitor || CurrentTarget is{} current && !IsTargetAliveFast(current))
        {
            if(window==_window&&monitor!=_monitor&&_monitor!=0)_history.Record(new(RecordedApplicationHistory.Now,_monitor,"","Desktop"));
            _process=id;_window=window;_monitor=monitor;
            var info = ResolveProcessInfo(id);
            if(monitor!=0)_history.Record(new(RecordedApplicationHistory.Now,monitor,info.Target?.Title??"",info.Application,info.Executable));
            if(CurrentTarget!=info.Target){CurrentTarget=info.Target;changed=true;}
            if(info.Target is not null && LastTarget!=info.Target){LastTarget=info.Target;changed=true;}
        }
        ForegroundSampled?.Invoke();
        if(changed)Changed?.Invoke();
        PollRunningGame();
    }
    public void Dispose(){_timer.Stop();if(_hook!=0)UnhookWinEvent(_hook);_hook=0;_timer.Dispose();}
}
