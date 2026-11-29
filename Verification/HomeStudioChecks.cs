using System.Reflection;
using InstantReplay.Tray;
using InstantReplay.Poc.Audio;

internal static class HomeStudioChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var dashboard=(DashboardView)typeof(RecorderWindow).GetField("_dashboard",Flags)!.GetValue(window)!;
        var latest=window.Controls.Find("DashboardRecent",true).Single();var clips=window.Controls.Find("DashboardClips",true).Single();
        var audio=(AudioDevicesCard)window.Controls.Find("DashboardAudioDevices",true).Single();var system=(Button)window.Controls.Find("DashboardPerformance",true).Single();
        foreach(var size in new[]{new Size(1651,953),new Size(1060,900)})
        {
            window.Size=size;await Task.Delay(220);await dashboard.PrepareVisibleAsync();await dashboard.RefreshAudioDevicesAsync();await Task.Delay(120);
            Require(clips.Left<latest.Left&&clips.Width>latest.Width,"Studio lost the dominant Saved clips column");
            Require(system.Top>=latest.Bottom+12&&audio.Top>=system.Bottom,"Studio utility rows overlap");
            Require(!new[]{clips.Bounds,latest.Bounds,audio.Bounds,system.Bounds}.SelectMany((a,i)=>new[]{clips.Bounds,latest.Bounds,audio.Bounds,system.Bounds}.Skip(i+1).Select(a.IntersectsWith)).Any(v=>v),"Studio regions overlap");
            Require(((DashboardTile)clips).FlatSurface&&((DashboardTile)latest).FlatSurface&&((DashboardTile)system).SummaryOnly,"Studio retained bulky cards");
            var dock=(RecordingToolbar)window.Controls.Find("CaptureToolbar",true).Single();
            Require(dock.SettingsBounds.Height==128,"Existing two-row dock changed height");
            var title=(Label)typeof(RecorderWindow).GetField("_pageTitle",Flags)!.GetValue(window)!;
            var subtitle=(Label)typeof(RecorderWindow).GetField("_pageSubtitle",Flags)!.GetValue(window)!;
            Require(title.Text=="Home"&&title.Font.Size==24&&!subtitle.Visible,"Home header still has a subtitle or small heading");
            var dockTop=dock.PointToScreen(Point.Empty).Y;
            var navigation=(NavigationSidebar)window.Controls.Find("Sidebar",true).Single();
            navigation.Controls.OfType<Button>().Single(b=>b.Text=="Clips").PerformClick();
            await window.Controls.OfType<UiTransition>().Single().Completion;
            Save($"clips-{size.Width}.png");
            Require(title.Text=="Clips"&&!subtitle.Visible&&dock.PointToScreen(Point.Empty).Y==dockTop,$"Home/Clips header: title={title.Text}, subtitle={subtitle.Visible}, dock={dock.PointToScreen(Point.Empty).Y} (Home {dockTop}), title height={title.Height}");
            navigation.Controls.OfType<Button>().Single(b=>b.Text=="Home").PerformClick();
            await window.Controls.OfType<UiTransition>().Single().Completion;
            var check=window.Controls.Find("CheckGameImpact",true).Single();
            Require(system.Bounds.Contains(check.Bounds),"FPS action escaped the System card");
            Save($"home-{size.Width}.png");
        }
        Require(audio.HomeInline&&audio.Visible&&audio.Controls.Find("MicrophoneDevice",true).Single().Visible,"Microphone selector is not directly available on Home");
        Require(!Application.OpenForms.Cast<Form>().Any(f=>f.Text=="Bread Clip — Audio"),"Inline audio opened a menu");
        var sourceClips=window.Gallery.Clips.ToArray();Require(sourceClips.Length>=7,"Use at least seven fixture clips");
        var gallery=(ClipGallery)window.Controls.Find("DashboardSavedClips",true).Single();
        foreach(var count in new[]{6,7,8,6})
        {
            dashboard.UpdateClips(sourceClips.Take(count).ToArray());await Task.Delay(70);await dashboard.PrepareVisibleAsync();
            var boxes=(Rectangle[])typeof(ClipGallery).GetField("_cardLayout",Flags)!.GetValue(gallery)!;
            Require(boxes.Length==count,"Home omitted clips when the column count changed");
            var firstRow=boxes.Count(box=>box.Top==boxes.First().Top);
            Require(firstRow==(count>6?3:2),$"{count} clips produced {firstRow} columns");
            Console.WriteLine($"PASS {count} saved clips: {firstRow} columns");Save($"columns-{count}.png");
        }
        dashboard.UpdateClips(sourceClips.Take(7).ToArray());
        var custom=new AppearancePreferences();dashboard.Configure(custom with{Home=custom.Home.Select(item=>item.Widget==HomeWidget.Clips?item with{Wide=true}:item).ToArray()});
        await Task.Delay(70);var customBoxes=(Rectangle[])typeof(ClipGallery).GetField("_cardLayout",Flags)!.GetValue(gallery)!;
        Require(customBoxes.Count(box=>box.Top==customBoxes.First().Top)==3,"Custom Home layout ignored the seven-clip rule");dashboard.Configure(custom);dashboard.UpdateClips(sourceClips);
        var loggedFailure=false;
        using(var card=new AudioDevicesCard((name,error)=>{if(name=="microphone_selection_ui_failed"&&error is IOException)loggedFailure=true;else throw error;}){HomeInline=true,Compact=true,Size=new(360,164)})
        {
            await card.RefreshDevicesAsync();card.UpdateState(true,null,true,"Test input");
            var input=(ComboBox)card.Controls.Find("MicrophoneDevice",true).Single();var choice=new AudioInputDevice("verification-microphone","Verification microphone");
            input.Items.Add(choice);input.SelectedItem=choice;card.PerformLayout();
            var apply=card.Controls.Find("ApplyMicrophoneDevice",true).Single();Require(apply.Visible&&apply.Enabled,"Inline selection has no Apply action");
            string? applied=null;var fail=true;card.InputApplyRequested+=id=>{if(fail)throw new IOException("Test device failure");applied=id;card.UpdateState(true,id,true,"Applied");return Task.FromResult(true);};
            Require(!await card.ApplySelectedAsync()&&loggedFailure,"Failed input apply was not reported");card.PerformLayout();
            Require(card.Controls.OfType<Label>().Any(label=>label.Text.Contains("Input change failed")),"Inline layout erased the input error");fail=false;
            Require(await card.ApplySelectedAsync()&&applied==choice.Id&&!apply.Visible,"Inline input did not reach the existing apply callback");
        }
        using(var image=new Bitmap(180,120))
        {
            using(var g=Graphics.FromImage(image)){g.Clear(WindowTheme.Background);g.FillRectangle(Brushes.Blue,20,20,140,80);WindowTheme.DrawVideoGlassFrame(g,new(20,20,140,80),10);WindowTheme.DrawFadingDivider(g,8,0,120,96);}
            Require(image.GetPixel(90,60).ToArgb()==Color.Blue.ToArgb(),"Glass frame tinted the video content");
            Require(image.GetPixel(90,18).ToArgb()!=WindowTheme.Background.ToArgb(),"Default glass rim is missing");
            var top=image.GetPixel(8,1);var middle=image.GetPixel(8,60);var bottom=image.GetPixel(8,118);
            Require(Math.Abs(top.R-WindowTheme.Background.R)<Math.Abs(middle.R-WindowTheme.Background.R)&&Math.Abs(bottom.R-WindowTheme.Background.R)<Math.Abs(middle.R-WindowTheme.Background.R),"Divider ends do not soften into the canvas");
            image.Save(Path.Combine(evidence,"glass-divider-pixels.png"));
        }
        system.PerformClick();await Task.Delay(100);var stats=Application.OpenForms.OfType<RecorderStatsWindow>().Single();stats.Close();
        window.Controls.Find("HomeScreenEditor",true).OfType<HomeScreenEditor>().Single().Begin();await Task.Delay(100);
        Require(window.Controls.Find("HideHomeAudio",true).Single().Visible,"Studio cannot edit Audio");
        window.Controls.Find("HomeScreenEditor",true).OfType<HomeScreenEditor>().Single().Finish(true);
        Console.WriteLine("PASS Studio Home at source/compact sizes, original dock height, distinct dominant library, inline microphone selection/apply, glass frame/divider rendering and six/seven-clip column switching, live-stats pop-out and arrange handles");
        void Save(string name){using var image=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(window.Location,Point.Empty,image.Size);image.Save(Path.Combine(evidence,name));}
    }
}
