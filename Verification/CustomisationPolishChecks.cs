using System.Reflection;
using InstantReplay.Tray;
using NAudio.Wave;

internal static class CustomisationPolishChecks
{
    private const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Instance;
    private static void Require(bool value,string message){if(!value)throw new InvalidDataException(message);}
    internal static void PreferencesAndSound()
    {
        var current=new AppearancePreferences { IndicatorX=.15,IndicatorY=.7,IndicatorRotation=45,SaveSoundVolume=400,LaunchAnimation=LaunchAnimation.CrumbTrail };
        foreach(var preset in IndicatorStylePreset.All)
        {var p=preset.Apply(current).Validate();Require(preset.Matches(p)&&p.IndicatorX==current.IndicatorX&&p.IndicatorY==current.IndicatorY&&p.IndicatorRotation==45,"Style changed placement or did not select itself");}
        Require(IndicatorColourPreset.All.Single(p=>p.Inverted).Apply(current).IndicatorVisual==IndicatorVisual.Inverted,"Inverted palette missing");
        foreach(var cue in new[]{SaveCue.SoftChime,SaveCue.Pop,SaveCue.Arcade,SaveCue.Coin,SaveCue.LevelUp,SaveCue.Achievement,SaveCue.Digital,SaveCue.Click,SaveCue.Victory})
        {
            double Peak(float gain){using var wav=new WaveFileReader(new MemoryStream(ConfirmationSounds.BuiltIn(cue,gain)));var bytes=new byte[wav.Length];wav.ReadExactly(bytes);return Enumerable.Range(0,bytes.Length/2).Max(i=>Math.Abs((double)BitConverter.ToInt16(bytes,i*2))/32768);}
            Require(Peak(4)>Peak(1)*2.8&&Peak(4)<1,"Boost did not increase cue output or clipped PCM");
        }
        foreach(var value in new[]{-10f,-2f,-1f,0f,.5f,1f,2f,10f})Require(Math.Abs(ConfirmationSounds.Limited(value))<=1,"Limiter escaped PCM range");
        using var fixture=new Fixture();current.Save(fixture.Root);var restored=AppearancePreferences.Load(fixture.Root,new InstantReplay.Poc.Diagnostics.JsonLog(TextWriter.Null));
        Require(restored.SaveSoundVolume==400&&restored.LaunchAnimation==LaunchAnimation.CrumbTrail,"Boost/splash preferences did not persist");
        var plan=HomeLayoutPlan.Build(new AppearancePreferences().Home,1450,860);
        Require(plan.Cards[HomeWidget.Audio].Top==plan.Cards[HomeWidget.System].Bottom+8
            &&plan.Cards[HomeWidget.Specs].Top==plan.Cards[HomeWidget.Audio].Bottom+8
            &&plan.Cards[HomeWidget.Specs].Top==860-HomeLayoutPlan.SpecsPreviewHeight && plan.Cards[HomeWidget.Specs].Bottom<=plan.Height
            &&plan.Cards[HomeWidget.System].Height==(int)Math.Ceiling(DashboardTile.SummaryHeight*HomeLayoutPlan.DensityForWidth(1450))
            &&plan.Cards[HomeWidget.Specs].Height==(int)Math.Ceiling(SystemSpecsCard.CardHeight*HomeLayoutPlan.DensityForWidth(1450)),
            "Separate System, Specs and Audio cards no longer fit the Home widget column");
        var tall=HomeLayoutPlan.Build(new AppearancePreferences().Home,1000,1500);
        Require(tall.Cards[HomeWidget.Audio].Height==(int)Math.Ceiling(AudioDevicesCard.InlineHeight*HomeLayoutPlan.DensityForWidth(1000))&&tall.Height==1500&&tall.Cards[HomeWidget.Specs].Bottom<=1500,
            "A tall window stretches Audio instead of showing Specs in full");
    }
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var context=(TrayApplicationContext)typeof(RecorderWindow).GetField("_context",Flags)!.GetValue(window)!;
        var original=context.Appearance;
        var sidebar=(NavigationSidebar)window.Controls.Find("Sidebar",true).Single();var route=window.Controls.OfType<UiTransition>().Single();
        async Task Page(string title){sidebar.Controls.OfType<Button>().Single(b=>b.Text==title).PerformClick();await route.Completion;}
        await Page("Customisation");var custom=(CustomisationPage)window.Controls.Find("CustomisationPage",true).Single();
        foreach(var theme in new[]{AppTheme.Dark,AppTheme.Light})
        {
            context.SetAppearance(original with{Theme=theme});window.Size=new(1060,900);
            foreach(var section in new[]{1,4,0})
            {
                var change=custom.ShowSectionAsync(section);await Task.Delay(60);
                var viewport=(SmoothPanel)custom.Controls.Find("CustomisationPage"+section,true).Single();
                viewport.ScrollWheel(-120);await change;
                Require(!custom.SectionTransition.IsCompleted||custom.SelectedSection==section,"Scroll canceled the selected category");
                var widths=new HashSet<int>();var stack=viewport.Controls.OfType<SectionStack>().Single();
                for(var cycle=0;cycle<6;cycle++)
                {
                    var down=cycle<3;viewport.ScrollWheel(down?-360:360);var previous=-viewport.AutoScrollPosition.Y;
                    for(var frame=0;frame<24;frame++)
                    {
                        await Task.Delay(15);var offset=-viewport.AutoScrollPosition.Y; widths.Add(stack.Width);
                        Require(down?offset>=previous:offset<=previous,"Preference scroll reversed direction");
                        Require(Math.Abs(stack.Top-(viewport.AutoScrollPosition.Y+viewport.Padding.Top))<=1,"Preference surface jumped during scroll");previous=offset;
                    }
                }
                Require(widths.Count==1,"Scrollbar repeatedly changed preset width/wrapping");
                foreach(var sectionCard in stack.Controls.OfType<FormSection>())
                {
                    var bottom=sectionCard.Rows.Controls.Cast<Control>().Where(c=>c.Visible).Select(c=>c.Bottom+c.Margin.Bottom).DefaultIfEmpty(0).Max();
                    Require(sectionCard.Height-sectionCard.Rows.Top-bottom<60,"Preference card reserved empty row space");
                }viewport.ScrollTo(0);await Save($"custom-{theme}-{section}.png");
            }
        }
        await custom.ShowSectionAsync(1);var styles=custom.Controls.OfType<Control>().SelectMany(All).OfType<IndicatorPresetButton>().ToArray();
        Require(styles.Length>=17,"Style/colour preview cards missing");
        foreach(var i in new[]{2,3,4,1})
        {custom.Controls.Find("IndicatorStyle"+i,true).OfType<Button>().Single().PerformClick();Require(IndicatorStylePreset.All[i].Matches(context.Appearance),"Style selection did not reach live preferences");}
        await Save("indicator-presets.png");
        await custom.ShowSectionAsync(4);context.SetAppearance(context.Appearance with{SaveSoundVolume=0});
        foreach(var cue in new[]{SaveCue.Coin,SaveCue.LevelUp,SaveCue.Achievement,SaveCue.Digital,SaveCue.Click,SaveCue.Victory})
        {custom.Controls.Find("PreviewCue"+cue,true).OfType<Button>().Single().PerformClick();Require(context.Appearance.SaveSoundCue==cue,"Sound tile did not select its preview");}
        context.StopConfirmationSound();context.SetAppearance(context.Appearance with{SaveSoundVolume=400});await Save("sound-presets.png");
        await custom.ShowSectionAsync(0);
        {using var splash=new LaunchSplash();splash.Show(window);await Task.Delay(350);Require(splash.Visible,"Launch preview disappeared early");splash.Close();}
        var ready=0;using(var welcome=new LaunchSplash(()=>ready++))
        {var clock=System.Diagnostics.Stopwatch.StartNew();welcome.Show(window);while(welcome.Visible&&clock.ElapsedMilliseconds<4000)await Task.Delay(20);Require(!welcome.Visible&&ready==1&&clock.ElapsedMilliseconds>=SplashTimeline.RevealTime*1000-20,"Welcome splash did not hand off once and close");}
        context.SetAppearance(context.Appearance with{Theme=original.Theme});ExportExamples(evidence);
        await NativeIndicators(context,evidence);
        await Page("Clips");
        var all=(IReadOnlyList<SavedClip>)typeof(RecorderWindow).GetField("_allClips",Flags)!.GetValue(window)!;
        var modified=all.Select((c,i)=>c with{Bytes=1000+i*1000,SavedAt=DateTime.Today.AddDays(-i%3)}).ToArray();
        typeof(RecorderWindow).GetField("_allClips",Flags)!.SetValue(window,modified);
        var sort=(ComboBox)window.Controls.Find("ClipSort",true).Single();
        window.Controls.Find("ClipsGridView",true).OfType<Button>().Single().PerformClick();
        sort.SelectedIndex=3;Require(window.Gallery.Clips.Select(c=>c.Bytes).SequenceEqual(modified.OrderByDescending(c=>c.Bytes).Select(c=>c.Bytes)),"Largest-first order is wrong");
        sort.SelectedIndex=4;Require(window.Gallery.Clips.Select(c=>c.Bytes).SequenceEqual(modified.OrderBy(c=>c.Bytes).Select(c=>c.Bytes)),"Smallest-first order is wrong");
        window.Controls.Find("ClipsDateView",true).OfType<Button>().Single().PerformClick();await Task.Delay(450);
        foreach(var day in window.Gallery.Clips.GroupBy(c=>c.SavedAt.Date))Require(day.Select(c=>c.Bytes).SequenceEqual(day.OrderBy(c=>c.Bytes).Select(c=>c.Bytes)),"Date groups did not use size order");
        typeof(RecorderWindow).GetField("_allClips",Flags)!.SetValue(window,all);sort.SelectedIndex=0;await window.Gallery.PrepareVisibleThumbnailsAsync();
        typeof(ClipGallery).GetMethod("HoverCard",Flags)!.Invoke(window.Gallery,[0]);await Task.Delay(260);
        Require((float)typeof(ClipGallery).GetMethod("HoverScale",Flags)!.Invoke(window.Gallery,[0])!>1.01f&&(float)typeof(ClipGallery).GetMethod("HoverLift",Flags)!.Invoke(window.Gallery,[0])!>2,"Clip did not lift/enlarge on hover");await Save("clip-hover.png");
        context.SetAppearance(original);await Page("Home");await Save("home-layout.png");
        Require(!context.IsRecording,"Customisation checks changed recording state");
        Console.WriteLine("PASS stable scrolling in Dark/Light across long preferences, style/sound preview selection, 400% gain, splash previews, real invert sampling, size orders and hover lift");
        IEnumerable<Control> All(Control parent){yield return parent;foreach(Control child in parent.Controls)foreach(var item in All(child))yield return item;}
        async Task Save(string name){await Task.Delay(100);using var b=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(window.Location,Point.Empty,b.Size);b.Save(Path.Combine(evidence,name));}
    }
    private static async Task NativeIndicators(TrayApplicationContext context,string evidence)
    {
        using var background=new Form{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,TopMost=true,StartPosition=FormStartPosition.Manual,Bounds=new(200,180,700,180),BackColor=Color.FromArgb(20,90,160)};
        background.Show();await Task.Delay(100);var display=context.SelectedDisplays.First();
        foreach(var preset in IndicatorStylePreset.All)
        {
            using var edge=new RecordingEdgeTab(()=>.4f);edge.Configure(preset.Apply(new()));Require(edge.Prepare(display),"Indicator could not exclude itself from capture");
            edge.Location=new(background.Left+30,background.Top+25);await Task.Delay(50);
            using var frame=edge.RenderFrame();frame.Save(Path.Combine(evidence,"native-"+preset.Name.Replace(' ','-')+".png"));
            if(preset.Visual==IndicatorVisual.Inverted)
            {
                var pixel=frame.GetPixel((int)(225*edge.DeviceDpi/96f),(int)(5*edge.DeviceDpi/96f));
                Require(Math.Abs(pixel.R-235)<4&&Math.Abs(pixel.G-165)<4&&Math.Abs(pixel.B-95)<4,$"Screen inversion did not sample the underlying surface: {pixel}");
            }
            edge.EndRecording();
        }
        background.Close();
    }
    private static void ExportExamples(string evidence)
    {
        var folder=Path.Combine(evidence,"launch-frames");Directory.CreateDirectory(folder);
        for(var frame=0;frame<72;frame++)
        {
            using var b=new Bitmap(LaunchArtwork.Size.Width,LaunchArtwork.Size.Height);using(var g=Graphics.FromImage(b))
            {g.Clear(WindowTheme.Background);LaunchArtwork.Draw(g,new(Point.Empty,b.Size),frame/30d);}
            b.Save(Path.Combine(folder,$"{frame:000}.png"));
        }
        foreach(var cue in new[]{SaveCue.Coin,SaveCue.LevelUp,SaveCue.Achievement,SaveCue.Digital,SaveCue.Click,SaveCue.Victory})File.WriteAllBytes(Path.Combine(evidence,cue+".wav"),ConfirmationSounds.BuiltIn(cue,1));
    }
}
