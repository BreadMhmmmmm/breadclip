namespace InstantReplay.Tray;

// A compact tool card: native keyboard controls inside an animated clipped body.
internal sealed class EditorToolGroup : GlassPanel
{
    private readonly RoundedButton _title;
    private readonly RoundedButton _toggle = new("Collapse tool group") { Borderless = true, AutoSize = false, MinimumSize = Size.Empty };
    private readonly GlassPanel _clip = new() { Margin = Padding.Empty };
    private readonly FlowLayoutPanel _body = new GlassFlow { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
    private readonly UiMotion _motion = new();
    private bool _expanded, _arranging;
    private Func<bool,Task>? _animateExpansion;
    private Task _expansion=Task.CompletedTask;
    internal Task Expansion=>_expansion;
    internal Control? HeaderValue=>_headerValue;
    internal IEnumerable<Control> BodyControls=>_body.Controls.Cast<Control>();
    internal bool MotionRunning=>_motion.Running||!_expansion.IsCompleted;
    internal int BodyHeight=>Math.Max(0,Height-Padding.Vertical-HeaderHeight);
    internal void AnimateWith(Func<bool,Task> animate)=>_animateExpansion=animate;
    private readonly Dictionary<Control,int> _controlWidths = [];
    private readonly Font _headerFont = new(UiFonts.Family,10,FontStyle.Bold);
    private readonly Font _sectionFont = new(UiFonts.Family,10,FontStyle.Bold);
    private Control? _headerValue;
    private readonly GlassLabel _subtitle = new() { AutoSize = false, ForeColor = WindowTheme.Secondary };
    private readonly GlassLabel _summary = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, ForeColor = WindowTheme.Secondary };
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool FlatSection { get; set; }
    // The rail already names this tool: no card, no header, always open.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Bare { get=>_bare; set { _bare=value; ShowHeader=!value; PerformLayout(); } }
    private bool _bare;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool ShowHeader { get; set; }=true;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color? SectionTint { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool HideWhenCollapsed { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Subtitle { get => _subtitle.Text; set { if(_subtitle.Text==value)return; _subtitle.Text = value; PerformLayout(); } }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Summary { get => _summary.Text; set { if(_summary.Text==value)return; _summary.Text = value; PerformLayout(); } }
    internal int HeaderHeight => !ShowHeader ? 0 : FlatSection ? string.IsNullOrEmpty(Subtitle) ? 44 : 60 : SectionTint is not null ? 30 : 36;
    internal int HeaderExtent => Padding.Top + HeaderHeight;
    private double _reveal;
    internal string Title { get; }
    internal bool Expanded => _expanded;
    internal event Action<EditorToolGroup>? ExpansionChanged;
    internal EditorToolGroup(string title, string glyph, IEnumerable<Control> controls, bool expanded)
    {
        Title = title; Name = "ToolGroup" + title.Replace(" ", "").Replace("&", ""); AccessibleName = title;
        Margin = new Padding(0, 0, 0, 12); Width = 270; Padding = new Padding(12, 4, 12, 8);
        _title = new RoundedButton(title) { Borderless=true, AutoSize = false, MinimumSize = Size.Empty, TextAlign = ContentAlignment.MiddleLeft };
        _title.Font = _headerFont; _title.WithIcon(glyph); _toggle.WithIcon("\uE76C", true); _toggle.MinimumSize = Size.Empty;
        _title.Click += (_, _) => SetExpanded(!_expanded); _toggle.Click += (_, _) => SetExpanded(!_expanded);
        _subtitle.Click += (_, _) => SetExpanded(!_expanded); _summary.Click += (_, _) => SetExpanded(!_expanded);
        _clip.Controls.Add(_body); Controls.AddRange([_title, _toggle, _clip, _subtitle, _summary]);
        foreach (var control in controls.ToArray()) { control.Margin=control is EditorToolGroup{HideWhenCollapsed:true}?Padding.Empty:control is Label?new(3,4,3,4):control is FlowLayoutPanel?new(0,3,0,6):new(3,3,3,6); _body.Controls.Add(control); }
        _expanded = expanded; _reveal = expanded ? 1 : 0;
        _body.Layout += (_, _) => { if (!_arranging && !_motion.Running) PerformLayout(); };
        SyncToggle(); PerformLayout();
    }
    internal void SetHeaderValue(Control value)
    {
        _headerValue=value;
        value.Dock=DockStyle.None;
        Controls.Add(value);
        PerformLayout();
    }
    internal void AddControl(Control control, bool first = false) { _body.Controls.Add(control); if(first)_body.Controls.SetChildIndex(control,0); PerformLayout(); }
    internal void SetExpanded(bool expanded, bool animate = true)
    {
        if (_bare) return;
        if (_expanded == expanded)
        {
            if (!animate) { _motion.Stop(); _reveal = expanded ? 1 : 0; PerformLayout(); }
            return;
        }
        if(animate&&Visible&&UiMotion.Enabled&&_animateExpansion is{} animateExpansion){_expansion=animateExpansion(expanded);return;}
        _expanded = expanded; if (!expanded && _clip.ContainsFocus) _title.Focus(); SyncToggle();
        ExpansionChanged?.Invoke(this);
        var from = _reveal;
        if (!animate || !Visible) { _motion.Stop(); _reveal = expanded ? 1 : 0; PerformLayout(); return; }
        _motion.Start(160, t => { _reveal = from + ((expanded ? 1 : 0) - from) * t; PerformLayout(); Parent?.PerformLayout(); });
    }
    private void SyncToggle()
    {
        _title.Emphasized=_expanded;
        _toggle.Text = (_expanded ? "Collapse " : "Expand ") + Title;
        _toggle.WithIcon(_expanded ? "\uE70D" : "\uE76C", true); _toggle.MinimumSize = Size.Empty;
        _title.AccessibleDescription = (_expanded ? "Expanded. " : "Collapsed. ") + "Click to " + (_expanded ? "hide" : "show") + " these controls.";
    }
    // Set only while the editor is being built on the UI thread; it lays groups out once afterwards.
    internal static bool DeferLayout;
    protected override void OnLayout(LayoutEventArgs e)
    {
        if (DeferLayout) return;
        if (_arranging || _title is null) return;
        _arranging = true;
        try
        {
            var width = Math.Max(1, Width - Padding.Horizontal);
            var summaryWidth = _headerValue is not null || !string.IsNullOrEmpty(Summary) ? 72 : 0;
            var headerVisible=ShowHeader&&(!HideWhenCollapsed || _expanded || _reveal>0);
            _title.Visible=_toggle.Visible=headerVisible;
            _title.StrongLabel = FlatSection || SectionTint is not null;
            _title.AccentTint = _toggle.AccentTint = FlatSection ? WindowTheme.Secondary : SectionTint;
            _title.Font = FlatSection ? _sectionFont : _headerFont;
            _title.SetBounds(Math.Max(0,Padding.Left - 4), Padding.Top + (FlatSection ? 4 : 0), Math.Max(1, width - 24 - summaryWidth), FlatSection?34:HeaderHeight);
            _subtitle.Visible = headerVisible && FlatSection && !string.IsNullOrEmpty(Subtitle);
            _subtitle.ForeColor = _summary.ForeColor = WindowTheme.Secondary;
            _subtitle.SetBounds(Padding.Left + 36, Padding.Top + 35, Math.Max(1, width - 40), 20);
            _summary.Visible = headerVisible && summaryWidth > 0 && _headerValue is null;
            if(_headerValue is {} value){value.Visible=headerVisible;value.SetBounds(Width-Padding.Right-28-summaryWidth,Padding.Top,summaryWidth,HeaderHeight);}
            _summary.SetBounds(Width - Padding.Right - 28 - summaryWidth, Padding.Top, summaryWidth, HeaderHeight);
            _toggle.SetBounds(Width - Padding.Right - 26, Padding.Top + (FlatSection?4:(HeaderHeight-28)/2), 26, 28);
            void Constrain(Control parent)
            {
                foreach (Control child in parent.Controls)
                {
                    var available = Math.Max(1, width - child.Margin.Horizontal);
                    // A zero maximum height collapses fixed-size native labels.
                    // Only wrapping labels should have their preferred size constrained.
                    if (child is Label { AutoSize: true } label) label.MaximumSize = new(available, 0);
                    if (child is FlowLayoutPanel flow)
                    {
                        flow.MaximumSize=new(available,0);
                        if(flow.Controls.OfType<FilterPresetButton>().Any()){flow.MinimumSize=new(available,0);flow.Width=available;}
                        Constrain(flow);
                    }
                    if(child is FilterPresetButton)continue;
                    if(parent==_body && child is SoundPadGrid or FramedTextBox or ColourChoices or ShareOutputSummary or EditorActionButton or RoundedButton{PaneAction:true}){child.Width=available;continue;}
                    if(parent==_body && child is TrackBar or NavigationSidebar or CaptionTranscriptPreview){child.Width=available;continue;}
                    if(child is EditorToolGroup nested){nested.Width=available;continue;}
                    if(child is TableLayoutPanel table){table.Width=available;continue;}
                    if(child is EditorToolPair pair){pair.Width=available;continue;}
                    if(parent==_body && child is ComboBox or ListBox) child.Width=available;
                    else if (child is not Label { AutoSize: true } && child is not FlowLayoutPanel)
                    { if (!_controlWidths.TryGetValue(child,out var desired)) _controlWidths[child] = desired = child.Width; child.Width = Math.Min(desired,available); }
                }
            }
            Constrain(_body);
            _body.MinimumSize = _body.MaximumSize = new(width, 0); _body.Width = width; _body.PerformLayout();
            var bodyHeight = _body.GetPreferredSize(new(width, 0)).Height;
            var visible = (int)Math.Round(bodyHeight * _reveal);
            _clip.SetBounds(Padding.Left, HeaderExtent, width, visible); _clip.Visible = visible > 0;
            Height = HideWhenCollapsed && !_expanded && _reveal == 0 ? 0 : HeaderExtent + visible + Padding.Bottom;
        }
        finally { _arranging = false; }
        base.OnLayout(e);
    }
    internal void PaintSurface(Graphics graphics)
    {
        WindowTheme.PaintCanvas(graphics,this,Parent?.BackColor??WindowTheme.Surface);
        PaintCardSurface(graphics,ClientRectangle);
    }
    internal void PaintCardSurface(Graphics graphics,Rectangle bounds)
    {
        if(_bare)return;
        graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Default;
        if (FlatSection)
        {
            using var divider = new Pen(WindowTheme.Border);
            graphics.DrawLine(divider, bounds.Left+Padding.Left, bounds.Top+.5f, bounds.Right-Padding.Right, bounds.Top+.5f);
            return;
        }
        using(var outline=WindowTheme.Round(new RectangleF(bounds.X+.5f,bounds.Y+.5f,Math.Max(1,bounds.Width-2),Math.Max(1,bounds.Height-2)),11f))
        {
            var tint = SectionTint ?? WindowTheme.Accent;
            var fillColor = WindowTheme.Blend(WindowTheme.Surface, tint, _expanded ? (WindowTheme.Light ? .04 : .055) : (WindowTheme.Light ? .015 : .02));
            var borderColor = WindowTheme.Blend(WindowTheme.Border, tint, _expanded ? .34 : .16);
            using var fill=new SolidBrush(fillColor);
            using var border=new Pen(borderColor, _expanded ? 1.1f : 1f);
            graphics.FillPath(fill,outline);graphics.DrawPath(border,outline);
            if (ShowHeader && (!HideWhenCollapsed || _expanded || _reveal > 0) && bounds.Height > Padding.Top + 10f)
            {
                var maxBarH = Math.Max(0f, bounds.Height - Padding.Top - 6f);
                var barH = Math.Min(Math.Max(10f, HeaderHeight - 10f), maxBarH);
                if (barH >= 6f)
                {
                    var barRect = new RectangleF(bounds.X + 4.5f, bounds.Y + Padding.Top + (Math.Min(HeaderHeight, bounds.Height - Padding.Top) - barH) / 2f, 3f, barH);
                    using var barPath = WindowTheme.Round(barRect, 1.5f);
                    using var barBrush = new SolidBrush(Color.FromArgb(_expanded ? 230 : 105, tint));
                    graphics.FillPath(barBrush, barPath);
                }
            }
            if (_expanded && ShowHeader && _reveal > .15 && bounds.Height > HeaderExtent + 6)
            {
                var y = bounds.Y + HeaderExtent - 2f;
                using var sep = new Pen(Color.FromArgb((int)(110 * _reveal), WindowTheme.Blend(WindowTheme.Border, WindowTheme.EdgeLight, .45)));
                graphics.DrawLine(sep, bounds.Left + Padding.Left, y, bounds.Right - Padding.Right, y);
            }
        }


    }
    protected override void OnPaintBackground(PaintEventArgs e) => PaintSurface(e.Graphics);
    protected override void Dispose(bool disposing) { if (disposing) { _motion.Dispose(); _headerFont.Dispose(); _sectionFont.Dispose(); } base.Dispose(disposing); }
}
