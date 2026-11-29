namespace InstantReplay.Tray;
internal sealed partial class RecorderWindow
{
    private int _saveFeedbackVersion;
    private async Task SaveFromButtonAsync()
    {
        var version=++_saveFeedbackVersion;
        var button = (RoundedButton)_save;
        button.TransitionContent("Saving clip…", AppIcons.SaveReplay);
        var saved=await _context.SaveAsync(_context.ReplaySeconds);
        if(_disposingResources||IsDisposed||version!=_saveFeedbackVersion)return;
        if(saved is null){button.TransitionContent("Save Clip",AppIcons.SaveReplay);return;}
        button.TransitionContent("Saved clip","\uE73E");
        await Task.Delay(1700);
        if(!_disposingResources&&!IsDisposed&&version==_saveFeedbackVersion)button.TransitionContent("Save Clip",AppIcons.SaveReplay);
    }
}
