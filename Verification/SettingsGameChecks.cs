using System.Reflection;
using Microsoft.Win32;
using InstantReplay.Tray;

internal static class SettingsGameChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    internal static void StartupAndEdge()
    {
        var executable=@"C:\Bread Clip\InstantReplay.Tray.exe";var data=@"C:\Users\Example\AppData\Local\InstantReplay";
        Require(WindowsStartup.Command(executable,data)=="\""+executable+"\" --startup --data-directory \""+data+"\"","Startup path is not quoted or not tray-only.");
        foreach(var invalid in new[]{"relative.exe",@"C:\Windows\cmd.exe","C:\\Bad\"Path\\InstantReplay.Tray.exe"})
        { var rejected=false;try{WindowsStartup.Command(invalid,data);}catch(ArgumentException){rejected=true;}Require(rejected,"Unsafe startup command accepted."); }
        Require(WindowsStartup.TryReadArguments(["--startup","--data-directory",data],out var actual)&&actual==data,"Startup lost its existing physical data directory.");
        Require(!WindowsStartup.TryReadArguments(["--startup","--data-directory","relative"],out _),"Relative startup data path accepted.");
        using(var fixture=new Fixture())
        {
            var settings=Path.Combine(fixture.Root,"settings.json");File.WriteAllText(settings,"{}");
            Require(WindowsStartup.EffectiveDataDirectory(fixture.Root)==Path.GetDirectoryName(WindowsStorage.ResolveFile(settings)),"Startup did not resolve a file-virtualized data directory.");
        }
        var path=@"Software\BreadClip.Verification\"+Guid.NewGuid().ToString("N");
        try
        {
            using var key=Registry.CurrentUser.CreateSubKey(path,true);key.SetValue("OtherApp","unchanged");
            WindowsStartup.Write(key,true,executable,data);Require((string?)key.GetValue("BreadClip")==WindowsStartup.Command(executable,data),"Startup enable did not persist.");
            WindowsStartup.Write(key,false,executable,data);Require(key.GetValue("BreadClip") is null&&(string?)key.GetValue("OtherApp")=="unchanged","Disabling startup touched another app.");
        }
        finally{Registry.CurrentUser.DeleteSubKey(path,false);}
        using var shape=IndicatorGeometry.Shape(new(155,0,95,28.8f),IndicatorShape.EdgeTab);
        using var attached=IndicatorGeometry.AlignedTransform(shape,new(405,82),0,.5,0,cropTopEdge:true);shape.Transform(attached);
        Require(shape.GetBounds().Top==-2,"Top attachment retained an antialias gap.");
        Require(new CreatorSettings().AutoGameFps&&System.Text.Json.JsonSerializer.Deserialize<CreatorSettings>("{}")!.AutoGameFps,"Automatic FPS migration is off by default.");
    }
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var context=(TrayApplicationContext)typeof(RecorderWindow).GetField("_context",Flags)!.GetValue(window)!;
        var sidebar=(NavigationSidebar)window.Controls.Find("Sidebar",true).Single();var motion=window.Controls.OfType<UiTransition>().Single();
        async Task Route(string title){sidebar.Controls.OfType<Button>().Single(b=>b.Text==title).PerformClick();await motion.Completion;}
        await Route("Settings");
        var settings=(PreferencePages)window.Controls.Find("Settings",true).Single();
        foreach(var size in new[]{new Size(1560,950),new Size(1060,900)})
        {
            window.Size=size;await Task.Delay(150);
            for(var i=0;i<4;i++)
            {
                await settings.ShowAsync(i);await Task.Delay(60);
                Require(settings.Selected==i,"Settings selected the wrong category");
                var visible=settings.Controls.Find("SettingsPage"+i,true).Single();
                Require(visible.Visible&&visible.Width>600,"Settings category lost its content width");
                var actions=window.Controls.Find("SettingsApplyBar",true).Single();
                Require(actions.Visible&&actions.Height>=60&&!actions.RectangleToScreen(actions.ClientRectangle).IntersectsWith(visible.RectangleToScreen(visible.ClientRectangle)),"Apply footer overlaps settings");
                Save($"settings-{size.Width}-{i}.png");
            }
        }
        Require(window.Controls.Find("StartWithWindows",true).Single() is CheckBox,"Windows startup option missing");
        Require(!context.IsRecording,"Settings navigation unexpectedly started recording");
        var games=ForegroundGameTracker.FindRunning();
        if(games.Length>0)
        {
            Require(context.DetectedGameTarget is not null&&games.Any(g=>g.Id==context.DetectedGameTarget.Id),"Running game was not detected without opening the FPS dialog");
        }
        await Route("Customisation");
        var custom=(CustomisationPage)window.Controls.Find("CustomisationPage",true).Single();
        for(var i=0;i<4;i++){await custom.ShowSectionAsync(i);Require(custom.SelectedSection==i,"Customisation failed to navigate");Save($"customisation-{i}.png");}
        var navigation=(NavigationSidebar)custom.Controls.Find("CustomisationSections",true).Single();
        Require(navigation.Controls.OfType<RoundedButton>().All(b=>b.Glyph is not null&&b.StackedIcon),"Customisation category icons missing");
        var appearance=context.Appearance;context.SetAppearance(appearance with{Theme=AppTheme.Light});
        await Route("Settings");await settings.ShowAsync(0);Save("settings-light.png");
        await Route("Customisation");await custom.ShowSectionAsync(0);Save("customisation-light.png");context.SetAppearance(appearance);
        await Route("Clips");await window.Gallery.PrepareVisibleThumbnailsAsync();Save("clips-redesign.png");
        var cards=(Rectangle[])typeof(ClipGallery).GetField("_cardLayout",Flags)!.GetValue(window.Gallery)!;
        var poster=(Rectangle)typeof(ClipGallery).GetMethod("PosterBounds",Flags)!.Invoke(window.Gallery,[cards[0]])!;
        Require(poster.Left-cards[0].Left==12&&cards[0].Bottom-poster.Bottom>=80,"New media rim has no card/label breathing room");
        await Route("Home");Require(window.Controls.Find("CheckGameImpact",true).Single().Visible,"FPS action disappeared after returning Home");Save("home-auto-fps.png");
        Console.WriteLine("PASS category navigation at compact/wide sizes, shared icon headers, startup option, automatic game probe, stable recording state and redesigned clip media/footer geometry");
        void Save(string name){using var image=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(window.Location,Point.Empty,image.Size);image.Save(Path.Combine(evidence,name));}
    }
}
