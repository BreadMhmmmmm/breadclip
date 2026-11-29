using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private readonly ModernComboBox _sharingPreset = new() { Name = "SharingPreset", Width = 240, AccessibleName = "Saved sharing preset" };
    private readonly ModernComboBox _presetQuality = new() { Name = "PresetQuality", Width = 240, AccessibleName = "Sharing preset quality" };
    private readonly ModernCheckBox _presetDiscord = new() { Text = "Discord free size limit", Checked = true, AutoSize = true };
    private readonly NumericUpDown _presetLimit = new ModernNumberBox { Minimum = 1, Maximum = 500, Value = 20, Width = 88, AccessibleName = "Preset maximum megabytes" };
    private void BuildSharingControls()
    {
        _presetQuality.Items.AddRange(["480p", "720p", "1080p", "1440p", "2160p"]);_presetQuality.SelectedIndex=2;
        BuildShareForm();
        RefreshSharingPresets();
        _sharingPreset.SelectedIndexChanged+=(_,_)=>
        {
            if(_sharingPreset.SelectedItem is SharingPreset preset)
            {
                _presetQuality.SelectedIndex=preset.Quality;_presetLimit.Value=preset.LimitMb;
                _presetDiscord.Checked=preset.Discord;_shareFrameRate=preset.FrameRate;
                RefreshShareSummary();
            }
        };
    }

    internal void ChangeGameTag()
    {
        if(Busy||_preview.LoadedPath is not{} path)return;
        using var dialog=new TextEntryDialog("Game tag","Confirm the detected game, or enter a different title. Leave empty to remove its tag.",ClipNotes.Read(path).Game);
        if(dialog.ShowDialog(FindForm())!=DialogResult.OK)return;
        try{(ClipNotes.Read(path) with{Game=dialog.Value}).Write(path);Edited?.Invoke();_status.Text="Game tag saved.";}
        catch(Exception error){_status.Text=error.Message;}
    }

    private void RefreshSharingPresets()
    {
        _sharingPreset.Items.Clear(); foreach (var preset in _context.Creator.AllPresets) _sharingPreset.Items.Add(preset);
        _sharingPreset.SelectedItem = _context.Creator.ActivePreset;
        var active = _context.Creator.ActivePreset; _presetQuality.SelectedIndex = active.Quality; _presetLimit.Value = active.LimitMb; _presetDiscord.Checked = active.Discord; _shareFrameRate=active.FrameRate; RefreshShareSummary();
    }
}
