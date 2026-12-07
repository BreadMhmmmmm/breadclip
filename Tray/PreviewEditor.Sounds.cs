using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private SoundEffectClip[] _soundEffects=[];
    private readonly ListBox _soundLibrary=ToolList("SoundEffectLibrary");
    private readonly ModernSlider _soundGain=new(){Name="SoundEffectGain",Minimum=0,Maximum=200,Value=100,Width=260,Height=30,AccessibleName="Selected sound effect volume"};
    private int _selectedSound=-1;
    private Point? _soundDragOrigin;
    private void BuildSoundEffects()
    {
        _soundLibrary.DisplayMember=nameof(SoundEffectAsset.Name);_soundLibrary.Height=106;
        var import=new RoundedButton("Import audio"){Name="ImportSoundEffect"};
        var add=new RoundedButton("Add at playhead"){Name="AddSoundEffect"};
        var remove=new RoundedButton("Remove selected"){Name="RemoveSoundEffect",AccentTint=EditorTrackColors.Sounds};
        import.Click+=async(_,_)=>
        {
            using var picker=new OpenFileDialog{Filter="Audio|*.wav;*.mp3;*.m4a;*.aac;*.aiff;*.wma",CheckFileExists=true,Multiselect=false};
            if(picker.ShowDialog(FindForm())!=DialogResult.OK)return;
            import.Enabled=false;
            try{var asset=await Task.Run(()=>SoundEffectAsset.Load(picker.FileName));if(!IsDisposed)AddSoundAsset(asset);}
            catch(Exception error){if(!IsDisposed)_status.Text=error.Message;}
            finally{if(!IsDisposed)import.Enabled=true;}
        };
        _soundLibrary.MouseDown+=(_,e)=>{if(e.Button==MouseButtons.Left)_soundDragOrigin=e.Location;};
        _soundLibrary.MouseMove+=(_,e)=>
        {
            if(e.Button!=MouseButtons.Left||_soundDragOrigin is not{} origin||_soundLibrary.SelectedItem is not SoundEffectAsset asset)return;
            if(Math.Abs(e.X-origin.X)<SystemInformation.DragSize.Width&&Math.Abs(e.Y-origin.Y)<SystemInformation.DragSize.Height)return;
            _soundDragOrigin=null;
            var data=new DataObject();data.SetText("BreadClip.Sound/"+asset.Id);try{_soundLibrary.DoDragDrop(data,DragDropEffects.Copy);}
            finally{_soundDragOrigin=null;_soundLibrary.Capture=false;Timeline.Capture=false;FindForm()?.Invalidate(true);}
        };
        _soundLibrary.MouseUp+=(_,_)=>_soundDragOrigin=null;
        add.Click+=(_,_)=>{if(_soundLibrary.SelectedItem is SoundEffectAsset asset)PlaceSound(asset,_preview.Position.TotalSeconds);};
        remove.Click+=(_,_)=>ChangeSound(_selectedSound,null);
        _soundGain.AccentTint=EditorTrackColors.Sounds;
        _soundGain.ValueChanged+=(_,_)=>
        {
            if(_syncing||_applyingHistory||_syncingMotionFields||_selectedSound<0||_selectedSound>=_soundEffects.Length)return;
            FlushHistory();var clips=_soundEffects.ToArray();clips[_selectedSound]=clips[_selectedSound] with{Gain=_soundGain.Value/100d};SetSounds(clips);RecordEdit();
        };
        var group=new EditorToolGroup("Sound effects","\uE8D6",
            [Copy("Drag a sound onto the red track. Import WAV, MP3 or M4A."),_soundLibrary,Pair(import,add),SliderRow("Volume",_soundGain),remove],true){Bare=true,Padding=Padding.Empty,Margin=Padding.Empty};
        _audioTools.Controls.Add(group);_toolOwners[group]=EditorTool.Sounds;
        _toolGroups["Sound effects"]=group;
        Timeline.SoundDropped+=(id,time)=>
        {
            var asset=_soundLibrary.Items.Cast<SoundEffectAsset>().FirstOrDefault(sound=>sound.Id==id);
            if(asset is not null)PlaceSound(asset,time);
        };
        _=LoadBuiltInSoundsAsync();
    }
    private void AddSoundAsset(SoundEffectAsset asset)
    {
        if(_soundLibrary.Items.Count>=16||_soundLibrary.Items.Cast<SoundEffectAsset>().Sum(item=>(long)item.Pcm.Length)+asset.Pcm.Length>128L*1024*1024)
            throw new ArgumentException("The sound library is full. Restart the editor session to clear imported audio.");
        _soundLibrary.Items.Add(asset);_soundLibrary.SelectedIndex=_soundLibrary.Items.Count-1;
    }
    private async Task LoadBuiltInSoundsAsync()
    {
        try
        {
            var sounds=await Task.Run(()=>Directory.GetFiles(Path.Combine(AppContext.BaseDirectory,"Assets","Sounds"),"*.wav").Select(SoundEffectAsset.Load).ToArray());
            if(!IsDisposed)foreach(var sound in sounds)AddSoundAsset(sound);
        }
        catch(Exception error){if(!IsDisposed)_status.Text="Sound library: "+error.Message;}
    }
    private void PlaceSound(SoundEffectAsset asset,double time)
    {
        if(!CanEditCreator())return;
        var start=Math.Clamp(time,0,_preview.Duration.TotalSeconds);
        var length=Math.Min(asset.Seconds,_preview.Duration.TotalSeconds-start);
        if(length<.02)return;
        var resume=_preview.IsPlaying;_preview.Pause();
        FlushHistory();var next=_soundEffects.Append(new SoundEffectClip(asset,start,length)).OrderBy(c=>c.Start).ToArray();SetSounds(next);RecordEdit();FlushHistory();
        var added=Array.FindIndex(_soundEffects,c=>ReferenceEquals(c.Asset,asset)&&Math.Abs(c.Start-start)<.001);
        if(added>=0)Timeline.SelectMotion(4,added);
        _preview.Seek(TimeSpan.FromSeconds(start));
        if(resume)_preview.Play();
    }
    private void SetSounds(SoundEffectClip[] clips)
    {
        try
        {
            foreach(var clip in clips)clip.Validate(_preview.Duration.TotalSeconds);
            if(clips.Length>64)throw new ArgumentException("Keep up to 64 sound effects per clip.");
            _soundEffects=clips;_preview.SetSoundEffects(clips);
            Timeline.SetSoundEffects(clips.Select(c=>new TimelineEffect(c.Start,c.End,c.Asset.Name)).ToArray());
            _status.Text="";
        }
        catch(ArgumentException error){_status.Text=error.Message;}
    }
    private void ChangeSound(int index,TimelineEffect? range)
    {
        if(index<0||index>=_soundEffects.Length)return;
        FlushHistory();var clips=_soundEffects.ToList();
        if(range is null){clips.RemoveAt(index);_selectedSound=-1;}
        else
        {
            var clip=clips[index];var offset=Math.Max(0,clip.Offset+range.Start-clip.Start);
            // Moving keeps the source offset. Trimming the left edge consumes source audio.
            if(Math.Abs((range.End-range.Start)-clip.Duration)<.001)offset=clip.Offset;
            clips[index]=clip with{Start=range.Start,Duration=Math.Min(range.End-range.Start,clip.Asset.Seconds-offset),Offset=offset};
        }
        SetSounds(clips.OrderBy(c=>c.Start).ToArray());RecordEdit();FlushHistory();
    }
}
