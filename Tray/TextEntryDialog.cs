namespace InstantReplay.Tray;

internal sealed class TextEntryDialog : Form
{
    private readonly Icon _brandIcon = AppBrand.CreateWindowIcon();
    private readonly TextBox _value = new() { Dock = DockStyle.Top, MaxLength = 60 };
    internal string Value => _value.Text.Trim();
    internal TextEntryDialog(string title, string description, string initial, int limit = 60)
    {
        Icon = _brandIcon; Text = title; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false; ShowInTaskbar = false; AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(440, 190); Padding = new(20);
        _value.Text = initial; _value.MaxLength = limit; _value.AccessibleName = title;
        var note = new GlassLabel { Text = description, Dock = DockStyle.Top, Height = 48 };
        var actions = new GlassFlow { Dock = DockStyle.Bottom, Height = 42, FlowDirection = FlowDirection.RightToLeft };
        var ok = new RoundedButton("Save", true) { DialogResult = DialogResult.OK };
        var cancel = new RoundedButton("Cancel") { DialogResult = DialogResult.Cancel };
        actions.Controls.AddRange([ok, cancel]); Controls.Add(_value); Controls.Add(note); Controls.Add(actions);
        AcceptButton = ok; CancelButton = cancel; WindowTheme.Apply(this); Shown += (_, _) => { _value.Focus(); _value.SelectAll(); };
    }
    protected override void Dispose(bool disposing) { if (disposing) _brandIcon.Dispose(); base.Dispose(disposing); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.DarkTitleBar(this); }
}
