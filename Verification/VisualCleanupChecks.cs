using System.Reflection;
using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class VisualCleanupChecks
{
    [DllImport("user32.dll")]private static extern nint SendMessage(nint window,uint message,nint value,nint data);
    private static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        window.ClientSize=new(1060,760);await Task.Delay(300);
        var toggle=window.Controls.Find("RecordingSwitch",true).OfType<RecordingSwitch>().Single();
        foreach(var on in new[]{false,true})
        {
            toggle.Checked=on;await Task.Delay(200);
            using var image=new Bitmap(toggle.Width,toggle.Height);toggle.DrawToBitmap(image,toggle.ClientRectangle);
            var top=image.GetPixel(Math.Min(50,image.Width/2),1);var bottom=image.GetPixel(Math.Min(50,image.Width/2),image.Height-1);
            Require(Math.Abs(top.R-bottom.R)+Math.Abs(top.G-bottom.G)+Math.Abs(top.B-bottom.B)<15,$"Recording switch bottom edge clipped: {top}/{bottom}");
            image.Save(Path.Combine(evidence,$"recording-{on}.png"));
        }
        var sidebar=window.Controls.Find("Sidebar",true).Single();var transition=window.Controls.OfType<UiTransition>().Single();
        sidebar.Controls.OfType<Button>().Single(b=>b.Text=="Clips").PerformClick();await transition.Completion;
        var gallery=window.Gallery;var source=gallery.Clips.First();gallery.SetClips(Enumerable.Range(0,40).Select(i=>source with{Name=$"Replay-test-{i:00}.mp4"}).ToArray());
        await gallery.PrepareVisibleThumbnailsAsync();gallery.AutoScrollPosition=new(0,100);await Task.Delay(150);
        Require(gallery.MoreBelow,"Library overflow did not show its bottom treatment");
        var old=gallery.AutoScrollPosition.Y;SendMessage(gallery.Handle,0x115,1,0);await Task.Delay(450);
        Require(gallery.AutoScrollPosition.Y<old-20,"Native scrollbar line input stopped working");Save("library-bottom-blur.png");
        gallery.AutoScrollPosition=new(0,int.MaxValue);await gallery.PrepareVisibleThumbnailsAsync();await Task.Delay(100);
        Require(!gallery.MoreBelow,"Bottom treatment remained after the last clip");Save("library-at-end.png");
        sidebar.Controls.OfType<Button>().Single(b=>b.Text=="Settings").PerformClick();await transition.Completion;await Task.Delay(150);
        var settings=(ScrollableControl)window.Controls.Find("SettingsPage",true).Single();
        SendMessage(settings.Handle,0x115,3,0);await Task.Delay(150);Require(settings.AutoScrollPosition.Y<0,"Settings native scrolling stopped working");Save("settings-scroll.png");
        Console.WriteLine("PASS On/Off switch bottom border, floating library/settings scrollbar input, overflow-only library blur and clear final row.");
        void Save(string name){window.Update();using var image=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(window.Location,Point.Empty,image.Size);image.Save(Path.Combine(evidence,name));}
    }
}
