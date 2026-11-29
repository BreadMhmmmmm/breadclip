using System.Reflection;
using InstantReplay.Tray;

internal static class ShareFormChecks
{
    private static void Require(bool value,string message){if(!value)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var source=window.Gallery.Clips.First(c=>c.Name=="source.mp4");window.OpenClip(source);await window.PreviewLoad;
        var editor=window.Editor;var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var preset=window.Controls.Find("SharingPreset",true).OfType<ComboBox>().Single();
        preset.SelectedItem=preset.Items.OfType<SharingPreset>().Single(p=>p.Name=="Tiny clip");
        var limit=(NumericUpDown)typeof(PreviewEditor).GetField("_presetLimit",flags)!.GetValue(editor)!;
        var fit=window.Controls.Find("FitUploadLimit",true).OfType<ModernCheckBox>().Single();
        window.Controls.Find("ShareQuality2",true).OfType<Button>().Single().PerformClick();
        Require(editor.ShareOptions.Quality==2&&!editor.ShareOptions.Discord,"Preset/segmented quality did not update sharing options");
        fit.Checked=true;Require(editor.ShareOptions.Discord&&!limit.Enabled,"Automatic upload limit did not disable the custom field");
        fit.Checked=false;limit.Value=3;
        Require(window.Controls.Find("ShareAdvancedSettings",true).OfType<EditorToolGroup>().Single().Expanded&&limit.Enabled,"Custom limit did not reveal its controls");
        window.Controls.Find("ShareQuality0",true).OfType<Button>().Single().PerformClick();
        window.Controls.Find("Trim end in seconds",true).OfType<NumericUpDown>().Single().Value=2;
        var summary=window.Controls.Find("ShareOutputSummary",true).Single();
        Require(summary.AccessibleName!.Contains("480p")&&summary.AccessibleName.Contains("2 s"),"Output summary did not follow quality and trim");
        Exception? failure=null;var handled=false;
        using var timer=new System.Windows.Forms.Timer{Interval=40};
        timer.Tick+=async(_,_)=>
        {
            var dialog=Application.OpenForms.OfType<CompressionDialog>().FirstOrDefault();if(dialog is null||handled)return;handled=true;timer.Stop();
            try
            {
                Require(dialog.Controls.Find("ShareQuality",true).OfType<CompressionChoices>().Single().SelectedIndex==0&&dialog.Controls.Find("ShareDestination",true).OfType<CompressionChoices>().Single().SelectedIndex==1&&dialog.Controls.Find("ShareCustomLimit",true).OfType<NumericUpDown>().Single().Value==3,"Share reopened compression with stale preset defaults");
                await dialog.StartCompressionAsync().WaitAsync(TimeSpan.FromSeconds(45));
                Require(dialog.Result is{} result&&result.Bytes>0&&result.Bytes<=ShareUploadLimit.TargetBytes(3_000_000),"Share form options did not produce a file inside the chosen limit");
                dialog.Controls.OfType<Control>().SelectMany(All).OfType<Button>().Single(b=>b.Text=="Done").PerformClick();
            }
            catch(Exception error){failure=error;await dialog.CancelAndWaitAsync();}
        };
        timer.Start();await window.CompressSelectedAsync().WaitAsync(TimeSpan.FromSeconds(100));
        Require(handled,"Share did not open compression");if(failure is not null)throw failure;
        Require(!editor.Busy&&window.Preview.Duration>TimeSpan.Zero&&editor.Timeline.TrackCount>0,"Share handoff failed to restore the editor");
        preset.SelectedItem=preset.Items.OfType<SharingPreset>().Single(p=>p.Native);
        Require(editor.ShareOptions.Native&&!editor.ShareOptions.Discord&&!fit.Visible,"Native preset kept a hidden upload limit active");
        Require(summary.AccessibleName!.Contains("Native MP4"),"Native output summary did not update");
        Exception? nativeFailure=null;var nativeHandled=false;
        using var nativeTimer=new System.Windows.Forms.Timer{Interval=40};
        nativeTimer.Tick+=async(_,_)=>
        {
            var dialog=Application.OpenForms.OfType<CompressionDialog>().FirstOrDefault();if(dialog is null||nativeHandled)return;nativeHandled=true;nativeTimer.Stop();
            try
            {
                Require(dialog.Controls.Find("ShareDestination",true).OfType<CompressionChoices>().Single().SelectedIndex==2&&!dialog.Controls.Find("ShareQuality",true).Single().Enabled,"Native handoff enabled compression constraints");
                Require(dialog.Controls.Find("NativeShareFormat",true).Single().Visible,"Native review still displays a compressed quality label");
                dialog.Update();await Task.Delay(150);using(var nativeView=new Bitmap(dialog.Width,dialog.Height)){dialog.DrawToBitmap(nativeView,new(Point.Empty,nativeView.Size));nativeView.Save(Path.Combine(evidence,"native-review.png"));}
                var input=window.Preview.LoadedPath!;await dialog.StartCompressionAsync().WaitAsync(TimeSpan.FromSeconds(45));
                Require(dialog.Result is{} result&&result.Bytes>0&&!result.Reencoded,"Native share did not produce a stream-copied file");
                await Task.Run(()=>NativeShareChecks.AssertSameMedia(input,dialog.Result!.Path));
                var data=dialog.CreateFileDropData();Require(data.GetFileDropList() is{Count:1} paths&&paths[0] is{} dropPath&&new FileInfo(dropPath).Length>0,"Native result did not supply a nonempty draggable file");
                dialog.Controls.OfType<Control>().SelectMany(All).OfType<Button>().Single(b=>b.Text=="Done").PerformClick();
            }
            catch(Exception error){nativeFailure=error;await dialog.CancelAndWaitAsync();}
        };
        nativeTimer.Start();await window.CompressSelectedAsync().WaitAsync(TimeSpan.FromSeconds(100));
        Require(nativeHandled,"Native share did not open its review dialog");if(nativeFailure is not null)throw nativeFailure;
        preset.SelectedItem=preset.Items.OfType<SharingPreset>().Single(p=>p.Name=="Discord free");
        var advanced=window.Controls.Find("ShareAdvancedSettings",true).OfType<EditorToolGroup>().Single();
        advanced.SetExpanded(false,animate:false);await Task.Delay(100);var small=advanced.Height;
        var heights=new List<int>();var openClock=System.Diagnostics.Stopwatch.StartNew();advanced.SetExpanded(true);var openCallMs=openClock.Elapsed.TotalMilliseconds;
        for(var i=0;i<24;i++){heights.Add((int)Math.Round(editor.DisclosureHeight??advanced.BodyHeight));await Task.Delay(12);}
        Require(heights.Zip(heights.Skip(1),(a,b)=>b>=a).All(ok=>ok)&&advanced.Height>small,"Advanced opening reversed or did not reveal controls");
        var openHeights=heights.ToArray();var expanded=advanced.Height;heights.Clear();var closeClock=System.Diagnostics.Stopwatch.StartNew();advanced.SetExpanded(false);var closeCallMs=closeClock.Elapsed.TotalMilliseconds;
        for(var i=0;i<24;i++){heights.Add((int)Math.Round(editor.DisclosureHeight??advanced.BodyHeight));await Task.Delay(12);}
        Require(heights.Zip(heights.Skip(1),(a,b)=>b<=a).All(ok=>ok)&&advanced.Height==small,"Advanced closing reversed or did not restore its height");
        File.WriteAllLines(Path.Combine(evidence,"advanced-motion.txt"),[$"Open call {openCallMs:F2} ms: {string.Join(",",openHeights)}",$"Close call {closeCallMs:F2} ms: {string.Join(",",heights)}"]);
        Require(!UiMotion.Enabled||openHeights.Distinct().Count()>=3&&heights.Distinct().Count()>=3,"Advanced settings jumped instead of presenting intermediate heights");
        advanced.SetExpanded(true);await Task.Delay(35);advanced.SetExpanded(false);await Task.Delay(35);advanced.SetExpanded(true);await editor.SectionTransition;await ((Task)typeof(EditorToolGroup).GetField("_expansion",flags)!.GetValue(advanced)!);
        Require(!advanced.MotionRunning&&advanced.Height==expanded,"Rapid Advanced reversal left a stale reveal");advanced.SetExpanded(false,animate:false);
        foreach(var size in new[]{new Size(1060,760),new Size(1542,971)})
        {window.ClientSize=size;window.Invalidate(true);window.Update();await Task.Delay(650);await UiPolishChecks.CheckEditorButtonsAsync(window);using var capture=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(capture))g.CopyFromScreen(window.Location,Point.Empty,capture.Size);capture.Save(Path.Combine(evidence,$"share-form-{size.Width}.png"));}
        Console.WriteLine("PASS Native review/stream-copy/drag file, smooth Advanced open/close/reversal, bottom Share, segmented quality, presets, automatic/custom upload limits, live summary, actual compression handoff, bounded output and compact/wide recovery");
    }
    private static IEnumerable<Control> All(Control parent)=>new[]{parent}.Concat(parent.Controls.Cast<Control>().SelectMany(All));
}

