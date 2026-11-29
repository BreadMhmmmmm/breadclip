namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private readonly RoundedButton _markerShortcut = new("Change highlight shortcut") { Name = "ChangeMarkerShortcut" };
    private readonly RoundedButton _markHighlight = new("Mark highlight") { Name = "MarkHighlight" };
    private void BuildHighlightSettings(FormSection storage)
    {
        _markerShortcut.Click += (_, _) => { using var dialog = new ShortcutDialog(_context, marker: true); dialog.ShowDialog(this); UpdateHighlightState(); };
        _markHighlight.Click += (_, _) => _context.MarkHighlight();
        storage.Add("Highlight shortcut", _markerShortcut); storage.Add("", _markHighlight);
        storage.Note("Mark a moment, then save a clip. Highlights and game tags are available in the editor.");
        UpdateHighlightState();
    }
    private void UpdateHighlightState()
    {
        _markerShortcut.Text = _context.Creator.MarkerBinding.Name + (_context.MarkerShortcutAvailable ? "" : " · unavailable");
        _markHighlight.Enabled = _context.IsRecording;
    }
}
