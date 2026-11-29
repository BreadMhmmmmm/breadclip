using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Tray;
internal static class ExitMotionChecks
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static T Field<T>(object o,string n)=>(T)o.GetType().GetField(n,F)!.GetValue(o)!;
    static void Check(bool b,string s){if(!b)throw new InvalidDataException(s);}
    internal static async Task RunAsync(RecorderWindow w,string evidence)
    {
        w.ClientSize=new(1500,1000);w.Location=new(30,30);w.Activate();await Task.Delay(150);
        var sidebar=w.Controls.Find("Sidebar",true).OfType<NavigationSidebar>().Single();var motion=Field<UiTransition>(w,"_transition");
        var dashboard=Field<DashboardView>(w,"_dashboard");var latest=Field<Control>(dashboard,"_devices");var system=Field<Control>(dashboard,"_cpu");
        var sizes=new List<string>();var latestHeight=latest.Height;var systemHeight=system.Height;
        for(var i=0;i<2;i++){w.Controls.Find("ToggleSidebar",true).OfType<Button>().Single().PerformClick();await motion.Completion;Check(latest.Height==latestHeight&&system.Height==systemHeight,"Home right-column widgets changed height with sidebar width.");sizes.Add($"latest={latest.Bounds}, system={system.Bounds}");}
        using(var homeFrame=UiTransition.Snapshot(dashboard))homeFrame?.Image.Save(Path.Combine(evidence,"home-layout.png"));
        var home=sidebar.Controls.OfType<RoundedButton>().Single(b=>b.Text=="Home");Check(sidebar.AnimatedItem==home,"Selected Home has no running icon animation.");
        var hashes=new HashSet<string>();for(var i=0;i<8;i++){await Task.Delay(180);using var icon=new Bitmap(36,30);using(var g=Graphics.FromImage(icon))g.CopyFromScreen(home.PointToScreen(new(6,5)),Point.Empty,icon.Size);using var bytes=new MemoryStream();icon.Save(bytes,System.Drawing.Imaging.ImageFormat.Png);hashes.Add(Convert.ToHexString(SHA256.HashData(bytes.ToArray())));if(i==3)icon.Save(Path.Combine(evidence,"live-home-smoke.png"));}
        Check(hashes.Count>=3,"Actual selected Home icon did not animate on screen.");
        sidebar.Controls.OfType<Button>().Single(b=>b.Text=="Clips").PerformClick();await motion.Completion;
        var select=w.Controls.Find("SelectClips",true).OfType<Button>().Single();select.PerformClick();await motion.Completion;
        var poster=(Rectangle)typeof(ClipGallery).GetMethod("PosterBounds",F)!.Invoke(w.Gallery,[(Rectangle)typeof(ClipGallery).GetMethod("CardBounds",F)!.Invoke(w.Gallery,[0])!])!;
        var reds=new List<int>();void Fade(object? o,EventArgs e){if(motion.Kind!=NavigationMotion.Inline||motion.ToolBounds?.GetValueOrDefault("Gallery") is not{} gallery)return;var frame=motion.CaptureFrame()!;var rgb=new byte[4];frame.CopyPixels(new System.Windows.Int32Rect(gallery.X+poster.X+23,gallery.Y+poster.Y+23,1,1),rgb,4,0);reds.Add(rgb[2]);}
        motion.FramePresented+=Fade;select.PerformClick();await motion.Completion;motion.FramePresented-=Fade;
        Check(reds.Distinct().Count()>5&&reds.Max()-reds.Min()>40,"Selection exit did not fade through intermediate colours.");File.WriteAllText(Path.Combine(evidence,"selection-exit.txt"),string.Join("\n",reds));
        w.OpenClip(w.Gallery.Clips.First());await w.PreviewLoad;w.Preview.Pause();
        var workspace=Field<TimelineWorkspace>(w,"_editorWorkspace");var track=Field<UiTransition>(workspace,"_trackTransition");
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks"})
        {
            var button=w.Controls.Find(name,true).OfType<Button>().Single();button.PerformClick();await track.Completion;
            var cursors=new List<CursorGeometry>();var frames=0;var folder=Path.Combine(evidence,name);Directory.CreateDirectory(folder);
            void Frame(object? o,EventArgs e){if(track.TimelineCursorBounds is{} cursor)cursors.Add(cursor);if(frames++%5!=0||track.CaptureFrame() is not{} image)return;var bytes=new byte[image.PixelWidth*image.PixelHeight*4];image.CopyPixels(bytes,image.PixelWidth*4,0);using var bitmap=new Bitmap(image.PixelWidth,image.PixelHeight,System.Drawing.Imaging.PixelFormat.Format32bppRgb);var bits=bitmap.LockBits(new(Point.Empty,bitmap.Size),System.Drawing.Imaging.ImageLockMode.WriteOnly,bitmap.PixelFormat);try{System.Runtime.InteropServices.Marshal.Copy(bytes,0,bits.Scan0,bytes.Length);}finally{bitmap.UnlockBits(bits);}bitmap.Save(Path.Combine(folder,$"exit-{frames:000}.png"));}
            track.FramePresented+=Frame;button.PerformClick();await track.Completion;track.FramePresented-=Frame;
            Check(cursors.Count>5&&cursors.Zip(cursors.Skip(1),(a,b)=>Math.Abs(b.Bottom-a.Bottom)).DefaultIfEmpty().Max()<25,"Cursor endpoint jumped during track exit.");
            Check(!w.Editor.Timeline.SuppressCursor,"Cursor remained hidden after snapshot.");
        }
        // Offscreen size interpolation must leave the live timeline untouched,
        // and translated text must remain visible (native GDI can lose its clip).
        var nativeBounds=w.Editor.Timeline.Bounds;var trackGains=w.Editor.Timeline.TrackGains.ToArray();
        using(var painted=new Bitmap(1200,500))
        {
            using(var graphics=Graphics.FromImage(painted)){graphics.Clear(Color.Magenta);graphics.TranslateTransform(20,30);w.Editor.Timeline.PaintAtSize(graphics,new Size(1150,450));}
            painted.Save(Path.Combine(evidence,"timeline-virtual-size.png"));
            var bright=0;for(var y=32;y<54;y++)for(var x=225;x<1180;x++){var colour=painted.GetPixel(x,y);if(colour.R>160&&colour.G>160&&colour.B>160)bright++;}
            Check(bright>50,"Translated timeline ruler text vanished during virtual-size painting.");
        }
        Check(w.Editor.Timeline.Bounds==nativeBounds&&w.Editor.Timeline.TrackGains.SequenceEqual(trackGains),"Transition painting changed live timeline layout or edits.");
        await Task.Delay(400);
        for(var i=0;i<4;i++){if(i==2){w.Controls.Find("MoveEditorTools",true).OfType<Button>().Single().PerformClick();await motion.Completion;}var originalWidth=Field<Control>(w,"_previewHost").Width;var samples=0;System.Windows.Media.Imaging.BitmapSource? savedFrame=null;var closingFrames=new Dictionary<int,System.Windows.Media.Imaging.BitmapSource>();var shares=new List<Rectangle>();var timelineBounds=new List<Rectangle>();var rails=new List<int>();var opacities=new List<double>();var widths=new List<int>();var icons=new List<Rectangle>();var angles=new List<double>();var visiblePreviewFrames=0;void Frame(object? o,EventArgs e){if(motion.ToggleAngle is{} angle){angles.Add(angle);if(i%2==0)foreach(var threshold in new[]{30,90,150,180})if(angle>=threshold-0.1&&!closingFrames.ContainsKey(threshold)&&motion.CaptureFrame() is{} sample)closingFrames[threshold]=sample;}
            if(motion.InspectorShareBounds is{} share)shares.Add(share);if(motion.InspectorTimelineBounds is{} timeline)timelineBounds.Add(timeline);if(motion.InspectorRailWidth is{} rail)rails.Add(rail);if(motion.InspectorContentOpacity is{} opacity)opacities.Add(opacity);if(motion.InspectorFrameBounds is{} frame)widths.Add(frame.Width);if(motion.InspectorIconBounds is{} tabs)icons.Add(tabs[1]);
            if(motion.Kind==NavigationMotion.Inspector&&samples++%5==0&&motion.CaptureFrame() is{} image){var pixel=new byte[4];image.CopyPixels(new System.Windows.Int32Rect(image.PixelWidth/2,160,1,1),pixel,4,0);if(!(pixel[2]>65&&pixel[2]>pixel[0]*1.2)){var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));using var stream=File.Create(Path.Combine(evidence,"missing-preview.png"));encoder.Save(stream);throw new InvalidDataException($"Video vanished during inspector collapse/expand: {string.Join(',',pixel)}.");}visiblePreviewFrames++;savedFrame=image;}
        }motion.FramePresented+=Frame;w.ToggleInspector();await motion.Completion;motion.FramePresented-=Frame;Check(angles.Distinct().Count()>5&&Math.Abs(angles.First())<1&&Math.Abs(angles.Last()-180)<1,"Collapse arrow did not rotate smoothly from its actual glyph.");Check(rails.Distinct().Count()==1,"Timeline labels changed width during inspector motion.");
            Check(shares.Distinct().Count()>8&&shares.Zip(angles,(share,angle)=>Math.Abs(share.Width-(shares.First().Width+(shares.Last().Width-shares.First().Width)*angle/180))).Max()<=1,"Share button did not morph with pane geometry.");
            Check(timelineBounds.Distinct().Count()>8&&timelineBounds.Zip(angles,(rect,angle)=>Math.Abs(rect.Width-(timelineBounds.First().Width+(timelineBounds.Last().Width-timelineBounds.First().Width)*angle/180))).Max()<=1,"Timeline did not resize with the pane.");
            if(i%2==0){Check(opacities.First()==1&&opacities.Last()==0&&opacities.Zip(angles,(opacity,angle)=>angle<90||opacity==0).All(ok=>ok),"Expanded content remained visible while icons reached the rail.");foreach(var pair in closingFrames){var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(pair.Value));using var file=File.Create(Path.Combine(evidence,$"closing-{i}-{pair.Key}.png"));png.Save(file);}}
            Check(visiblePreviewFrames>2,"Preview continuity was not sampled during inspector motion.");File.WriteAllText(Path.Combine(evidence,$"inspector-geometry-{i}.txt"),string.Join("\n",widths));Check(widths.Distinct().Count()>8&&widths.First()==originalWidth&&widths.Last()==Field<Control>(w,"_previewHost").Width&&widths.Zip(angles,(width,angle)=>Math.Abs(width-(originalWidth+(widths.Last()-originalWidth)*angle/180))).Max()<=1,"Preview frame snapped during collapse/expand.");Check(icons.Distinct().Count()>8&&icons.Zip(angles,(icon,angle)=>Math.Abs(icon.X-(icons.First().X+(icons.Last().X-icons.First().X)*angle/180))+Math.Abs(icon.Y-(icons.First().Y+(icons.Last().Y-icons.First().Y)*angle/180))).Max()<=2,"Tool icons snapped into their rail positions.");File.WriteAllText(Path.Combine(evidence,$"inspector-geometry-{i}.txt"),string.Join("\n",widths)+$"\nMax native compositor paint: {motion.MaximumPaintMilliseconds:F2} ms");if(savedFrame is not null){var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(savedFrame));using var stream=File.Create(Path.Combine(evidence,$"inspector-{i}.png"));encoder.Save(stream);}}
        sidebar.Controls.OfType<Button>().Single(b=>b.Text=="Settings").PerformClick();await motion.Completion;
        var preferences=w.Controls.Find("Settings",true).OfType<PreferencePages>().Single();await preferences.ShowAsync(3);
        Check(w.Controls.Find("CheckForUpdates",true).Length==1,"Update controls missing from Settings.");
        var updateButton=w.Controls.Find("CheckForUpdates",true).Single();for(var parent=updateButton.Parent;parent is not null;parent=parent.Parent)if(parent is ScrollableControl scroll&&scroll.AutoScroll)scroll.ScrollControlIntoView(updateButton);
        using(var settings=UiTransition.Snapshot(w))settings?.Image.Save(Path.Combine(evidence,"update-settings.png"));
        using(var dialog=new UpdateRestartDialog()){dialog.TopMost=true;dialog.Show(w);dialog.Refresh();await Task.Delay(250);using(var frame=TransitionSurface.CaptureVisible(dialog)??UiTransition.Snapshot(dialog))frame?.Image.Save(Path.Combine(evidence,"update-confirmation.png"));dialog.Close();}
        File.WriteAllLines(Path.Combine(evidence,"home-widgets.txt"),sizes);Console.WriteLine($"PASS selection exit fade, {hashes.Count} live Home smoke frames, stable Home widget heights, three shrinking track exits/cursor endpoints matching collapse-arrow rotation and continuous video in every sampled collapse/expand frame.");
    }
}
