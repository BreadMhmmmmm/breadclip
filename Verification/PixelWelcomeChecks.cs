using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Tray;

internal static class PixelWelcomeChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    internal static void PetArtwork()
    {
        using var source=typeof(LaunchArtwork).Assembly.GetManifestResourceStream("InstantReplay.Tray.Assets.codex-pet-spritesheet-source.png");
        Require(source is not null&&Convert.ToHexString(SHA256.HashData(source))=="F97CB44B805786583EF6E4D4788C3BA2EB7108242F768B61B84026F103A8C169","Splash pet source differs from the authenticated current Codex pet download");
        using var atlasStream=typeof(LaunchArtwork).Assembly.GetManifestResourceStream("InstantReplay.Tray.Assets.Splash.bread-intro.png");
        Require(atlasStream is not null,"Authored Pixelbolt atlas is missing");
        using var atlas=new Bitmap(atlasStream!);
        Require(atlas.Size==new Size(512,216),"Authored pose/FX atlas dimensions changed");
        Require(LaunchArtwork.MascotFrame(1.6)!=LaunchArtwork.MascotFrame(1.8),"First brushing contact has no authored pose");
        Require(LaunchArtwork.MascotFrame(2.03)!=LaunchArtwork.MascotFrame(2.15),"Second brushing contact has no authored pose");
    }
    internal static void Timing()
    {
        Require(LaunchSplash.IntroMilliseconds+LaunchSplash.GrowthMilliseconds==3500,"Intro exceeds its intended duration");
        Require(LaunchArtwork.BreadTop(.69)>LaunchArtwork.BreadTop(.88),"Bread did not spring out");
        Require(LaunchArtwork.BreadTop(.88)<LaunchArtwork.BreadTop(1.1),"Pop lost its controlled overshoot");
        Require(LaunchArtwork.BreadTop(1.1)==LaunchArtwork.FrontLip-108,"Bread does not settle into its slot");
        Require(LaunchArtwork.SootAmount(1.71)==1&&LaunchArtwork.SootAmount(1.72)==.5&&LaunchArtwork.SootAmount(2.12)==0,
            "Soot is not removed at the two authored brush contacts");
        Require(SplashTimeline.Cues.Single(c=>c.Cue==SplashCue.BrushLeft).Seconds==SplashTimeline.LeftContact&&
            SplashTimeline.Cues.Single(c=>c.Cue==SplashCue.BrushRight).Seconds==SplashTimeline.RightContact,"Audio and brush contact diverged");
        Require(LaunchArtwork.TypedTitle(1.1)==""&&LaunchArtwork.TypedTitle(1.5).Length>0&&LaunchArtwork.TypedTitle(2)=="A Bread Project",
            "Pixel title did not type once and hold");
        var previous=0d;
        for(var frame=0;frame<=100;frame++)
        {
            var value=LaunchSplash.ExpansionProgress(frame/100d);
            Require(value>=previous&&value<=1,"Reveal rebounds or exceeds the saved window bounds");previous=value;
        }
        Require(previous==1,"Reveal never reaches the real application frame");
    }
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        PetArtwork();Timing();var context=(TrayApplicationContext)typeof(RecorderWindow).GetField("_context",Flags)!.GetValue(window)!;
        var navigation=(NavigationSidebar)window.Controls.Find("Sidebar",true).Single();
        async Task Page(string title){navigation.Controls.OfType<Button>().Single(b=>b.Text==title).PerformClick();await window.Controls.OfType<UiTransition>().Single().Completion;}
        foreach(var size in new[]{new Size(1060,900),new Size(1651,953)})
        {
            window.Size=size;
            foreach(var home in new[]{true,false})
            {
                await Page(home?"Home":"Clips");
                var gallery=home?(ClipGallery)window.Controls.Find("DashboardSavedClips",true).Single():window.Gallery;
                await gallery.PrepareVisibleThumbnailsAsync();
                foreach(var grouped in new[]{false,true})
                {
                    gallery.SetDateGrouping(grouped);await Task.Delay(420);gallery.ScrollTo(0);
                    var layout=(Rectangle[])typeof(ClipGallery).GetField("_cardLayout",Flags)!.GetValue(gallery)!;
                    var columns=layout.Count(r=>r.Top==layout[0].Top);
                    foreach(var i in new[]{0,columns-1,layout.Length-1}.Distinct())
                    {
                        gallery.ScrollTo(Math.Max(0,layout[i].Bottom-gallery.ClientSize.Height+12));
                        typeof(ClipGallery).GetMethod("HoverCard",Flags)!.Invoke(gallery,[i]);await Task.Delay(250);
                        var presented=(Rectangle)typeof(ClipGallery).GetMethod("PresentedCardBounds",Flags)!.Invoke(gallery,[i])!;
                        presented.Offset(0,gallery.AutoScrollPosition.Y);
                        Require(gallery.ClientRectangle.Contains(Rectangle.Inflate(presented,3,3)),$"Hover rim clipped: Home={home}, grouped={grouped}, size={size}, card={i}, bounds={presented}, viewport={gallery.ClientRectangle}");
                        using var image=new Bitmap(gallery.Width,gallery.Height);gallery.DrawToBitmap(image,new(Point.Empty,image.Size));
                        image.Save(Path.Combine(evidence,$"hover-{size.Width}-{home}-{grouped}-{i}.png"));
                    }
                    typeof(ClipGallery).GetMethod("HoverCard",Flags)!.Invoke(gallery,[-1]);gallery.ScrollTo(0);
                }
            }
            await Page("Home");
            var latest=(DashboardTile)window.Controls.Find("DashboardRecent",true).Single();
            var box=latest.PreviewBounds;
            var raised=new RectangleF(box.X-box.Width*.006f,box.Y-box.Height*.006f-3,box.Width*1.012f,box.Height*1.012f);
            raised.Inflate(3,3);Require(latest.ClientRectangle.Contains(Rectangle.Ceiling(raised)),"Latest clip hover rim escaped its tile");
        }
        window.Size=new(1360,940);await Page("Home");
        var launchFrames=Path.Combine(evidence,"intro-frames");Directory.CreateDirectory(launchFrames);
        for(var frame=0;frame<94;frame++)
        {using var image=new Bitmap(LaunchArtwork.Size.Width,LaunchArtwork.Size.Height);using(var g=Graphics.FromImage(image))LaunchArtwork.Draw(g,new(Point.Empty,image.Size),frame/30d);image.Save(Path.Combine(launchFrames,$"{frame:000}.png"));}
        using(var snapshot=UiTransition.Snapshot(window,includeWindowFrame:true)){Require(snapshot is not null,"App snapshot unavailable");snapshot!.Image.Save(Path.Combine(evidence,"app-snapshot.png"));}
        var original=context.Appearance;context.SetAppearance(original with{LaunchAnimation=LaunchAnimation.ToastRise});
        context.ShowLaunchWindow();
        var splash=(LaunchSplash?)typeof(TrayApplicationContext).GetField("_launchSplash",Flags)!.GetValue(context);
        Require(splash is{Visible:true},"Native welcome failed before animation");
        var canvas=splash!.Bounds;var boxes=new List<RectangleF>();var pages=new List<RectangleF>();var intervals=new List<double>();var clock=Stopwatch.StartNew();var last=clock.Elapsed.TotalMilliseconds;
        splash.FramePresented+=()=>{var now=clock.Elapsed.TotalMilliseconds;intervals.Add(now-last);last=now;boxes.Add(splash.VisibleBox);pages.Add(splash.AppBox);Require(splash.Bounds==canvas,"Splash resized its HWND during the morph");};
        while(!splash.IsDisposed&&splash.Visible&&clock.ElapsedMilliseconds<6500)await Task.Delay(8);
        Require(splash.IsDisposed||!splash.Visible,"Welcome never completed");
        Require(window.Opacity==1&&window.Visible,"Welcome left the app invisible");
        Require(boxes.Count>50&&boxes.Zip(boxes.Skip(1)).All(p=>p.Second.Width>=p.First.Width&&p.Second.Height>=p.First.Height),"Window growth skipped frames or reversed");
        Require(canvas==TransitionSurface.VisibleWindowBounds(window),"Welcome used invisible Windows resize borders as its destination");
        Require(boxes[^1].Width>=canvas.Width*.995&&boxes[^1].Height>=canvas.Height*.995,"Welcome did not grow to the actual app bounds");
        Require(pages[0].Width<boxes[0].Width,"App reveal must grow spatially from the mascot card");
        Require(pages.Zip(pages.Skip(1)).All(p=>p.Second.Width>=p.First.Width&&p.Second.Height>=p.First.Height)&&pages[^1].Width>=canvas.Width*.995&&pages[^1].Height>=canvas.Height*.995,"App portal did not expand smoothly to the live window");
        Require(boxes.Zip(pages).All(p=>p.Second.Left>=p.First.Left-.01&&p.Second.Top>=p.First.Top-.01&&p.Second.Right<=p.First.Right+.01&&p.Second.Bottom<=p.First.Bottom+.01),"Incoming app viewport overtook the original splash rim");
        var sorted=intervals.Order().ToArray();Console.WriteLine($"Native splash: {boxes.Count} frames, p95 {sorted[(int)(sorted.Length*.95)]:F1}ms, max {sorted[^1]:F1}ms, fixed canvas {canvas.Size}");
        // Separate capture from timing; image encoding must not distort the animation measurement.
        var frames=Path.Combine(evidence,"handoff-frames");Directory.CreateDirectory(frames);
        using(var preview=new LaunchSplash(target:window))
        {
            preview.Show(window);var capture=Stopwatch.StartNew();var n=0;var times=new List<long>();
            while(!preview.IsDisposed&&preview.Visible&&capture.ElapsedMilliseconds<6500)
            {
                times.Add(capture.ElapsedMilliseconds);
                using var frame=preview.RenderFrame();
                var visiblePixels=0;for(var y=0;y<frame.Height;y+=6)for(var x=0;x<frame.Width;x+=6){var pixel=frame.GetPixel(x,y);if(pixel.A>128&&Math.Max(pixel.R,Math.Max(pixel.G,pixel.B))>100)visiblePixels++;}
                Require(visiblePixels>100,"Splash handoff erased both mascot and app content");
                var height=(int)Math.Round(816d*frame.Height/frame.Width);using var small=new Bitmap(816,height);using(var g=Graphics.FromImage(small)){g.Clear(WindowTheme.Background);g.DrawImage(frame,new Rectangle(0,0,small.Width,small.Height));}
                small.Save(Path.Combine(frames,$"{n++:000}.png"));await Task.Delay(38);
            }
            File.WriteAllText(Path.Combine(evidence,"handoff-times.json"),System.Text.Json.JsonSerializer.Serialize(times));
        }
        context.SetAppearance(original);
        Require(!context.IsRecording,"Welcome/hover checks changed recording state");
        Console.WriteLine("PASS central-slot/front-lip occlusion, linked lever, 1.4-second welcome reading hold, opaque content reveal and fixed-canvas handoff; Home/Clips hover borders in date/grid views at compact/wide sizes");
    }
}
