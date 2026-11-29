using System.Diagnostics;
using InstantReplay.Tray;

internal sealed class UiDispatchProbe : IMessageFilter, IDisposable
{
    private readonly Func<bool> _moving;
    private readonly string _path;
    private long _last;
    private bool _wasMoving;
    private string _previous="";
    private readonly List<string> _stalls=[];
    internal UiDispatchProbe(UiTransition transition,string path)
    { _moving=()=>transition.Animating;_path=path;Application.AddMessageFilter(this); }
    public bool PreFilterMessage(ref Message message)
    {
        var now=Stopwatch.GetTimestamp();var moving=_moving();
        if(_last!=0 && (_wasMoving||moving))
        {
            var elapsed=Stopwatch.GetElapsedTime(_last,now).TotalMilliseconds;
            if(elapsed>35)_stalls.Add($"{_previous}: {elapsed:F1} ms to next message; motion {_wasMoving}->{moving}");
        }
        _last=now;_wasMoving=moving;
        var control=Control.FromHandle(message.HWnd);
        _previous=$"0x{message.Msg:X4} {control?.GetType().Name}/{control?.Name}";
        return false;
    }
    public void Dispose() { Application.RemoveMessageFilter(this);File.WriteAllLines(_path,_stalls); }
}
