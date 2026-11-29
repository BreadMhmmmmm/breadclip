using InstantReplay.Poc;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

internal sealed class DisplaySelectionPanel : UserControl
{
    internal event Action? Applied;
    internal event Action? Cancelled;
    private readonly List<(Display Display, ModernCheckBox Check)> _screens = [];
    internal Display[] SelectedDisplays => _screens.Where(item => item.Check.Checked).Select(item => item.Display).ToArray();
    internal event Action? SelectionChanged;
    internal DisplaySelectionPanel(TrayApplicationContext context)
        : this(context.AvailableDisplays(), context.SelectedDisplays.Select(display => display.Name)) { }
    internal DisplaySelectionPanel(IEnumerable<Display> displays, IEnumerable<string> selectedNames, bool setup = false)
    {
        Name = "ChooseRecordingScreens"; Size = new(660,480);
        AutoScaleMode = AutoScaleMode.Dpi;
        var available = displays.ToArray(); var selected = selectedNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var body = new SmoothPanel { Dock = DockStyle.Fill, Padding = new(0) }; var stack = new SectionStack {Padding=Padding.Empty}; var section = new FormSection(setup ? "" : "Recording displays") { DrawSurface = false };
        if (!setup) section.Note("Select screens to record. Each saves a separate clip. Applying clears unsaved history.");
        var map=new GlassPanel {Height=setup ? 224 : 220,Dock=DockStyle.Fill,Name="DisplayMap"};section.Full(map);
        var screenBounds=available.Select(d=>Screen.AllScreens.FirstOrDefault(s=>string.Equals(s.DeviceName,d.Name,StringComparison.OrdinalIgnoreCase))?.Bounds??new Rectangle(0,0,d.Width,d.Height)).ToArray();
        var union=screenBounds.Aggregate(Rectangle.Empty,(a,b)=>a.IsEmpty?b:Rectangle.Union(a,b));
        var monitorButtons=new List<RoundedButton>();
        void Arrange(){if(union.IsEmpty)return;var scale=Math.Min((map.Width-32d)/union.Width,(map.Height-36d)/union.Height);for(var i=0;i<monitorButtons.Count;i++){var rect=screenBounds[i];monitorButtons[i].SetBounds((int)((map.Width-union.Width*scale)/2+(rect.X-union.X)*scale)+3,(int)((map.Height-union.Height*scale)/2+(rect.Y-union.Y)*scale)+3,Math.Max(30,(int)(rect.Width*scale)-6),Math.Max(30,(int)(rect.Height*scale)-6));}}
        map.Resize+=(_,_)=>Arrange();
        var footer = new GlassFlow { Dock = DockStyle.Bottom, Height = 60, FlowDirection = FlowDirection.RightToLeft, Padding = new(12) };
        var apply = new RoundedButton("Apply screens", true); var cancel = new RoundedButton("Cancel");
        foreach (var display in available)
        {
            var check = new ModernCheckBox { Text = $"{display.Name.Replace(@"\\.\", "")}  ·  {display.Width} × {display.Height}", Checked = selected.Contains(display.Name), Margin = setup ? new Padding(2, 1, 2, 1) : new Padding(3), AutoSize = false, Height = setup ? 28 : 42, Dock = DockStyle.Fill };
            _screens.Add((display, check));
            var number=System.Text.RegularExpressions.Regex.Match(display.Name,@"\d+$").Value;
            var monitor=new RoundedButton(number){Name="Monitor"+number,AccessibleName="Record display "+number,AccessibleDescription=check.Text,AutoSize=false,MinimumSize=Size.Empty,Emphasized=check.Checked,Outlined=true};
            if (setup)
                monitor.WithIcon("\uE7F4", true).IconPainter = (graphics, bounds, color) =>
                {
                    var center = new Rectangle(bounds.Left + (bounds.Width - 27) / 2, bounds.Top + (bounds.Height - 27) / 2, 27, 27);
                    AppIcons.Draw(graphics, "\uE7F4", center, color);
                    if (check.Checked)
                        AppIcons.Draw(graphics, "\uE73E", new Rectangle(bounds.Right - 22, bounds.Bottom - 22, 15, 15), color);
                };
            monitor.Click+=(_,_)=>check.Checked=!check.Checked;
            check.CheckedChanged+=(_,_)=>{apply.Enabled=SelectedDisplays.Length>0;monitor.Emphasized=check.Checked;monitor.Invalidate();monitor.AccessibleDescription=check.Text+(check.Checked?" · Selected":" · Not selected");SelectionChanged?.Invoke();};
            monitorButtons.Add(monitor); map.Controls.Add(monitor);
            if (setup) { check.Visible = false; map.Controls.Add(check); }
            else section.Full(check);
        }
        apply.Enabled = SelectedDisplays.Length > 0; stack.Controls.Add(section); footer.Dock=DockStyle.None;footer.Height=56;footer.Padding=new(0,8,0,0);footer.Controls.AddRange([apply,cancel]);section.Margin=Padding.Empty;
        if (setup) { Controls.Add(stack); footer.Dispose(); body.Dispose(); }
        else { section.Full(footer); body.Controls.Add(stack); Controls.Add(body); }
        apply.Click+=(_,_)=>Applied?.Invoke();cancel.Click+=(_,_)=>Cancelled?.Invoke(); WindowTheme.Apply(this);section.BlendSurroundWithParent=true;BackColor=WindowTheme.Surface;body.BackColor=WindowTheme.Surface;stack.BackColor=WindowTheme.Surface;
    }
}

internal sealed class ReplayDurationPanel : UserControl
{
    internal event Action? Applied;
    internal event Action? Cancelled;
    private readonly DurationWheel _hours = new("Hours","hr",24);
    private readonly DurationWheel _minutes = new("Minutes","min",59);
    private readonly DurationWheel _seconds = new("Seconds","sec",59);
    internal int Seconds => (int)(_hours.Value * 3600 + _minutes.Value * 60 + _seconds.Value);
    internal ReplayDurationPanel(TrayApplicationContext context, (string Name,int Seconds)[]? presets=null, Func<int, (long Bytes, int Screens)>? estimateReplay = null)
    {
        Name="CustomReplayDuration"; Size=new(550,480);
        AutoScaleMode=AutoScaleMode.Dpi;
        _hours.Value=context.ReplaySeconds/3600; _minutes.Value=context.ReplaySeconds%3600/60; _seconds.Value=context.ReplaySeconds%60;
        var body=new GlassPanel { Dock=DockStyle.Fill, Padding=Padding.Empty }; var stack=new SectionStack {Padding=Padding.Empty}; var section=new FormSection("Clip duration"){DrawSurface=false};
        if(presets is not null)
        {
            var choices=new GlassFlow{Height=84,Dock=DockStyle.Fill,WrapContents=true};
            foreach(var preset in presets)
            {
                var option=new RoundedButton(preset.Name){AutoSize=false,Size=new(148,34),MinimumSize=Size.Empty,Margin=new(0,0,8,6)};
                option.Click+=(_,_)=>{_hours.Value=preset.Seconds/3600;_minutes.Value=preset.Seconds%3600/60;_seconds.Value=preset.Seconds%60;Applied?.Invoke();};choices.Controls.Add(option);
            }
            section.Full(choices);section.Note("Or set a custom time below.");
        }
        var wheels = new GlassLayout { Height=182, MinimumSize=new Size(0,182),
            Anchor=AnchorStyles.Left|AnchorStyles.Right, ColumnCount=3, RowCount=1 };
        for (var column=0;column<3;column++) wheels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        wheels.Controls.Add(_hours,0,0); wheels.Controls.Add(_minutes,1,0); wheels.Controls.Add(_seconds,2,0);
        section.Full(wheels);
        var estimateText = "";
        var estimate = new ControlFace((graphics, bounds) => DockText.Draw(graphics, estimateText,
            Font, bounds, WindowTheme.Secondary, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis))
        {
            Name = "DurationEstimate", Dock = DockStyle.None, Height = 26,
            MinimumSize = new Size(280, 26), Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 14, 0, 6), AccessibleRole = AccessibleRole.StaticText
        };
        section.Full(estimate);

        var footer=new GlassFlow { Dock=DockStyle.Bottom,Height=60,FlowDirection=FlowDirection.RightToLeft,Padding=new(12) };
        var apply=new RoundedButton("Set duration",true); var cancel=new RoundedButton("Cancel");
        void Update()
        {
            apply.Enabled=Seconds is >=1 and <=ReplayDuration.MaximumSeconds;
            var seconds = Math.Max(1, Seconds);
            var screens = context.GameFocus ? 1 : Math.Max(1, context.SelectedDisplays.Count);
            var (bytes, count) = estimateReplay?.Invoke(seconds) ??
                (RecorderWindow.EstimatedReplayBytes(context.Quality, context.FrameRate, seconds,
                    1 + (context.CaptureMicrophone ? 1 : 0) + (context.DiscordConnected ? 1 : 0)) * screens, screens);
            estimateText = $"About {bytes / 1_000_000d:F0} MB total · {count} screen(s)";
            estimate.AccessibleName = estimateText;
            estimate.Invalidate();
        }
        _hours.ValueChanged+=(_,_)=>Update(); _minutes.ValueChanged+=(_,_)=>Update(); _seconds.ValueChanged+=(_,_)=>Update(); Update();
        stack.Controls.Add(section); body.Controls.Add(stack); footer.Dock=DockStyle.None;footer.Height=56;footer.Padding=new(0,8,0,0);footer.Controls.AddRange([apply,cancel]);section.Margin=Padding.Empty;section.Full(footer);Controls.Add(body); apply.Click+=(_,_)=>Applied?.Invoke();cancel.Click+=(_,_)=>Cancelled?.Invoke(); WindowTheme.Apply(this);section.BlendSurroundWithParent=true;BackColor=WindowTheme.Surface;body.BackColor=WindowTheme.Surface;stack.BackColor=WindowTheme.Surface;
    }
}
