namespace InstantReplay.Tray;

internal sealed partial class WaveformTimeline
{
    private VolumePopover? _volumePopup;
    private ModernSlider? _volumeSlider;
    private Label? _volumeValue;
    private RoundedButton? _volumeMute;
    private int _volumeStream = -1;

    private void ShowVolumePopup(int stream, Control anchor)
    {
        if (!Enabled || !_audioVisible || !_audioExpanded) return;
        if (_volumePopup?.Visible == true && _volumeStream == stream) { CloseVolumePopup(); return; }
        CloseVolumePopup();
        var track = _tracks.First(t => t.Stream == stream);
        _volumeStream = stream;
        var body = new VolumeCard { Name = "TrackVolumePopup", Size = new(264, 150), Padding = new(16), BackColor = WindowTheme.TimelineSurface, Font = UiFonts.Default };
        var title = new GlassLabel { Text = ShortAudioName(track.Name) + " volume", Bounds = new(16, 10, 176, 26), ForeColor = WindowTheme.TimelineText, Font = _sourceNameFont };
        _volumeValue = new GlassLabel { Bounds = new(190, 10, 58, 26), TextAlign = ContentAlignment.MiddleRight, ForeColor = EditorTrackColors.TimelineSource(track.Name) };
        _volumeSlider = new ModernSlider { Name = "PopupTrackGain", Minimum = 0, Maximum = InstantReplay.Poc.Audio.AudioMixSettings.MaximumPercent, Value = (int)Math.Round(_gains[stream]*100),
            AutoSize = false, TickStyle = TickStyle.None, Bounds = new(12, 45, 240, 28), AccessibleName = ShortAudioName(track.Name) + " volume percent", TimelineSurface = true };
        var scale = new TableLayoutPanel { Bounds = new(17,75,233,20), ColumnCount = 3, Margin = Padding.Empty };
        foreach (var text in new[]{"0%","200%","400%"})
        {
            scale.ColumnStyles.Add(new(SizeType.Percent,100f/3));
            scale.Controls.Add(new GlassLabel{Text=text,Dock=DockStyle.Fill,BackColor=WindowTheme.TimelineSurface,ForeColor=WindowTheme.TimelineSecondary,TextAlign=text=="0%"?ContentAlignment.MiddleLeft:text=="400%"?ContentAlignment.MiddleRight:ContentAlignment.MiddleCenter,Margin=Padding.Empty});
        }
        _volumeMute = new RoundedButton("Mute") { Name = "PopupMuteTrack", AutoSize = false, Bounds = new(16, 105, 232, 32) };
        body.Controls.AddRange([title, _volumeValue, _volumeSlider, scale, _volumeMute]);
        WindowTheme.Apply(body);
        body.BackColor = WindowTheme.TimelineSurface;title.ForeColor=WindowTheme.TimelineText;
        foreach(Control child in body.Controls)WindowTheme.Apply(child);
        title.BackColor=WindowTheme.TimelineSurface;title.ForeColor=WindowTheme.TimelineText;
        _volumeValue!.BackColor=WindowTheme.TimelineSurface;_volumeValue.ForeColor=EditorTrackColors.TimelineSource(track.Name);
        _volumeSlider!.BackColor=WindowTheme.TimelineSurface;
        foreach(var label in scale.Controls.OfType<Label>()){label.BackColor=WindowTheme.TimelineSurface;label.ForeColor=WindowTheme.TimelineSecondary;}
        _volumeMute!.CanvasColor=WindowTheme.TimelineSurface;_volumeMute.SurfaceOwner=this;
        var popup = new VolumePopover { TopMost = FindForm()?.TopMost == true, Font = UiFonts.Default,BackColor=WindowTheme.TimelineSurface,
            AccessibleName = ShortAudioName(track.Name) + " volume" };
        popup.Controls.Add(body);body.Location=new(2,2);
        _volumePopup = popup;
        popup.FormClosed += (_,_) => { if(_volumePopup==popup)ClearVolumeReferences(); };
        _volumeSlider.ValueChanged += (_, _) => SetTrackGain(stream, _volumeSlider.Value / 100d);
        _volumeMute.Click += (_, _) => ToggleTrackMute(stream);
        SyncVolumePopup(stream, _volumeSlider.Value);
        popup.ShowAt(anchor);
        _volumeSlider.Focus();
        popup.Update();
    }
    private void SyncVolumePopup(int stream, int value)
    {
        if (_volumeStream != stream || _volumeSlider is null) return;
        if (_volumeSlider.Value != value) _volumeSlider.Value = value;
        _volumeValue!.Text = $"{value}%";
        _volumeMute!.Text = value == 0 ? "Unmute" : "Mute";
        _volumeMute.WithIcon(value == 0 ? "\uE74F" : "\uE767");
    }
    private void ClearVolumeReferences()
    { _volumePopup = null; _volumeSlider = null; _volumeValue = null; _volumeMute = null; _volumeStream = -1; }
    private void CloseVolumePopup()
    { var popup = _volumePopup; ClearVolumeReferences(); popup?.Dispose(); }
    protected override void OnVisibleChanged(EventArgs e) { if (!Visible) CloseVolumePopup(); base.OnVisibleChanged(e); }
    protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) CloseVolumePopup(); base.OnEnabledChanged(e); }

    private sealed class VolumeCard : GlassPanel
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var shape=WindowTheme.Round(new Rectangle(1,1,Width-3,Height-3),11);
            using var edge=new Pen(WindowTheme.TimelineBorder,1);e.Graphics.DrawPath(edge,shape);
        }
    }

    // An owned native form keeps focus, keyboard input and z-order together.
    // Deactivation dismisses the card when the user returns to the editor.
    private sealed class VolumePopover : Form
    {
        internal VolumePopover()
        {
            Name="TrackVolumePopover";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
            StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new(268,164);BackColor=WindowTheme.TimelineSurface;
            Deactivate+=(_,_)=>Close();
        }
        internal void ShowAt(Control anchor)
        {
            var at=anchor.PointToScreen(new(anchor.Width/2-Width/2,-Height-5));
            var area=Screen.FromControl(anchor).WorkingArea;
            Location=new(Math.Clamp(at.X,area.Left,Math.Max(area.Left,area.Right-Width)),Math.Clamp(at.Y,area.Top,Math.Max(area.Top,area.Bottom-Height)));
            Show(anchor.FindForm());
        }
        protected override bool ProcessCmdKey(ref Message m,Keys keys)
        {if(keys==Keys.Escape){Close();return true;}return base.ProcessCmdKey(ref m,keys);}
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);if(Width<24||Height<24)return;
            using var shape=Outline(Size);var old=Region;Region=new Region(shape);old?.Dispose();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var shape=Outline(Size);using var pen=new Pen(WindowTheme.TimelineBorder,1);e.Graphics.DrawPath(pen,shape);
        }
        private static System.Drawing.Drawing2D.GraphicsPath Outline(Size size)
        {
            var w=size.Width-1;var h=size.Height-11;const int d=22;
            var p=new System.Drawing.Drawing2D.GraphicsPath();
            p.AddArc(0,0,d,d,180,90);p.AddArc(w-d,0,d,d,270,90);p.AddArc(w-d,h-d,d,d,0,90);
            p.AddLine(w-d/2,h,w/2+9,h);p.AddLine(w/2+9,h,w/2,h+9);p.AddLine(w/2,h+9,w/2-9,h);
            p.AddArc(0,h-d,d,d,90,90);p.CloseFigure();return p;
        }
    }
}
