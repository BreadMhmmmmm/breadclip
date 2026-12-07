using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private SoundEffectClip[] _soundEffects=[];
    private readonly ListBox _soundLibrary=ToolList("SoundEffectLibrary");
    private readonly ModernSlider _soundGain=new(){Name="SoundEffectGain",Minimum=0,Maximum=200,Value=100,Width=260,Height=30,AccessibleName="Selected sound effect volume"};
    private int _selectedSound=-1;
    private readonly SoundPadGrid _soundPads=new();
    private ClipDragPreview? _carriedSound;
    private WasapiOut? _soundTest;
    private int _soundTestRequest;
    internal static bool SilentSoundTest; // Checks press the pads without making a noise.
    private void BuildSoundEffects()
    {
        _soundLibrary.DisplayMember=nameof(SoundEffectAsset.Name);_soundLibrary.Height=106;
        var import=new RoundedButton("Import audio"){Name="ImportSoundEffect"};
        var add=new RoundedButton("Add at playhead"){Name="AddSoundEffect",Emphasized=true}.WithIcon("\uE710");
        var remove=new RoundedButton("Delete sound"){Name="RemoveSoundEffect"};
        import.Click+=async(_,_)=>
        {
            using var picker=new OpenFileDialog{Filter="Audio|*.wav;*.mp3;*.m4a;*.aac;*.aiff;*.wma",CheckFileExists=true,Multiselect=false};
            if(picker.ShowDialog(FindForm())!=DialogResult.OK)return;
            import.Enabled=false;
            try{var asset=await Task.Run(()=>SoundEffectAsset.Load(picker.FileName));if(!IsDisposed)AddSoundAsset(asset);}
            catch(Exception error){if(!IsDisposed)_status.Text=error.Message;}
            finally{if(!IsDisposed)import.Enabled=true;}
        };
        // The list stays the one record of the sounds; the pads show it.
        _soundLibrary.SelectedIndexChanged+=(_,_)=>{foreach(var pad in _soundPads.Pads)pad.Selected=ReferenceEquals(pad.Asset,_soundLibrary.SelectedItem);add.Text=_soundLibrary.SelectedItem is SoundEffectAsset chosen?$"Add {chosen.Name} at playhead":"Add at playhead";};
        add.Click+=(_,_)=>{if(_soundLibrary.SelectedItem is SoundEffectAsset asset)PlaceSound(asset,_preview.Position.TotalSeconds);};
        remove.Click+=(_,_)=>{if(SelectedBlock(4)>=0){Timeline.SelectMotion(4,_selectedSound,quiet:true);DeleteSelection();}};
        _soundGain.AccentTint=EditorTrackColors.Sounds;
        _soundGain.ValueChanged+=(_,_)=>
        {
            if(_syncing||_applyingHistory||_syncingMotionFields||_selectedSound<0||_selectedSound>=_soundEffects.Length)return;
            FlushHistory();var clips=_soundEffects.ToArray();clips[_selectedSound]=clips[_selectedSound] with{Gain=_soundGain.Value/100d};SetSounds(clips);RecordEdit();
        };
        var volume=SliderRow("Volume",_soundGain);var start=OneTile(BlockTime(4,_soundIn,false,"Plays at","Sound start"));_blockControls[4].AddRange([volume,start]);
        var group=new EditorToolGroup("Sound effects","\uE8D6",
            [_soundPads,Copy("Press to hear a sound. Drag it onto its track to choose the moment."),Wide(add),Wide(import.WithIcon("\uE8E5")),_soundChosen,start,volume,..BlockActions(4,remove,"Delete sound")],true){Bare=true,Padding=Padding.Empty,Margin=Padding.Empty};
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
        _soundLibrary.Items.Add(asset);AddSoundPad(asset);_soundLibrary.SelectedIndex=_soundLibrary.Items.Count-1;
    }
    private void AddSoundPad(SoundEffectAsset asset)
    {
        var pad=new SoundPad(asset);
        pad.Pressed+=held=>{_soundLibrary.SelectedItem=held.Asset;_=HearSoundAsync(held.Asset);};
        pad.Lifted+=(held,at)=>
        {
            if(!CanEditCreator())return;
            CancelSoundCarry();using var picture=held.Picture();
            try{_carriedSound=new(picture,FindForm(),at);}catch(System.ComponentModel.Win32Exception error){_context.ReportUiError("sound_drag_preview_failed",error);}
        };
        pad.Carried+=(held,at)=>
        {
            var onTrack=Timeline.SoundTimeAt(at);_onVideo?.Get<SoundDropTool>().Over(onTrack is null&&SoundLanding(at) is not null);
            Timeline.ShowSoundGhost(onTrack is{} time?new(time,Math.Min(_preview.Duration.TotalSeconds,time+held.Asset.Seconds),held.Asset.Name):null);
        };
        pad.Dropped+=(held,at,speed)=>
        {
            // A throw lands where the hand was sending it.
            var time=SoundLanding(at);
            var (throwX,throwY)=(Math.Clamp(UiSpring.Project(speed.X),-500,500),Math.Clamp(UiSpring.Project(speed.Y),-400,400));
            // Use the furthest point of its path that is still over the video or the sounds track.
            for(var part=1d;time is null&&part>.05;part-=.1)time=SoundLanding(new((int)(at.X+throwX*part),(int)(at.Y+throwY*part)));
            CancelSoundCarry();if(time is not {} seconds||!CanEditCreator())return;
            PlaceSound(held.Asset,seconds);
        };
        pad.CarryCancelled+=_=>CancelSoundCarry();
        _soundPads.Controls.Add(pad);_toolGroups["Sound effects"].PerformLayout();
    }
    // A sound lands where it is dropped on its track, or at the playhead when dropped on the video.
    private double? SoundLanding(Point screen)
    {
        if(Timeline.SoundTimeAt(screen) is {} time)return time;
        if(_onVideo is not {Active:SoundDropTool} layer||System.Windows.PresentationSource.FromVisual(layer) is null)return null;
        var at=layer.PointFromScreen(new(screen.X,screen.Y));
        return at.X<0||at.Y<0||at.X>layer.ActualWidth||at.Y>layer.ActualHeight?null:_preview.Position.TotalSeconds;
    }
    private void CancelSoundCarry(){_carriedSound?.Dispose();_carriedSound=null;Timeline.ShowSoundGhost(null);_onVideo?.Get<SoundDropTool>().Over(false);}
    private async Task HearSoundAsync(SoundEffectAsset asset)
    {
        var request=++_soundTestRequest;StopSoundTest();if(SilentSoundTest)return;
        try
        {
            var output=await Task.Run(()=>
            {
                var player=new WasapiOut(AudioClientShareMode.Shared,true,60);
                try{player.Init(new RawSourceWaveStream(new MemoryStream(asset.Pcm,false),new WaveFormat(48000,16,2)));return player;}
                catch{player.Dispose();throw;}
            });
            if(IsDisposed||request!=_soundTestRequest){output.Dispose();return;}
            _soundTest=output;
            output.PlaybackStopped+=(_,_)=>{if(!IsDisposed&&IsHandleCreated)BeginInvoke(()=>{if(ReferenceEquals(_soundTest,output))StopSoundTest();});};
            output.Play();
        }
        catch(Exception error){if(!IsDisposed)_status.Text="Could not play this sound: "+error.Message;}
    }
    private void StopSoundTest(){var output=_soundTest;_soundTest=null;output?.Dispose();}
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
            Timeline.SetSoundEffects(clips.Select(c=>new TimelineEffect(c.Start,c.End,c.Asset.Name,c.Offset,Math.Max(0,c.Asset.Seconds-c.Offset-c.Duration))).ToArray());
            _status.Text="";
        }
        catch(ArgumentException error){_status.Text=error.Message;}
    }
    private readonly Label _soundChosen=Copy("Chosen sound");
    private void ChangeSound(int index,TimelineEffect? range,bool keepOpen=false)
    {
        if(index<0||index>=_soundEffects.Length)return;
        if(!keepOpen)FlushHistory();var clips=_soundEffects.ToList();
        if(range is null){clips.RemoveAt(index);_selectedSound=-1;}
        else
        {
            var clip=clips[index];var offset=Math.Max(0,clip.Offset+range.Start-clip.Start);
            // Moving keeps the source offset. Trimming the left edge consumes source audio.
            if(Math.Abs((range.End-range.Start)-clip.Duration)<.001)offset=clip.Offset;
            clips[index]=clip with{Start=range.Start,Duration=Math.Min(range.End-range.Start,clip.Asset.Seconds-offset),Offset=offset};
        }
        SetSounds(clips.OrderBy(c=>c.Start).ToArray());RecordEdit();if(!keepOpen)FlushHistory();SyncSelectedMotionFields();
    }
}
