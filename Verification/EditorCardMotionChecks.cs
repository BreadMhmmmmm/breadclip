using System.Diagnostics;
using System.Reflection;
using InstantReplay.Tray;

internal static class EditorCardMotionChecks
{
    private const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
    private static void Require(bool condition,string message)
    {if(!condition)throw new InvalidDataException(message);}

    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        window.ClientSize=new(1900,1120);
        if(!window.InspectorExpanded){window.ToggleInspector();await window.InspectorMotion;}
        var editor=window.Editor;
        var motion=(UiTransition)typeof(PreviewEditor).GetField("_sectionMotion",Flags)!.GetValue(editor)!;
        await editor.ShowSectionAsync(0);
        Require(!window.Controls.Find("ShareAdvancedSettings",true).Any(),"Advanced settings is still present.");
        var preset=(EditorToolGroup)window.Controls.Find("ToolGroupPreset",true).Single();
        var choices=(NavigationSidebar)window.Controls.Find("SharePresetMode",true).Single();
        Require(preset.ShowHeader&&choices.Width>=240*window.DeviceDpi/96&&choices.Width<=340*window.DeviceDpi/96&&choices.Height>=40,"Preset lacks its title or compact taller choices.");
        var discord=choices.Controls.OfType<RoundedButton>().Single(button=>button.Text=="Discord");
        var original=choices.Controls.OfType<RoundedButton>().Single(button=>button.Text=="Original");
        Require(discord.AccentTint==DiscordBrand.Blurple&&WindowTheme.Readable(DiscordBrand.Blurple)==Color.White,"Discord selection lost its brand fill or white contrast.");
        Require(original.AccentTint==WindowTheme.Accent,"Original lost its bread selection color.");
        Require(EditorTrackColors.Source("Discord")==DiscordBrand.Blurple,"Discord track does not use the brand color.");
        var resolution=(EditorToolGroup)window.Controls.Find("ToolGroupResolution",true).Single();
        Require(resolution.SectionTint!=preset.SectionTint,"Resolution is not visually separated from Preset.");
        using(var icon=new Bitmap(24,24))using(var graphics=Graphics.FromImage(icon))
            Require(AppIcons.Draw(graphics,"\uE72E",new(0,0,24,24),Color.White),"Lock icon is missing from the vector icon renderer.");
        var videoColumn=(EditorToolGroup)window.Controls.Find("ToolGroupCrop",true).Single();
        var trimCard=(EditorToolGroup)window.Controls.Find("ToolGroupTrim",true).Single();
        Require(!window.Controls.Find("ToolGroupFraming",true).Any()&&trimCard.Parent==videoColumn.Parent&&videoColumn.Parent!.Controls.GetChildIndex(videoColumn)<videoColumn.Parent.Controls.GetChildIndex(trimCard),"Video does not place Crop above a full-width Trim card.");
        Require(((EditorToolGroup)window.Controls.Find("ToolGroupSoundeffects",true).Single()).SectionTint==EditorTrackColors.Sounds,"Sound effects lost its red identity.");
        Require(((EditorToolGroup)window.Controls.Find("ToolGroupAudiosources",true).Single()).SectionTint==Color.FromArgb(156,197,166),"Audio sources changed identity.");
        foreach(var names in new[]{new[]{"Preset","Resolution","Compression"},new[]{"Crop","Trim","Zoom","Speed","Filters","Highlights"},new[]{"LocalAIcaptions","Transcript"}})
        {
            var shades=names.Select(name=>((EditorToolGroup)window.Controls.Find("ToolGroup"+name,true).Single()).SectionTint!.Value.GetBrightness()).ToArray();
            Require(shades.Zip(shades.Skip(1),(a,b)=>b>a).All(value=>value),"Tool colors do not ascend from dark to light.");
        }
        var resolutionSlider=(ModernSlider)window.Controls.Find("ShareResolutionSlider",true).Single();
        Require(resolutionSlider.Maximum==4,"Resolution ruler does not include 4K.");
        if(window.Preview.SourceSize.Height<1080)
        {
            resolutionSlider.Value=3;
            Require(resolutionSlider.Value==resolutionSlider.SelectableMaximum&&!window.Controls.Find("ShareQuality2",true).Single().Enabled&&!window.Controls.Find("ShareQuality3",true).Single().Enabled,"Unsupported resolution can be selected.");
            Require(((RoundedButton)window.Controls.Find("ShareQuality3",true).Single()).Glyph=="\uE72E","Unavailable resolution lacks its lock icon.");
        }
        var quick=(RoundedButton)window.Controls.Find("QuickShareClip",true).Single();
        var compress=(RoundedButton)window.Controls.Find("CompressClip",true).Single();
        Require(quick.Text=="Share original"&&compress.Text=="Compress"&&compress.SolidAction&&compress.Capsule==3&&quick.Capsule==2,"Edit Clip Share original / Compress layout does not match.");
        using(var shorter=new Bitmap(300,100))
        using(var taller=new Bitmap(300,200))
        {
            using(var g=Graphics.FromImage(shorter)){g.Clear(WindowTheme.Background);resolution.PaintCardSurface(g,new(0,0,300,100));}
            using(var g=Graphics.FromImage(taller)){g.Clear(WindowTheme.Background);resolution.PaintCardSurface(g,new(0,0,300,200));}
            for(var x=0;x<300;x++)for(var y=0;y<20;y++)
                Require(shorter.GetPixel(x,y)==taller.GetPixel(x,y),"Card border changes color while resizing.");
        }
        var compression=(EditorToolGroup)window.Controls.Find("ToolGroupCompression",true).Single();
        editor.UpdateShareOptions(new SharingPreset("Native",Native:true,Discord:false));
        Require(!compression.Enabled&&!resolution.Enabled,"Original does not lock both export cards.");
        editor.UpdateShareOptions(new SharingPreset("Discord free"));
        Require(compression.Enabled&&resolution.Enabled,"Discord did not unlock export cards.");
        var tabs=(NavigationSidebar)window.Controls.Find("EditorToolTabs",true).Single();
        Require(tabs.AnimatedItem is not null,"Selected tool tab has no shimmer clock.");
        editor.UpdateShareOptions(new SharingPreset("Native",3,50,false,Native:true,FrameRate:30));
        EditorRecoveryChecks.ConfirmReset((Button)window.Controls.Find("ResetAllEdits",true).Single(),true);
        Require(editor.ShareOptions is {Native:false,Discord:true,FrameRate:60,LimitMb:20},"Reset did not restore export defaults.");
        ((Button)window.Controls.Find("UndoEdit",true).Single()).PerformClick();
        Require(editor.ShareOptions is {Native:true,FrameRate:30},"Undo did not restore export options.");
        editor.UpdateShareOptions(new SharingPreset("Discord free"));
        var gameFolder=Path.Combine(evidence,"local-game");Directory.CreateDirectory(gameFolder);
        using(var png=new Bitmap(64,32)){using(var g=Graphics.FromImage(png))g.Clear(Color.Lime);png.Save(Path.Combine(gameFolder,"fixture.png"));}
        using(var art=GameArtwork.Load(Path.Combine(gameFolder,"fixture.exe")))
            Require(art is not null&&art.Width==art.Height*2,"Non-Steam game PNG was unavailable or distorted.");
        var custom=choices.Controls.OfType<Button>().Single(b=>b.Text=="Custom");custom.PerformClick();await motion.Completion;
        Require(!editor.ShareOptions.Native&&!editor.ShareOptions.Discord&&editor.ShareOptions.LimitMb==500,"Custom did not choose maximum compression controls.");
        discord.PerformClick();await motion.Completion;
        ((Button)window.Controls.Find("ShareQuality0",true).Single()).PerformClick();
        discord.PerformClick();await motion.Completion;
        Require(editor.ShareOptions.Quality==Math.Min(2,((ModernSlider)window.Controls.Find("ShareResolutionSlider",true).Single()).SelectableMaximum??3)&&editor.ShareOptions.FrameRate==60,"Clicking Discord did not restore its automatic defaults.");
        var sounds=(ListBox)window.Controls.Find("SoundEffectLibrary",true).Single();
        for(var attempt=0;sounds.Items.Count<3&&attempt<60;attempt++)await Task.Delay(50);
        Require(sounds.Items.Count>=3,"Built-in sounds failed to load.");
        foreach(var name in new[]{"Zoom","Speed","Filters"})
        {
            var main=window.Controls.OfType<UiTransition>().Single();
            var button=(RoundedButton)window.Controls.Find("Show"+name+"Tracks",true).Single();
            if(button.Emphasized){button.PerformClick();await window.TimelineTransition;}
            if(window.InspectorExpanded){window.ToggleInspector();await window.InspectorMotion;}
            button.PerformClick();
            for(var attempt=0;attempt<150;attempt++){await Task.Delay(20);if(window.InspectorExpanded&&editor.SelectedSection==(int)ClipToolSection.Video&&!main.CoversNativeVideo)break;}
            Require(window.InspectorExpanded&&editor.SelectedSection==(int)ClipToolSection.Video,"Collapsed track action did not open its Video settings: "+name);
            button.PerformClick();await window.TimelineTransition;
        }
        var paneMotion=window.Controls.OfType<UiTransition>().Single();
        if(window.InspectorExpanded){window.ToggleInspector();await window.InspectorMotion;}
        var trackWorkspace=typeof(RecorderWindow).GetField("_editorWorkspace",Flags)!.GetValue(window)!;
        var laneMotion=(UiTransition)trackWorkspace.GetType().GetField("_trackTransition",Flags)!.GetValue(trackWorkspace)!;
        var laneFrames=0;var overlappingFrames=0;
        void LaneFrame(object? sender,EventArgs args){laneFrames++;}
        void PaneFrame(object? sender,EventArgs args){if(paneMotion.Kind==NavigationMotion.Inspector&&laneMotion.Animating)overlappingFrames++;}
        laneMotion.FramePresented+=LaneFrame;paneMotion.FramePresented+=PaneFrame;
        var toggle=(Button)window.Controls.Find("ShowSoundEffectsTracks",true).Single();toggle.PerformClick();
        for(var attempt=0;attempt<150;attempt++)
        {
            await Task.Delay(20);
            if(window.InspectorExpanded&&editor.SelectedSection==(int)ClipToolSection.Audio&&!paneMotion.CoversNativeVideo&&!laneMotion.CoversNativeVideo)break;
        }
        laneMotion.FramePresented-=LaneFrame;paneMotion.FramePresented-=PaneFrame;
        Require(laneFrames>5&&overlappingFrames==0,"Track reveal was skipped or overlapped pane expansion.");
        Require(editor.SelectedSection==(int)ClipToolSection.Audio&&window.InspectorExpanded,"Sound-effects toggle did not open its settings pane.");
        var sound=sounds.Items.Cast<InstantReplay.Poc.Audio.SoundEffectAsset>().Single(asset=>asset.Name=="Fart");
        var soundLane=(int)typeof(WaveformTimeline).GetMethod("LaneTop",Flags)!.Invoke(editor.Timeline,[4])!;
        var soundX=(float)typeof(WaveformTimeline).GetMethod("X",Flags)!.Invoke(editor.Timeline,[.35])!;
        var dropPoint=editor.Timeline.PointToScreen(new Point((int)soundX,soundLane+10));
        var dropData=new DataObject();dropData.SetText("BreadClip.Sound/"+sound.Id);
        typeof(WaveformTimeline).GetMethod("OnDragDrop",Flags)!.Invoke(editor.Timeline,[new DragEventArgs(dropData,0,dropPoint.X,dropPoint.Y,DragDropEffects.Copy,DragDropEffects.Copy)]);
        Require(editor.CurrentEdit.SoundEffects?.Count==1&&editor.HasChanges,"Placed sound is missing from the export edit.");
        Require(Math.Abs(window.Preview.Position.TotalSeconds-.35)<.03,"Dropping a sound did not cue its preview.");
        var previewAudio=typeof(ClipPreview).GetField("_audio",Flags)!.GetValue(window.Preview) as InstantReplay.Poc.Audio.EditedClipAudio??throw new InvalidDataException("The preview audio provider is missing.");
        Require(previewAudio.SoundEffects.Count==1,"Sound was not installed in the actual preview audio provider.");
        foreach(var track in previewAudio.Tracks.Where(track=>track.Name!="Sound effects"))previewAudio.SetGain(track.Stream,0);
        previewAudio.MasterGain=1;previewAudio.Seek(TimeSpan.FromSeconds(.37));
        var soundPacket=previewAudio.ReadPacket(4096)!;
        Require(soundPacket.Mixed.Any(value=>value!=0),"Fart is silent in the actual preview provider with game/voice muted.");
        foreach(var track in previewAudio.Tracks.Where(track=>track.Name!="Sound effects"))previewAudio.SetGain(track.Stream,editor.Timeline.TrackGains.GetValueOrDefault(track.Stream,track.Gain));
        window.Preview.SetEditVolume(1);window.Preview.Play();await Task.Delay(180);
        Require(window.Preview.IsPlaying&&typeof(ClipPreview).GetField("_audioOutput",Flags)!.GetValue(window.Preview) is not null,"The sound preview did not start its audio output.");
        window.Preview.Pause();

        ((Button)window.Controls.Find("UndoEdit",true).Single()).PerformClick();
        Require(editor.CurrentEdit.SoundEffects?.Count==0,"Undo did not remove the placed sound.");
        ((Button)window.Controls.Find("RedoEdit",true).Single()).PerformClick();
        Require(editor.CurrentEdit.SoundEffects?.Count==1,"Redo did not restore the sound.");
        typeof(PreviewEditor).GetMethod("SetSounds",Flags)!.Invoke(editor,[Array.Empty<InstantReplay.Poc.Audio.SoundEffectClip>()]);
        toggle.PerformClick();await Task.Delay(350);
        editor.UpdateShareOptions(new SharingPreset("Discord free"));
        window.Preview.Seek(TimeSpan.Zero);window.Preview.Play();await Task.Delay(150);
        var loadedData=(InstantReplay.Poc.Diagnostics.ClipWaveforms)typeof(PreviewEditor).GetField("_waveforms",Flags)!.GetValue(editor)!;
        editor.Timeline.Loading(window.Preview.Duration);editor.Timeline.SetData(loadedData);
        var workspace=typeof(RecorderWindow).GetField("_editorWorkspace",Flags)!.GetValue(window)!;
        var trackMotion=(UiTransition)workspace.GetType().GetField("_trackTransition",Flags)!.GetValue(workspace)!;
        Require(!trackMotion.CoversNativeVideo,"Background waveform loading froze the preview under a snapshot.");
        var beforeAudio=window.Preview.Position;
        await window.Preview.ConfigureAudioAsync(CancellationToken.None);
        Require(window.Preview.IsPlaying&&window.Preview.Position>=beforeAudio-TimeSpan.FromMilliseconds(20),"Audio preparation paused or rewound playback.");
        var afterAudio=window.Preview.Position;await Task.Delay(150);
        Require(window.Preview.IsPlaying&&window.Preview.Position>afterAudio,"Playback stopped after audio handoff.");
        window.Preview.Pause();
        var currentFile=new FileInfo(window.Preview.LoadedPath!);
        var context=(TrayApplicationContext)typeof(RecorderWindow).GetField("_context",Flags)!.GetValue(window)!;
        using(var dialog=new CompressionDialog(context,new SavedClip(currentFile.FullName,currentFile.Name,currentFile.LastWriteTime,currentFile.Length)))
        {
            await (Task<bool>)typeof(CompressionDialog).GetField("_optionsReady",Flags)!.GetValue(dialog)!;
            var estimate=(ExportProgressBar)typeof(CompressionDialog).GetField("_sizeEstimate",Flags)!.GetValue(dialog)!;
            var progress=(ExportProgressBar)typeof(CompressionDialog).GetField("_progress",Flags)!.GetValue(dialog)!;
            Require(estimate.AccentTint==Color.FromArgb(166,194,146)&&progress.AccentTint is null,"Estimated size and encoding progress lost their distinct colors.");
            dialog.Show(window);await Task.Delay(100);
            using(var bitmap=new Bitmap(dialog.ClientSize.Width,dialog.ClientSize.Height))
            {
                using(var graphics=Graphics.FromImage(bitmap))graphics.CopyFromScreen(dialog.PointToScreen(Point.Empty),Point.Empty,dialog.ClientSize);
                bitmap.Save(Path.Combine(evidence,"compression-estimate.png"));
            }
            dialog.Hide();
            var quality=(CompressionChoices)dialog.Controls.Find("ShareQuality",true).Single();
            Require(!quality.Items.Contains("1440p")||window.Preview.SourceSize.Height>=1440,"Share dialog offers upscaling above the source.");
        }
        await editor.ShowSectionAsync(0);
        var report=new List<string>();
        foreach(var native in new[]{true,false,true,false})
        {
            var prior=$"visible={choices.Visible} handle={choices.IsHandleCreated} pill={choices.IndicatorBounds} selected={choices.Controls.OfType<Button>().Single(button=>choices.IsDestination(button)).Text}";
            var heights=new HashSet<int>();var presetPositions=new HashSet<int>();
            var ticks=new List<long>();
            void Frame(object? sender,EventArgs args)
            {
                if(!motion.Animating)return;
                ticks.Add(Stopwatch.GetTimestamp());presetPositions.Add((int)Math.Round(choices.IndicatorBounds.X));
                if(motion.ToolBounds?.TryGetValue("ToolGroupResolution",out var bounds)==true)heights.Add(bounds.Height);
            }
            motion.FramePresented+=Frame;
            choices.Controls.OfType<Button>().Single(button=>button.Text==(native?"Original":"Discord")).PerformClick();
            await motion.Completion;
            motion.FramePresented-=Frame;
            Require(editor.ShareOptions.Native==native&&heights.Count>3&&presetPositions.Count>5,$"Preset switch skipped motion: native={native} actual={editor.ShareOptions.Native} heights={heights.Count} positions={presetPositions.Count} frames={ticks.Count} moving={choices.Moving} prior={prior}.");
            var intervals=ticks.Zip(ticks.Skip(1),(a,b)=>Stopwatch.GetElapsedTime(a,b).TotalMilliseconds).Order().ToArray();
            report.Add($"preset native={native} heights={heights.Count} frames={ticks.Count} median={(intervals.Length>0?intervals[intervals.Length/2]:0):F2}ms");
        }
        var summary=window.Controls.Find("ShareOutputSummary",true).Single();
        Require(summary.AccessibleName is {} text&&text.Contains("File size")&&text.Contains("MB")&&text.Contains("FPS")&&!text.Contains(".mp4",StringComparison.OrdinalIgnoreCase),"File-size summary retained clip naming or omitted its profile.");

        var navigation=(NavigationSidebar)window.Controls.Find("EditorToolTabs",true).Single();
        foreach(var section in new[]{1,2,3,0})
        {
            var positions=new HashSet<int>();var ticks=new List<long>();
            void Frame(object? sender,EventArgs args)
            {
                if(!motion.Animating)return;
                positions.Add((int)Math.Round(navigation.IndicatorBounds.X));ticks.Add(Stopwatch.GetTimestamp());
            }
            motion.FramePresented+=Frame;
            await editor.ShowSectionAsync(section);
            motion.FramePresented-=Frame;
            Require(positions.Count>5,"Tab indicator skipped its sliding frames.");
            report.Add($"tab={section} frames={ticks.Count} positions={positions.Count}");
        }
        var cases=new (int Section,string Name)[]
        {
            (0,"Preset"),(0,"Resolution"),(0,"Compression"),(0,"Filedetails"),
            (1,"Crop"),(1,"Moreadjustments"),(1,"Filters"),(1,"Highlights"),
            (2,"Mixprotection"),(3,"LocalAIcaptions"),(3,"Transcript")
        };
        foreach(var test in cases)
        {
            await editor.ShowSectionAsync(test.Section);
            var card=(EditorToolGroup)window.Controls.Find("ToolGroup"+test.Name,true).Single();
            var viewport=(SmoothPanel)window.Controls.Find("EditorSection"+test.Section,true).Single();
            if(test.Name=="Moreadjustments")editor.OpenTool("Crop");
            foreach(var expanded in new[]{true,false})
            {
                if(card.Expanded==expanded)card.SetExpanded(!expanded,animate:false);
                viewport.ScrollControlIntoView(card);
                await Task.Delay(60);
                var frames=0;var heights=new HashSet<int>();
                void Frame(object? sender,EventArgs args)
                {
                    if(!motion.Animating)return;
                    frames++;
                    if(motion.ToolBounds?.TryGetValue(card.Name,out var bounds)==true)heights.Add(bounds.Height);
                    if(frames==8&&motion.CaptureFrame() is {} image)
                    {
                        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
                        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                        using var file=File.Create(Path.Combine(evidence,$"card-{test.Name}-{expanded}.png"));
                        encoder.Save(file);
                    }
                }
                motion.FramePresented+=Frame;
                card.Controls.OfType<RoundedButton>().Single(button=>button.Text==card.Title).PerformClick();
                await card.Expansion;
                motion.FramePresented-=Frame;
                Require(card.Expanded==expanded&&heights.Count>3&&frames>5,test.Name+" skipped disclosure motion.");
                Require(!motion.CoversNativeVideo,test.Name+" retained a transition cover.");
                report.Add($"{test.Name} expanded={expanded} frames={frames} heights={heights.Count}");
            }
        }
        await editor.ShowSectionAsync(1);
        editor.OpenTool("Highlights");
        var videoViewport=(SmoothPanel)window.Controls.Find("EditorSection1",true).Single();
        videoViewport.ScrollTo(int.MaxValue);
        await Task.Delay(350);
        var remove=window.Controls.Find("RemoveClipMarker",true).Single();
        var removeBounds=videoViewport.RectangleToClient(remove.RectangleToScreen(remove.ClientRectangle));
        Require(removeBounds.Bottom<=videoViewport.ClientSize.Height&&removeBounds.Top>=0,"Remove marker cannot scroll fully into view.");
        Require(!window.Controls.Find("EditorBottomFade1",true).Single().Visible,"The bottom fade obscures Remove marker.");
        editor.OpenTool("Trim");
        foreach(var input in Descendants(editor).OfType<ClipTimeInput>())
            Require(input.Bottom<=input.Parent!.ClientSize.Height&&input.Height>=30,"A trim timecode border is clipped.");
        var blue=((EditorToolGroup)window.Controls.Find("ToolGroupFiltercontrols",true).Single()).SectionTint;
        Require(((ModernSlider)window.Controls.Find("FilterStrength",true).Single()).AccentTint==blue,"Filter strength uses the wrong section color.");
        var soundToggle=(RoundedButton)window.Controls.Find("ShowSoundEffectsTracks",true).Single();
        if(!soundToggle.Emphasized)soundToggle.PerformClick();
        window.Controls.Find("Sidebar",true).Single().Controls.OfType<Button>().Single(button=>button.Text=="Home").PerformClick();
        await window.Controls.OfType<UiTransition>().Single().Completion;await Task.Delay(400);
        Require(!motion.CoversNativeVideo&&!editor.Timeline.HasMotionSelection,"Leaving the editor retained effect feedback.");
        Require(!window.OwnedForms.Any(form=>form.Visible&&form.GetType().Name=="TransitionCover"),"An editor overlay remained over Home.");
        File.WriteAllLines(Path.Combine(evidence,"card-motion.txt"),report);
        await editor.ShowSectionAsync(0);
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach(Control child in parent.Controls)
        {yield return child;foreach(var descendant in Descendants(child))yield return descendant;}
    }
}
