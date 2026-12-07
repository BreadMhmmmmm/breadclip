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
        LaunchArtwork.Preload();
        var wordBounds = SignatureLogoVector.WordmarkPath.GetBounds();
        var clipBounds = SignatureLogoVector.ClipPath.GetBounds();
        Require(SignatureLogoVector.WordmarkPath.PointCount > 200 && wordBounds.Width > 400f && wordBounds.Height > 110f,
            "Signature wordmark vector path is invalid or missing contours.");
        Require(SignatureLogoVector.ClipPath.PointCount > 50 && clipBounds.Width > 120f && clipBounds.Height > 100f,
            "Signature bread clip vector path is invalid or missing.");
        // Verify independent non-overlapping placement between wordmark ("bread") and clip symbol.
        Require(SignatureLogoVector.WordmarkRight < SignatureLogoVector.ClipEndX,
            "Wordmark and clip resting coordinates overlap.");
    }
    internal static void Timing()
    {
        Require(LaunchSplash.IntroMilliseconds == 1340 && LaunchSplash.GrowthMilliseconds == 600,
            "Signature reveal duration drifted from 1340 ms + 600 ms Clip-Led Stagger.");
        Require(SplashTimeline.ClipOpacity(0) == 0f && SplashTimeline.ClipOpacity(0.15) > 0.5f && SplashTimeline.ClipOpacity(0.30) == 1f,
            "Phase 1 symbol opacity introduction is incorrect.");
        Require(SplashTimeline.ClipScale(0) < 1f && SplashTimeline.ClipScale(0.30) == 1f,
            "Phase 1 symbol scale introduction is incorrect.");
        Require(SplashTimeline.RevealMaskRight(0.20) == 0f,
            "Wordmark appeared before Phase 2 horizontal reveal.");
        // Phase 2 horizontal motion must advance monotonically across 300-1100 ms with synchronized reveal boundary.
        var prevX = SplashTimeline.ClipX(0.30);
        Require(Math.Abs(prevX - SignatureLogoVector.ClipStartX) < 0.01f, "Phase 2 did not start at ClipStartX.");
        for (var ms = 320; ms <= 1100; ms += 20)
        {
            var x = SplashTimeline.ClipX(ms / 1000.0);
            Require(x >= prevX, $"Phase 2 clip moved backwards at {ms} ms.");
            prevX = x;
        }
        Require(Math.Abs(prevX - SignatureLogoVector.ClipEndX) < 0.5f, "Phase 2 did not reach ClipEndX at 1100 ms.");
        // Phase 3 controlled mechanical settle (<= 2 logical px overshoot) locking precisely to ClipEndX by 1320 ms.
        var maxOvershoot = Enumerable.Range(1100, 220)
            .Select(ms => SplashTimeline.ClipX(ms / 1000.0) - SignatureLogoVector.ClipEndX)
            .Max();
        Require(maxOvershoot is > 0.1f and <= 2.0f, $"Phase 3 overshoot out of bounds: {maxOvershoot:F2}");
        Require(SplashTimeline.ClipX(1.32) == SignatureLogoVector.ClipEndX && SplashTimeline.ClipX(2.15) == SignatureLogoVector.ClipEndX,
            "Clip did not lock to its exact resting logo position during hold.");
        Require(SplashTimeline.ClipAngle(0.15) > 10f && SplashTimeline.ClipAngle(0.70) > 10f &&
                SplashTimeline.ClipAngle(1.13) > 0f && SplashTimeline.ClipAngle(1.13) < 15f &&
                Math.Abs(SplashTimeline.ClipAngle(1.32)) < 0.01f && SplashTimeline.ClipAngle(1.80) == 0f,
            "Clip diagonal angle did not snap upright on the 1.10s ding.");
        Require(SplashTimeline.RevealMaskRight(1.10) is null && SplashTimeline.RevealMaskRight(1.80) is null,
            "Wordmark reveal mask stayed active after horizontal reveal completed.");
        Require(SplashTimeline.Cues.Length == 3 &&
                SplashTimeline.Cues.Single(c => c.Cue == SplashCue.Intro).File == "signature-intro" &&
                SplashTimeline.Cues.Single(c => c.Cue == SplashCue.Swoosh).File == "signature-swoosh" &&
                SplashTimeline.Cues.Single(c => c.Cue == SplashCue.Lock).File == "signature-lock",
            "Signature splash audio cue definitions are incomplete.");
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
                var opaquePixels=0;for(var y=0;y<frame.Height;y+=6)for(var x=0;x<frame.Width;x+=6){var pixel=frame.GetPixel(x,y);if(pixel.A>128)opaquePixels++;}
                Require(opaquePixels>100,"Splash handoff erased opaque splash surface");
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
