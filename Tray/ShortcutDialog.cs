using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

internal sealed class ShortcutDialog : Form
{
    private readonly ShortcutInput _input = new() { ReadOnly = true, Dock = DockStyle.Top, Height = 38, AccessibleName = "Replay shortcut" };
    private readonly GlassLabel _message = new() { AutoSize = false, Dock = DockStyle.Fill, Text = "Press any keyboard key, including Home or F keys, alone or with modifiers. Alt+S is the default." };
    private readonly RoundedButton _save = new("Save shortcut", true);
    private ReplayShortcut _candidate;
    internal ShortcutDialog(TrayApplicationContext context, bool marker = false)
    {
        Text = marker ? "Change highlight shortcut" : "Change replay shortcut"; Name = "ShortcutDialog"; StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
        ClientSize = new Size(460, 230); Padding = new Padding(24); AutoScaleMode = AutoScaleMode.Dpi;
        _candidate = marker ? context.Creator.MarkerBinding : context.Shortcut;
        if (marker) _message.Text = "Press any keyboard key, alone or with modifiers. Ctrl+Alt+M is the highlight default. Save a clip to keep its highlights.";
        _input.Text = _candidate.Name;
        var actions = new GlassFlow { Dock = DockStyle.Bottom, Height = 44, WrapContents = false, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new RoundedButton("Cancel") { DialogResult = DialogResult.Cancel };
        var reset = new RoundedButton(marker ? "Use Ctrl+Alt+M" : "Use Alt+S");
        reset.Click += (_, _) => { _candidate = marker ? CreatorSettings.DefaultMarker : ReplayShortcut.Default; _input.Text = _candidate.Name; _save.Enabled = true; };
        actions.Controls.AddRange([_save, cancel, reset]);
        _message.Padding = new Padding(0, 14, 0, 8);
        Controls.Add(_message); Controls.Add(_input); Controls.Add(actions);
        CancelButton = cancel; AcceptButton = _save;
        _input.BindingChanged += binding =>
        {
            try
            {
                _candidate=binding.Validate();_input.Text=_candidate.Name;_save.Enabled=true;
                _message.Text="Single keys and combinations are supported. Alt+S is the replay default.";
            }
            catch(ArgumentException error){_message.Text=error.Message;_save.Enabled=false;}
        };
        _save.Click += async (_, _) =>
        {
            _save.Enabled = reset.Enabled = _input.Enabled = false;
            try
            {
                if (marker ? await context.ChangeMarkerShortcutAsync(_candidate) : await context.ChangeShortcutAsync(_candidate)) { DialogResult = DialogResult.OK; Close(); }
                else _message.Text = "Shortcut unavailable. Choose another combination; your current shortcut is unchanged.";
            }
            catch (Exception error) { context.ReportUiError("shortcut_change_failed", error); _message.Text = "Could not change the shortcut. Please try again."; }
            finally { if (!IsDisposed) _save.Enabled = reset.Enabled = _input.Enabled = true; }
        };
        WindowTheme.Apply(this); Shown += (_, _) => _input.Focus();
    }
    protected override void OnLoad(EventArgs e)
    {
        TopMost = Owner?.TopMost == true;
        base.OnLoad(e);
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.DarkTitleBar(this); }
}
