using System.Diagnostics;
using System.Drawing.Drawing2D;
namespace InstantReplay.Tray;

// Samples the existing recorder only; never opens a second microphone or records PCM.
internal sealed class MicrophoneMeter : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool FollowTheme { get; init; }
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 33 };
    private Func<float>? _sample;
    private Func<bool>? _active;
    private Form? _owner;
    private double _display;
    private long _lastTick;
    internal double DisplayedLevel => _display;
    internal bool Sampling => _clock.Enabled;
    internal MicrophoneMeter()
    {
        Name="RecordingMicrophoneMeter";AccessibleName="Recording microphone level";AccessibleRole=AccessibleRole.ProgressBar;TabStop=false;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        _clock.Tick+=(_,_)=>Sample();
    }
    internal void SetSource(Func<float> sample,Func<bool> active){_sample=sample;_active=active;RefreshActivity();}
    internal static double Extent(float amplitude)=>!float.IsFinite(amplitude)||amplitude<=.001f?0:Math.Clamp((20*Math.Log10(Math.Min(1,amplitude))+60)/60,0,1);
    internal void RefreshActivity()
    {
        if(IsDisposed||Disposing)return;
        var active=_active?.Invoke()==true;
        if(!active){_display=0;Invalidate();}
        var description=active?"Level of the selected microphone after its recording volume.":"Starts with microphone recording. No additional microphone stream is opened.";
        if(AccessibleDescription!=description)AccessibleDescription=description;
        var owner=FindForm();
        if(owner!=_owner)
        {
            if(_owner is not null){_owner.Resize-=OwnerChanged;_owner.VisibleChanged-=OwnerChanged;_owner.Activated-=OwnerChanged;_owner.Deactivate-=OwnerChanged;}
            _owner=owner;
            if(owner is not null){owner.Resize+=OwnerChanged;owner.VisibleChanged+=OwnerChanged;owner.Activated+=OwnerChanged;owner.Deactivate+=OwnerChanged;}
        }
        var running=active&&UiFrameClock.Foreground&&IsHandleCreated&&Visible&&owner is{Visible:true,WindowState:not FormWindowState.Minimized};
        if(running&&!_clock.Enabled){_lastTick=Stopwatch.GetTimestamp();_clock.Start();}
        else if(!running){_clock.Stop();if(_display!=0){_display=0;Invalidate();}}
    }
    private void OwnerChanged(object? sender,EventArgs e)=>RefreshActivity();
    private void Sample()
    {
        RefreshActivity();if(!_clock.Enabled)return;
        var target=Extent(_sample?.Invoke()??0);var now=Stopwatch.GetTimestamp();
        var elapsed=Math.Min(.25,Stopwatch.GetElapsedTime(_lastTick,now).TotalSeconds);_lastTick=now;
        var next=target>=_display?target:target+(_display-target)*Math.Exp(-elapsed/.16);
        if(Math.Abs(next-_display)<.002&&next>.002)return;
        _display=next<.002?0:next;Invalidate();
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);RefreshActivity();}
    protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(_clock is not null)RefreshActivity();}
    protected override void OnParentChanged(EventArgs e){base.OnParentChanged(e);if(_clock is not null)RefreshActivity();}
    protected override void OnHandleDestroyed(EventArgs e){_clock.Stop();base.OnHandleDestroyed(e);}
    protected override void OnPaintBackground(PaintEventArgs e)=>WindowTheme.PaintCanvas(e.Graphics,this,Parent?.BackColor??WindowTheme.Surface);
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);if(Width<2||Height<2)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        // One horizontal signal, like a microphone test meter. Separate blocks
        // make quiet speech readable without implying independent channels.
        const int segments=24;
        var gap=2f*DeviceDpi/96f;
        var width=(ClientSize.Width-gap*(segments-1))/segments;
        if(width<=0)return;
        var height=Math.Max(1,ClientSize.Height-2f);
        for(var segment=0;segment<segments;segment++)
        {
            var lit=_display>=(segment+.5)/segments;
            var colour=!lit?WindowTheme.ProgressTrack:segment>=22?Color.FromArgb(235,120,112)
                :FollowTheme||segment>=18||DashboardWidgetSurface.Toaster?WindowTheme.Accent:Color.FromArgb(100,204,166);
            using var fill=new SolidBrush(colour);
            using var block=WindowTheme.Round(new RectangleF(segment*(width+gap),1,width,height),Math.Min(1.5f,width/2));
            g.FillPath(fill,block);
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){_clock.Dispose();if(_owner is not null){_owner.Resize-=OwnerChanged;_owner.VisibleChanged-=OwnerChanged;_owner.Activated-=OwnerChanged;_owner.Deactivate-=OwnerChanged;}}
        base.Dispose(disposing);
    }
}
