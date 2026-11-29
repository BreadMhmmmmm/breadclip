namespace InstantReplay.Tray;

// Native selection, keyboard navigation and accessibility, painted in the app palette.
internal sealed class ClipToolList : ListBox
{
    internal ClipToolList()
    {
        DrawMode = DrawMode.OwnerDrawFixed; IntegralHeight = false; BorderStyle = BorderStyle.None;
        BackColor = WindowTheme.Input; ForeColor = WindowTheme.Text; ItemHeight = Math.Max(24, Font.Height + 6);
    }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); ItemHeight = Math.Max(24, Font.Height + 6); }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var fill = new SolidBrush(selected ? WindowTheme.Blend(WindowTheme.Input, WindowTheme.Accent, .15) : WindowTheme.Input);
        e.Graphics.FillRectangle(fill, e.Bounds);
        if (selected) { using var edge = new SolidBrush(WindowTheme.Accent); e.Graphics.FillRectangle(edge, e.Bounds.X, e.Bounds.Y + 4, 2, e.Bounds.Height - 8); }
        WindowTheme.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, Rectangle.Inflate(e.Bounds, -8, 0), selected ? WindowTheme.Text : WindowTheme.Secondary,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
