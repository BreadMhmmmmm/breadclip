using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// Keep the native dropdown, keyboard navigation and accessibility provider.
internal sealed class ModernComboBox : ComboBox
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool HoverGrow { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color? AccentTint { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string? LeadingIcon {get;set;}
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<object, Bitmap?>? ItemArtwork { get; set; }
    private Color Accent=>AccentTint is {} tint?EditorTrackColors.OnSurface(tint):WindowTheme.Accent;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<object, string>? CompactText { get; set; }
    internal string DisplaySelection => SelectedItem is null ? Text : CompactText?.Invoke(SelectedItem) ?? GetItemText(SelectedItem) ?? "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Embedded { get; set; }
    internal void CoverNativeFrame(Control parent, bool embedded = true)
    {
        Embedded = embedded; _face.Parent = parent; _face.Dock = DockStyle.None;
        void Align() { _face.Bounds = Bounds; _face.BringToFront(); }
        LocationChanged += (_, _) => Align(); SizeChanged += (_, _) => Align(); Align();
    }
    private ComboPopupSurface? _popup;
    private readonly ControlFace _face;
    private readonly UiMotion _selectionMotion = new();
    private readonly UiMotion _hoverMotion = new();
    private double _hover;
    private readonly UiMotion _openMotion = new();
    private double _open;
    private int _selectionUpdateDepth;
    private int _baseDropDownHeight = 280;
    private int _lastScaledDropDownHeight;
    private bool _dropDownScaleReady;
    private bool _scaleMetricsEnabled;
    internal IDisposable DeferSelectionAnimation()
    { _selectionUpdateDepth++;FinishSelectionTransition();return new SelectionUpdate(this); }
    private sealed class SelectionUpdate(ModernComboBox owner):IDisposable
    { public void Dispose(){owner._selectionUpdateDepth=Math.Max(0,owner._selectionUpdateDepth-1);owner._lastSelection=owner.DisplaySelection;owner.FinishSelectionTransition();} }
    private string _lastSelection = "", _oldSelection = "";
    private double _selectionProgress = 1;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action? PickerRequested { get; set; }
    internal ModernComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed; FlatStyle = FlatStyle.Flat;
        ItemHeight = 32; IntegralHeight = false; DropDownHeight = 280;
        Margin = new Padding(3); BackColor = WindowTheme.Input; ForeColor = WindowTheme.Text;
        _face = new ControlFace(DrawFace) { Cursor = Cursors.Hand };
        Controls.Add(_face); _face.BringToFront();
        _face.MouseDown += (_, args) => { if (args.Button == MouseButtons.Left) { Focus(); if(PickerRequested is {} picker)picker();else DroppedDown = !DroppedDown; } };
        _face.MouseEnter += (_, _) => Hover(1); _face.MouseLeave += (_, _) => Hover(0);
        _scaleMetricsEnabled = true;
    }
    private void ApplyUiScale()
    {
        if (!_dropDownScaleReady)
        {
            _baseDropDownHeight = DropDownHeight;
            _dropDownScaleReady = true;
        }
        else if (DropDownHeight != _lastScaledDropDownHeight)
        {
            // Keep explicit per-picker heights as the logical baseline, then
            // scale them from that baseline on subsequent viewport changes.
            _baseDropDownHeight = DropDownHeight;
        }

        var itemHeight = UiScale.Px(32, 24);
        if (ItemHeight != itemHeight) ItemHeight = itemHeight;

        var dropDownHeight = UiScale.Px(_baseDropDownHeight, Math.Max(160, (int)Math.Round(_baseDropDownHeight * .75f)));
        if (DropDownHeight != dropDownHeight) DropDownHeight = dropDownHeight;
        _lastScaledDropDownHeight = dropDownHeight;
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_scaleMetricsEnabled && IsHandleCreated) ApplyUiScale();
    }
    private void Hover(double target)
    {
        var from = _hover;
        _hoverMotion.Start(HoverGrow ? MotionTokens.HoverMs : WindowTheme.FeedbackDuration,
            t => { _hover = from + (target - from) * t; _face.Invalidate(); },
            easing: HoverGrow ? MotionTokens.InspectorEase : null, interactive: HoverGrow, highRefresh: HoverGrow);
    }
    protected override void OnHandleCreated(EventArgs args)
    { base.OnHandleCreated(args); _popup=ComboPopupSurface.Attach(this); }
    protected override void OnHandleDestroyed(EventArgs args)
    { _popup?.Dispose(); _popup=null; base.OnHandleDestroyed(args); }
    protected override void WndProc(ref Message message)
    {
        if(message.Msg==0x20A){message.Result=0;return;} // Wheel scroll never changes a selected option.
        if (_face is not null && NativeControlPainting.Handle(ref message, ClientRectangle, graphics => DrawFace(graphics, ClientRectangle))) return;
        if(message.Msg==0x14F&&message.WParam!=0&&PickerRequested is {} picker){BeginInvoke(picker);return;}
        base.WndProc(ref message);
    }
    protected override void OnDrawItem(DrawItemEventArgs args)
    {
        // Windows also sends owner-draw for the closed selection field. It
        // must share the face renderer; a list-row fill leaves a dark text box.
        if ((args.State & DrawItemState.ComboBoxEdit) != 0)
        {
            var state = args.Graphics.Save();
            args.Graphics.SetClip(args.Bounds, CombineMode.Intersect);
            DrawFace(args.Graphics, ClientRectangle); args.Graphics.Restore(state); return;
        }
        var selected = (args.State & DrawItemState.Selected) != 0;
        using var brush = new SolidBrush(selected ? WindowTheme.Blend(WindowTheme.Input, Accent, WindowTheme.AccentSurface.A / 255.0) : WindowTheme.Input);
        args.Graphics.FillRectangle(brush, args.Bounds);
        if (args.Index >= 0)
        {
            var item = Items[args.Index];
            var text = Rectangle.Inflate(args.Bounds, -10, 0);
            if (ItemArtwork is not null)
            {
                var size = Math.Min(22, Math.Max(1, args.Bounds.Height - 6));
                var iconBounds = new Rectangle(text.X + 1, text.Y + (text.Height - size) / 2, size, size);
                if (ItemArtwork(item) is { } image)
                {
                    var state = args.Graphics.Save();
                    using var rounded = WindowTheme.Round(iconBounds, 3);
                    args.Graphics.SetClip(rounded, CombineMode.Intersect);
                    args.Graphics.DrawImage(image, iconBounds);
                    args.Graphics.Restore(state);
                }
                else AppIcons.Draw(args.Graphics, "\uE990", iconBounds, WindowTheme.Secondary);
                text.X += size + 8;
                text.Width = Math.Max(1, text.Width - size - 8);
            }
            WindowTheme.DrawText(args.Graphics, GetItemText(item), Font,
                text, Enabled ? WindowTheme.Text : WindowTheme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        if (selected)
        {
            using var marker=new SolidBrush(Accent);
            args.Graphics.FillRectangle(marker,args.Bounds.Left+3,args.Bounds.Top+7,2,Math.Max(1,args.Bounds.Height-14));
        }
    }
    private void DrawFace(Graphics graphics, Rectangle client)
    {
        if(Width<2||Height<2)return;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var canvas = Parent?.BackColor ?? WindowTheme.Background;
        if (_face.Parent != this && canvas.A != byte.MaxValue) canvas = WindowTheme.Background;
        WindowTheme.PaintCanvas(graphics, this, Embedded ? WindowTheme.Surface : canvas);
        var inset = HoverGrow ? (.5f + (float)(1 - _hover) * 1.5f) * DeviceDpi / 96f : 0;
        var bounds = new RectangleF(.5f + inset, .5f + inset, Width - 2 - inset * 2, Height - 2 - inset * 2);
        using var shape = WindowTheme.Round(bounds, 7);
        var inlineAudio = Parent is AudioDevicesCard { HomeInline: true } && !SystemInformation.HighContrast;
        var replayControl = Name == "QuickTarget" && !SystemInformation.HighContrast;
        if (replayControl)
        {
            RecordingControlSurface.PaintDeck(graphics, shape, bounds, hover: _hover);
            if (Parent?.Parent is RecordingToolbar toolbar)
                toolbar.PaintPoweredEdge(graphics, Rectangle.Ceiling(bounds), shape, DeviceDpi / 96f);
        }
        else if (!Embedded && !inlineAudio)
        {
            using var fill = new LinearGradientBrush(bounds, WindowTheme.Input, WindowTheme.Surface, 90f);
            graphics.FillPath(fill, shape);
        }
        if (!Embedded && !replayControl && !inlineAudio)
        {
            using var border = new Pen(WindowTheme.Blend(WindowTheme.InputBorder, WindowTheme.BorderHover, _hover));
            graphics.DrawPath(border, shape);
        }
        var textBounds = new Rectangle(Embedded ? 4 : 10, 0, Math.Max(1, Width - (Embedded ? 28 : 40)), Height);
        var color = Enabled ? WindowTheme.Text : WindowTheme.Muted;
        if(LeadingIcon is{} leading)
        {
            AppIcons.Draw(graphics,leading,new Rectangle(10,(Height-22)/2,22,22),color);
            textBounds.X+=28;textBounds.Width=Math.Max(1,textBounds.Width-28);
        }
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        void DrawSelection(string text,Color ink)
        {
            if(Name=="QuickTarget")DockText.Draw(graphics,text,Font,textBounds,ink,flags);
            else WindowTheme.DrawText(graphics,text,Font,textBounds,ink,flags);
        }
        if (_selectionProgress < 1) DrawSelection(_oldSelection, Color.FromArgb((int)(255 * (1 - _selectionProgress)), color));
        DrawSelection(DisplaySelection, Color.FromArgb((int)(255 * _selectionProgress), color));
        var state = graphics.Save();
        graphics.TranslateTransform(Width - 18, Height / 2f);
        graphics.RotateTransform((float)(180 * _open));
        var chevron = Enabled ? AccentTint is not null ? Accent : WindowTheme.Secondary : WindowTheme.Border;
        if (inlineAudio && Focused && ShowFocusCues) chevron = WindowTheme.AccentSelected;
        AppIcons.Draw(graphics, "\uE70D", new Rectangle(-10, -10, 20, 20), chevron);
        graphics.Restore(state);
    }
    protected override void OnSelectedIndexChanged(EventArgs args)
    {
        base.OnSelectedIndexChanged(args);
        var old = _lastSelection; _lastSelection = DisplaySelection ?? "";
        if (_selectionMotion is null || _face is null) return;
        if (_selectionUpdateDepth>0 || old==_lastSelection || !Visible || !IsHandleCreated || DroppedDown || old.Length == 0) { FinishSelectionTransition(); return; }
        _oldSelection = old;
        _selectionMotion.Start(WindowTheme.FeedbackDuration, t => { _selectionProgress = t; _face.Invalidate(); });
    }
    internal void FinishSelectionTransition() { _selectionMotion.Stop(); _selectionProgress = 1; _face?.Invalidate(); }
    protected override void SetVisibleCore(bool value)
    {
        if(!value&&IsHandleCreated)
        {
            _popup?.Cancel();
            if(DroppedDown)DroppedDown=false;
        }
        base.SetVisibleCore(value);
    }
    protected override void OnVisibleChanged(EventArgs args)
    {
        if (!Visible && _selectionMotion is not null)
        {
            if(IsHandleCreated&&DroppedDown)DroppedDown=false;
            _popup?.Cancel();FinishSelectionTransition();_hoverMotion.Stop();_openMotion.Stop();_open=0;_hover=0;
        }
        base.OnVisibleChanged(args);
    }
    protected override void OnGotFocus(EventArgs args) { base.OnGotFocus(args); _face?.Invalidate(); }
    protected override void OnLostFocus(EventArgs args) { base.OnLostFocus(args); _face?.Invalidate(); }
    private void AnimateOpen(double target) { var from = _open; _openMotion.Start(WindowTheme.FeedbackDuration, t => { _open = from + (target - from) * t; _face.Invalidate(); }); }
    protected override void OnDropDown(EventArgs args)
    {
        FinishSelectionTransition();
        var width=Math.Max(Width,Items.Cast<object>().Select(item=>TextRenderer.MeasureText(GetItemText(item),Font).Width+32).DefaultIfEmpty(Width).Max());
        if(DropDownWidth!=width)DropDownWidth=width;
        _popup?.Open(this);AnimateOpen(1);base.OnDropDown(args);
    }
    protected override void OnDropDownClosed(EventArgs args) { _popup?.Close();base.OnDropDownClosed(args); AnimateOpen(0); }
    protected override void OnEnabledChanged(EventArgs args) { base.OnEnabledChanged(args); _face?.Invalidate(); }
    protected override void Dispose(bool disposing) { if (disposing) { _selectionMotion.Dispose(); _hoverMotion.Dispose(); _openMotion.Dispose(); _face.Dispose(); } base.Dispose(disposing); }
}
