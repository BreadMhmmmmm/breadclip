namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private readonly RoundedButton _markerShortcut = new("Change highlight shortcut") { Name = "ChangeMarkerShortcut" };
    private readonly RoundedButton _markHighlight = new("Mark now") { Name = "MarkHighlight" };
    private void BuildHighlightSettings(FormSection storage)
    {
        _markerShortcut.Click += (_, _) => { using var dialog = new ShortcutDialog(_context, marker: true); dialog.ShowDialog(this); UpdateHighlightState(); };
        _markHighlight.Click += (_, _) => _context.MarkHighlight();
        _markerShortcut.RaisedSurface = _markHighlight.RaisedSurface = true; _markerShortcut.AccessibleName = "Change highlight shortcut"; _markerShortcut.WithIcon("\ue70f");
        storage.Row(new("Mark a highlight", "Find marked moments later in the editor.", Row(_markerShortcut, _markHighlight)));
        UpdateHighlightState();
    }
    private void UpdateHighlightState()
    {
        _markerShortcut.Text = _context.Creator.MarkerBinding.Name + (_context.MarkerShortcutAvailable ? "" : " · unavailable");
        _markHighlight.Enabled = _context.IsRecording;
    }
}
