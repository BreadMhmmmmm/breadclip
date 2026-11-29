using InstantReplay.Poc;

namespace InstantReplay.Tray;

internal sealed class ResetEditsDialog : Form
{
    private readonly ModernCheckBox _saveReplay = new() { Dock = DockStyle.Fill };
    internal bool SaveReplay => _saveReplay.Checked;

    internal ResetEditsDialog(bool replayHistory = false, int replaySeconds = 0)
    {
        Name = replayHistory ? "ResetReplayHistoryConfirmation" : "ResetEditsConfirmation";
        Text = replayHistory ? "Reset replay history?" : "Reset edits?"; FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new(replayHistory ? 516 : 436, replayHistory ? 256 : 236); Padding = new(8);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(18), ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new(SizeType.Absolute, 40)); layout.RowStyles.Add(new(SizeType.Percent, 100)); layout.RowStyles.Add(new(SizeType.Absolute, replayHistory ? 40 : 0)); layout.RowStyles.Add(new(SizeType.Absolute, 44));
        var heading = new GlassLabel { Text = replayHistory ? "Reset replay history?" : "Reset all edits?", Dock = DockStyle.Fill, Font = new(UiFonts.Family, 17, FontStyle.Bold) };
        layout.Controls.Add(heading, 0, 0);
        layout.Controls.Add(new GlassLabel { Text = replayHistory ? "Changing these settings clears unsaved replay history. Your saved clips stay in the library." : "Reset trim, framing, effects, audio, captions and export options.\nYour original, highlights and game tags stay saved.\nYou can undo this reset.", Dock = DockStyle.Fill }, 0, 1);
        if (replayHistory)
        {
            _saveReplay.Text = $"Save last {ReplayDuration.Label(replaySeconds)}";
            layout.Controls.Add(_saveReplay, 0, 2);
        }
        var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        actions.ColumnStyles.Add(new(SizeType.Percent, 50)); actions.ColumnStyles.Add(new(SizeType.Percent, 50));
        var cancel = new RoundedButton(replayHistory ? "Keep current settings" : "Keep edits") { Name = "CancelResetEdits", DialogResult = DialogResult.Cancel, Dock = DockStyle.Fill, AutoSize = false };
        var reset = new RoundedButton(replayHistory ? "Apply and reset history" : "Reset edits") { Name = "ConfirmResetEdits", DialogResult = DialogResult.Yes, Dock = DockStyle.Fill, AutoSize = false, AccentTint = replayHistory ? null : Color.FromArgb(221, 133, 122), Outlined = true }.WithIcon("\uE75C");
        actions.Controls.Add(cancel, 0, 0); actions.Controls.Add(reset, 1, 0); layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout); WindowTheme.Apply(this); BackColor = WindowTheme.Surface; WindowTheme.Apply(layout);
        CancelButton = cancel; AcceptButton = cancel; ActiveControl = cancel;
        _headingFont = heading.Font;
    }
    private readonly Font _headingFont;
    protected override CreateParams CreateParams { get { var p=base.CreateParams;p.ClassStyle|=0x20000;return p; } }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);if(Width<24||Height<24)return;
        using var shape=WindowTheme.Round(new Rectangle(0,0,Width,Height),12);
        var old=Region;Region=new Region(shape);old?.Dispose();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var shape=WindowTheme.Round(new RectangleF(1.5f,1.5f,Width-3,Height-3),10.5f);
        using var edge=new Pen(WindowTheme.BorderHover,1.5f);e.Graphics.DrawPath(edge,shape);
    }
    protected override void Dispose(bool disposing){if(disposing){_headingFont.Dispose();if(_saveReplay.Parent is null)_saveReplay.Dispose();}base.Dispose(disposing);}
}
