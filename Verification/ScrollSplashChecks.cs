using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class ScrollSplashChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    [DllImport("user32.dll")] private static extern bool RedrawWindow(nint window,nint update,nint region,uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    private static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var context=(TrayApplicationContext)typeof(RecorderWindow).GetField("_context",Flags)!.GetValue(window)!;
        var original=context.Appearance;var sidebar=(NavigationSidebar)window.Controls.Find("Sidebar",true).Single();
        async Task Page(string name){sidebar.Controls.OfType<Button>().Single(b=>b.Text==name).PerformClick();await window.Controls.OfType<UiTransition>().Single().Completion;}
        foreach(var size in new[]{new Size(1060,760),new Size(1060,900),new Size(1651,953)})
        {
            window.WindowState=FormWindowState.Normal;window.Size=size;window.Show();window.Activate();await Page("Home");await Task.Delay(100);
            var dashboard=(DashboardView)window.Controls.Find("Dashboard",true).Single();
            var grid=dashboard.Controls.Find("DashboardGrid",true).SingleOrDefault()??(Control)typeof(DashboardView).GetField("_grid",Flags)!.GetValue(dashboard)!;
            await Exercise(dashboard,grid,$"home-{size.Width}-{size.Height}");
            await Page("Customisation");var custom=(CustomisationPage)window.Controls.Find("CustomisationPage",true).Single();await custom.ShowSectionAsync(1);
            var viewport=(SmoothPanel)custom.Controls.Find("CustomisationPage1",true).Single();var stack=viewport.Controls.OfType<SectionStack>().Single();
            await Exercise(viewport,stack,$"indicator-{size.Width}-{size.Height}");
        }
        context.SetAppearance(original with{Theme=AppTheme.Light});window.Size=new(1060,760);await Page("Home");
        var lightHome=(DashboardView)window.Controls.Find("Dashboard",true).Single();
        await Exercise(lightHome,(Control)typeof(DashboardView).GetField("_grid",Flags)!.GetValue(lightHome)!,"home-light");
        await Page("Customisation");var lightCustom=(CustomisationPage)window.Controls.Find("CustomisationPage",true).Single();await lightCustom.ShowSectionAsync(1);
        var lightPage=(SmoothPanel)lightCustom.Controls.Find("CustomisationPage1",true).Single();await Exercise(lightPage,lightPage.Controls.OfType<SectionStack>().Single(),"indicator-light");
        context.SetAppearance(original);
        Console.WriteLine("PASS compact/wide Home and Indicator full-range scroll, stable width/position, no horizontal overflow, and displayed versus clean repaint");
        async Task Exercise(SmoothPanel viewport,Control content,string tag)
        {
            viewport.ScrollTo(0);await Task.Delay(60);var widths=new HashSet<int>();var max=0;var worst=0d;
            for(var step=0;step<15;step++)
            {
                viewport.ScrollWheel(step<8?-240:360);
                for(var frame=0;frame<15;frame++)
                {
                    await Task.Delay(12);widths.Add(content.Width);max=Math.Max(max,-viewport.AutoScrollPosition.Y);
                    Require(window.Visible&&window.WindowState!=FormWindowState.Minimized,$"Test window hidden/minimized during {tag}");
                    if(viewport.HorizontalScroll.Visible){using var failed=Capture(viewport);failed.Save(Path.Combine(evidence,tag+"-overflow.png"));}
                    Require(!viewport.HorizontalScroll.Visible,$"Horizontal overflow while scrolling {tag}: client={viewport.ClientRectangle}, child={content.Bounds}, display={viewport.DisplayRectangle}, minimum={viewport.AutoScrollMinSize}, offset={viewport.AutoScrollPosition}, H={viewport.HorizontalScroll.Value}/{viewport.HorizontalScroll.Maximum}, V={viewport.VerticalScroll.Visible}, padding={viewport.Padding}");
                    Require(content.Width<=viewport.ClientSize.Width,$"Content wider than viewport {tag}: {content.Width}>{viewport.ClientSize.Width}");
                    Require(Math.Abs(content.Top-(viewport.AutoScrollPosition.Y+(viewport is PreferenceViewport?viewport.Padding.Top:0)))<=1,$"Scroll surface position drift {tag}");
                    if(frame is 4 or 10)
                    {
                        using var image=Capture(viewport);image.Save(Path.Combine(evidence,$"{tag}-{step:00}-{frame:00}.png"));
                        {
                            var blank=0;var samples=0;
                            for(var y=0;y<image.Height;y+=5)for(var x=0;x<image.Width;x+=5){var c=image.GetPixel(x,y);if(WindowTheme.Light?c.R<5&&c.G<5&&c.B<5:c.R>245&&c.G>245&&c.B>245)blank++;samples++;}
                            Require(blank/(double)samples<.15,$"Blank child windows exposed mid-scroll {tag}: {blank/(double)samples:P1}");
                        }
                    }
                }
            }
            viewport.ScrollTo(Math.Max(0,viewport.DisplayRectangle.Height-viewport.ClientSize.Height));await Task.Delay(80);
            Require(-viewport.AutoScrollPosition.Y>0,$"Scroll never moved {tag}");
            // Compare a settled displayed frame with an explicit full descendant repaint.
            DwmFlush();using var before=Capture(viewport);RedrawWindow(viewport.Handle,0,0,0x185);await Task.Delay(40);DwmFlush();using var after=Capture(viewport);
            var bad=0;var total=0;
            for(var y=0;y<before.Height;y+=3)for(var x=0;x<before.Width;x+=3)
            {var a=before.GetPixel(x,y);var b=after.GetPixel(x,y);if(Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)>45)bad++;total++;}
            worst=bad/(double)total;before.Save(Path.Combine(evidence,tag+"-displayed.png"));after.Save(Path.Combine(evidence,tag+"-clean.png"));
            Console.WriteLine($"{tag}: max scroll {max}, widths [{string.Join(',',widths)}], stale pixel fraction {worst:P2}");
            Require(widths.Count==1,$"Scroll repeatedly rewrapped content {tag}");
            Require(worst<.025,$"Visible stale pixels after scrolling {tag}: {worst:P2}");
            viewport.ScrollTo(0);await Task.Delay(100);Require(viewport.AutoScrollPosition.Y==0,$"Scroll could not return to top {tag}");
        }
        static Bitmap Capture(Control control)
        {var image=new Bitmap(control.ClientSize.Width,control.ClientSize.Height);using var g=Graphics.FromImage(image);g.CopyFromScreen(control.PointToScreen(Point.Empty),Point.Empty,image.Size);return image;}
    }
}
