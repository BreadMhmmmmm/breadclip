using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private string EditorGameCaption()
    {
        if(_selectedClip is not{} clip)return "Trim, enhance and share. Your original is kept.";
        var game=ClipNotes.Read(clip.Path).Game;var name=clip.Name.Length>34?clip.Name[..31]+"…":clip.Name;
        return name+"  ·  "+(string.IsNullOrWhiteSpace(game)?"Identify game…":game+"  ·  Change game…");
    }
    internal void UpdateDetectedGame()
    {_shellStatus.DetectedGame=_context.DetectedGame;_shellStatus.Invalidate();_dashboard.UpdateDetectedGame(_context.DetectedGame,_context.DetectedGameTarget?.ExecutablePath ?? "");}
}
