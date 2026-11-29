using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class SidebarIdentityChecks
{
    private const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window,uint message,nint wParam,nint lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    private static void Check(bool value,string message){if(!value)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var icon=(Icon)typeof(RecorderWindow).GetField("_brandIcon",Fields)!.GetValue(window)!;
        foreach(var size in new[]{0,1,2})
            Check(SendMessage(window.Handle,0x7F,size,144)==icon.Handle,"Taskbar icon query lost Bread Clip branding.");
        var old=window.ShowInTaskbar;
        try
        {
            window.ShowInTaskbar=false;window.ShowInTaskbar=true;
            Check(SendMessage(window.Handle,0x7F,1,0)==icon.Handle,"Recreated window lost taskbar branding.");
        }
        finally{window.ShowInTaskbar=old;}

        var type=typeof(UiTransition).GetNestedType("TransitionCover",BindingFlags.NonPublic)!;
        using var cover=(Form)Activator.CreateInstance(type,true)!;cover.Size=new(600,400);
        using var canvas=new Panel();using var sidebar=new NavigationSidebar();canvas.Controls.Add(sidebar);
        type.GetField("Canvas",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)!.SetValue(cover,canvas);
        var before=new TransitionSurface(600,400);var after=new TransitionSurface(600,400);
        using(var graphics=Graphics.FromImage(before.Image))graphics.Clear(Color.Magenta);
        using(var graphics=Graphics.FromImage(after.Image))graphics.Clear(Color.Green);
        type.GetField("_before",Fields)!.SetValue(cover,before);type.GetField("_after",Fields)!.SetValue(cover,after);
        type.GetField("_kind",Fields)!.SetValue(cover,NavigationMotion.OpenClip);
        type.GetField("_slide",Fields)!.SetValue(cover,new PanelSlide(188,68,400));
        type.GetField("_progress",Fields)!.SetValue(cover,.5);
        var bounds=new RectangleF(100,50,400,300);
        using(var image=new Bitmap(600,400))
        {
            using(var graphics=Graphics.FromImage(image))type.GetMethod("DrawClipExpansion",Fields)!.Invoke(cover,[graphics,bounds]);
            Check(image.GetPixel(150,10).ToArgb()!=Color.Magenta.ToArgb(),"Fallback exposed the previous navigation frame.");
            image.Save(Path.Combine(evidence,"sidebar-underlay-fallback.png"));
        }
        using var output=new Form{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,TopMost=true,ClientSize=new(600,400),Location=new(window.Left+20,window.Top+20),StartPosition=FormStartPosition.Manual};
        output.Show(window);await Task.Delay(100);output.Update();
        using var renderer=new ClipExpansionRenderer(output.Handle);
        using var clean=new TransitionSurface(188,400);
        using(var graphics=Graphics.FromImage(clean.Image))graphics.Clear(Color.Navy);
        renderer.SetFrames(before,after);
        Check(renderer.Draw(bounds,.5f,12,new Rectangle(68,0,532,400),sidebar:clean,sidebarWidth:100,sidebarHeight:400),"GPU navigation underlay render failed.");
        DwmFlush();
        using(var image=new Bitmap(600,400))
        {
            using(var graphics=Graphics.FromImage(image))graphics.CopyFromScreen(output.Location,Point.Empty,image.Size);
            var sample=image.GetPixel(150,10);
            image.Save(Path.Combine(evidence,"sidebar-underlay-gpu.png"));
            Check(sample.B>100&&sample.R<10,$"GPU exposed the previous navigation frame ({sample}).");
        }
        output.Close();
        File.WriteAllText(Path.Combine(evidence,"sidebar-identity.txt"),"PASS small/large/DPI taskbar icon queries, handle recreation, GPU and fallback stale-navigation underlay checks.");
    }
}
