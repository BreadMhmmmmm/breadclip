using System.Reflection;
using System.Runtime.CompilerServices;
using InstantReplay.Tray;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Buffer;
internal static class MicrophonePaneChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool value,string why){if(!value)throw new InvalidDataException(why);}
    private static T Field<T>(object owner,string name)=>(T)owner.GetType().GetField(name,Flags)!.GetValue(owner)!;
    internal static void Core()
    {
        // No devices or capture streams: exercise the exact recorder getters with deterministic signal buffers.
        var recorder=(RollingRecorder)RuntimeHelpers.GetUninitializedObject(typeof(RollingRecorder));
        WasapiPcmBuffer Signal(float peak)
        {
            var signal=(WasapiPcmBuffer)RuntimeHelpers.GetUninitializedObject(typeof(WasapiPcmBuffer));
            typeof(WasapiPcmBuffer).GetField("_peak",Flags)!.SetValue(signal,peak);
            typeof(WasapiPcmBuffer).GetField("_peakAt",Flags)!.SetValue(signal,Environment.TickCount64);return signal;
        }
        void Set(string name,object? value)=>typeof(RollingRecorder).GetField(name,Flags)!.SetValue(recorder,value);
        Set("_mix",new AudioMixSettings(1,.5,1));Set("_audio",Signal(1));Set("_discord",Signal(1));
        Require(recorder.MicrophoneLevel==0,"System/Discord leaked into microphone meter.");
        var inputA=Signal(.2f);Set("_microphone",inputA);Require(Math.Abs(recorder.MicrophoneLevel-.1)<.0001,"Recording mic gain was ignored.");
        var inputB=Signal(.8f);Set("_microphone",inputB);Require(Math.Abs(recorder.MicrophoneLevel-.4)<.0001,"Meter did not follow recording input swap.");
        Set("_mix",new AudioMixSettings(1,0,1));Require(recorder.MicrophoneLevel==0,"Muted microphone still indicated audio.");
        Set("_mix",new AudioMixSettings(1,4,1));Require(recorder.MicrophoneLevel==1,"Boosted signal exceeds meter range.");
        typeof(WasapiPcmBuffer).GetField("_peakAt",Flags)!.SetValue(inputB,Environment.TickCount64-300);Require(recorder.MicrophoneLevel==0,"Old packet remained visible.");
        Require(MicrophoneMeter.Extent(0)==0&&MicrophoneMeter.Extent(float.NaN)==0&&MicrophoneMeter.Extent(1)==1&&MicrophoneMeter.Extent(.1f)>MicrophoneMeter.Extent(.01f),"Meter dB mapping is invalid.");
    }
    internal static async Task RunAsync(RecorderWindow window,string evidence,bool meterOnly=false)
    {
        window.WindowState=FormWindowState.Normal;window.Show();window.Activate();window.ClientSize=new(1536,1024);await Task.Delay(150);
        var meter=window.Controls.Find("RecordingMicrophoneMeter",true).OfType<MicrophoneMeter>().Single();
        var amplitude=.03f;var active=true;meter.SetSource(()=>amplitude,()=>active);for(var wait=0;wait<40&&meter.DisplayedLevel==0;wait++)await Task.Delay(50);
        Require(meter.Width>=100&&meter.Height==14&&meter.DisplayedLevel>0&&meter.Sampling,$"Segmented microphone meter did not react: size={meter.Size}, level={meter.DisplayedLevel}, sampling={meter.Sampling}, visible={meter.Visible}, state={window.WindowState}.");
        var card=meter.Parent!;
        var input=card.Controls.Find("MicrophoneDevice",true).Single();
        Require(meter.Bottom<input.Top&&meter.Right<=card.ClientSize.Width,"Mic meter overlaps the input or exceeds its card.");
        using(var blocks=new Bitmap(meter.Width,meter.Height)){meter.DrawToBitmap(blocks,new(Point.Empty,blocks.Size));Require(blocks.GetPixel(1,7).ToArgb()!=blocks.GetPixel(blocks.Width-2,7).ToArgb(),"Meter does not distinguish lit/unlit segments.");}
        var quiet=meter.DisplayedLevel;amplitude=.7f;for(var wait=0;wait<40&&meter.DisplayedLevel<=quiet;wait++)await Task.Delay(50);Require(meter.DisplayedLevel>quiet,$"Mic meter did not react to louder speech: sampling={meter.Sampling}, visible={meter.Visible}, state={window.WindowState}.");Save("mic-active.png");
        var peak=meter.DisplayedLevel;amplitude=0;for(var wait=0;wait<40&&meter.DisplayedLevel>=peak;wait++)await Task.Delay(20);Require(meter.DisplayedLevel>0&&meter.DisplayedLevel<peak,"Meter release is abrupt or stuck.");
        window.Hide();Require(meter.DisplayedLevel==0&&!meter.Sampling,"Hidden meter retained a stale peak.");window.Show();window.Activate();
        active=false;meter.RefreshActivity();Require(meter.DisplayedLevel==0&&!meter.Sampling,"Inactive mic meter retained activity/polling.");
        var context=Field<TrayApplicationContext>(window,"_context");meter.SetSource(()=>context.MicrophoneLevel,()=>context.MicrophoneLive);
        if(meterOnly){Console.WriteLine("PASS segmented microphone meter signal mapping, lit/unlit rendering, speech attack/release, hidden/inactive reset and layout containment.");return;}
        var sidebar=window.Controls.Find("Sidebar",true).Single();
        var originalSidebar=sidebar.Width;
        var clip=window.Gallery.Clips.First();window.OpenClip(clip);await window.PreviewLoad;window.Preview.Pause();await Task.Delay(120);
        Require(sidebar.Width==68,"Opening a clip did not collapse main navigation.");
        Require(!Field<Label>(window,"_pageSubtitle").Visible,"Duplicate editor subtitle is visible.");
        var editor=window.Editor;var move=window.Controls.Find("MoveEditorTools",true).OfType<RoundedButton>().Single();
        var header=Field<GlassLayout>(editor,"_inspectorHeader");var history=window.Controls.Find("EditorHistory",true).Single();
        Require(header.Contains(history)&&history.Top<=3&&history.Bottom<=header.Height&&move.Bottom<=header.Height,"History/dock controls exceed the header row.");
        foreach(var name in new[]{"UndoEdit","RedoEdit","ResetAllEdits"})
        {
            var button=window.Controls.Find(name,true).OfType<RoundedButton>().Single();
            Require(history.Contains(button)&&button.Height==36&&button.RaisedSurface,"Header history button border is inconsistent.");
            Require(button.Bottom+button.Margin.Bottom<=history.Height,"History button border clips vertically.");
        }
        var toggle=Field<Button>(window,"_inspectorToggle");Require(toggle.Parent==header,"Collapse control is not in the top header.");
        Require(move.Glyph=="\uE90C","Move left is not the panel docking icon.");
        var transition=Field<UiTransition>(window,"_transition");
        for(var i=0;i<4;i++)
        {
            window.Preview.Play();await Task.Delay(90);var before=window.Preview.Position;
            move.PerformClick();await transition.Completion;await Task.Delay(40);
            Require(window.Preview.IsPlaying,"Docking did not resume playback.");
            Require((window.Preview.Position-before).TotalSeconds<.3,"Video advanced under its frozen snapshot during docking.");
            Require(move.Glyph==(window.InspectorOnRight?"\uE90C":"\uE90D"),"Dock arrow points the wrong way.");
            window.Preview.Pause();Save($"docked-{i}.png");
            window.ToggleInspector();await window.InspectorMotion;await Task.Delay(40);
            Require(Math.Abs(toggle.Left+toggle.Width/2d-editor.Width/2d)<1,"Collapsed chevron lost centering.");
            window.ToggleInspector();await window.InspectorMotion;await Task.Delay(40);
        }
        var frame=window.Controls.Find("EditorPreviewFrame",true).OfType<EditorPreviewFrame>().Single();Require(frame.Padding.All>=3&&frame.Region is not null,"Video/transport frame is missing.");
        var advanced=window.Controls.Find("ShareAdvancedSettings",true).OfType<EditorToolGroup>().Single();
        Require(!advanced.Expanded,"Advanced settings opened by default.");
        var actions=window.Controls.Find("EditorActions",true).Single();Require(advanced.Contains(actions),"Extra export actions take space outside Advanced.");
        Require(Field<System.Windows.Media.RectangleGeometry>(window.Preview,"_viewClip").RadiusX>0,"Video image is not rounded.");
        var play=Field<RoundedButton>(window.Preview,"_toggle");Require(play.RaisedSurface&&play.Text.Contains("Play"),"Playback primary button is not labelled/raised.");
        var share=window.Controls.Find("ShareClip",true).OfType<Button>().FirstOrDefault();
        Require(Field<TableLayoutPanel>(editor,"_inspectorLayout").RowStyles.Cast<RowStyle>().Last().Height==76,"Share row is not taller.");
        using(var dialog=new ResetEditsDialog()){dialog.Show(window);await Task.Delay(100);using var picture=new Bitmap(dialog.Width,dialog.Height);using(var g=Graphics.FromImage(picture))g.CopyFromScreen(dialog.Location,Point.Empty,picture.Size);picture.Save(Path.Combine(evidence,"reset-dialog.png"));Require(dialog.Padding.All>=8&&dialog.Region is not null,"Reset border has no rounded inset.");dialog.Controls.Find("CancelResetEdits",true).OfType<Button>().Single().PerformClick();}
        await editor.ShowSectionAsync(0);
        File.WriteAllText(Path.Combine(evidence,"header-geometry.txt"),$"header={header.Size} history={history.Bounds} move={move.Bounds} glyph={move.Glyph} enabled={move.Enabled} content={Field<double>(move,"_contentVisibility")}");
        using(var b=new Bitmap(move.Width,move.Height)){move.DrawToBitmap(b,new(Point.Empty,b.Size));b.Save(Path.Combine(evidence,"move-button.png"));}
        Save("export-default.png");advanced.SetExpanded(true);await advanced.Expansion;Save("export-advanced.png");
        var body=Field<FlowLayoutPanel>(advanced,"_body");Require(actions.Right<=body.Width+1,"Expanded exports exceed advanced width.");advanced.SetExpanded(false);await advanced.Expansion;
        foreach(var size in new[]{new Size(1536,1024),new Size(1060,760)})
        {
            window.ClientSize=size;await Task.Delay(150);
            foreach(var section in new[]{0,1,2,3}){await editor.ShowSectionAsync(section);Save($"section-{size.Width}-{section}.png");}
        }
        window.ClientSize=new(1536,1024);await Task.Delay(100);
        sidebar.Controls.OfType<Button>().Single(b=>b.Text=="Clips").PerformClick();await transition.Completion;await Task.Delay(80);
        Require(sidebar.Width==originalSidebar,"Leaving editor did not restore main navigation preference.");
        window.OpenClip(clip);await window.PreviewLoad;window.Preview.Pause();await Task.Delay(100);
        Require(sidebar.Width==68,"Reopening editor did not collapse main navigation.");
        var originalLength=new FileInfo(clip.Path).Length;
        var operation=editor.SaveAsync();var cancel=Field<RoundedButton>(editor,"_cancel");
        Require(editor.Busy&&cancel.Visible&&cancel.Enabled,"Advanced export moved Cancel under a disabled ancestor.");cancel.PerformClick();await operation.WaitAsync(TimeSpan.FromSeconds(90));
        Require(!editor.Busy,"Cancelled export did not recover.");await editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(90));
        Require(editor.LastExportPath is{} result&&new FileInfo(result).Length>0&&new FileInfo(clip.Path).Length==originalLength,"Export failed or changed the source.");
        Console.WriteLine("PASS Discord-style segmented microphone meter attack/release and idle polling, header history borders, panel dock icons/top collapse, automatic editor navigation collapse/restore, rounded video and reset dialog, taller Share, four playing-video dock/resume cycles, shared preview frame, closed-by-default advanced exports, live cancellation/successful export and compact/wide tabs.");
        void Save(string name){window.Refresh();using var b=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(window.Location,Point.Empty,b.Size);b.Save(Path.Combine(evidence,name));}
    }
}

