using System.Reflection;
using InstantReplay.Tray;
internal static class UpdatePopupChecks
{
    const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
    static T Field<T>(object owner,string name)=>(T)owner.GetType().GetField(name,Fields)!.GetValue(owner)!;
    static void Set(object owner,string name,object value)=>owner.GetType().GetField(name,Fields)!.SetValue(owner,value);
    static void Check(bool value,string message){if(!value)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        for(var attempt=0;attempt<150&&Field<bool>(window,"_checkingUpdate");attempt++)await Task.Delay(100);
        var context=Field<TrayApplicationContext>(window,"_context");
        var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);Set(context,"_launchPresentation",gate);
        var release=new AppRelease(new Version(0,138,0,0),new Uri("https://github.com/BreadMhmmmmm/breadclip/releases/download/v0.138.0-preview/BreadClip-win-x64.zip"),90_000_000,new string('a',64),"## Features\n- New update window with release notes.\n- Updates download inside Bread Clip.\n\n## Bug fixes\n- Smoother editor pane resizing.\n- Clearer microphone feedback.");
        Set(window,"_availableUpdate",release);Set(window,"_updatePopupPending",true);
        var show=(Task)typeof(RecorderWindow).GetMethod("ShowUpdatePopupAsync",Fields)!.Invoke(window,null)!;
        await Task.Delay(150);Check(!Application.OpenForms.OfType<UpdateAvailableDialog>().Any(),"Update popup appeared before splash completion.");
        gate.SetResult();
        await Task.Delay(500);
        Check(Application.OpenForms.OfType<UpdateAvailableDialog>().Any(),"Popup missing: "+window.Controls.Find("UpdateStatus",true).Single().Text+"; opacity="+window.Opacity+"; busy="+window.Editor.Busy);
        var popup=Application.OpenForms.OfType<UpdateAvailableDialog>().Single();var backdrop=Application.OpenForms.OfType<UpdateBackdrop>().Single();
        Check(backdrop.Bounds==window.RectangleToScreen(window.ClientRectangle),"Blur backdrop escaped the app.");
        Check(popup.Width<window.Width&&popup.Height<window.Height&&backdrop.Bounds.Contains(popup.Bounds),"Update popup is not a compact window over the app.");
        var notes=popup.Controls.Find("UpdateReleaseNotes",true).OfType<RichTextBox>().Single();Check(notes.Text.Contains("Features")&&notes.Text.Contains("Bug fixes")&&!notes.DetectUrls,"Release notes not displayed safely.");
        using(var frame=new Bitmap(window.ClientSize.Width,window.ClientSize.Height)) {using(var g=Graphics.FromImage(frame))g.CopyFromScreen(window.PointToScreen(Point.Empty),Point.Empty,frame.Size);frame.Save(Path.Combine(evidence,"update-popup.png"));}
        popup.Controls.Find("CloseUpdatePopup",true).OfType<Button>().Single().PerformClick();await show;
        Check(!Application.OpenForms.OfType<UpdateBackdrop>().Any()&&!Application.OpenForms.OfType<UpdateAvailableDialog>().Any()&&window.Enabled,"Closing did not remove the blur and restore the app.");
        Check(Field<Version>(window,"_dismissedUpdate")==release.Version,"Dismissal was not remembered for this session.");
        using(var direct=new UpdateAvailableDialog(release))
        {
            direct.Show(window);await Task.Delay(80);direct.Controls.Find("UpdateFromPopup",true).OfType<Button>().Single().PerformClick();Check(direct.DialogResult==DialogResult.Yes,"Update action did not select the existing download flow.");direct.Close();
        }
        Console.WriteLine("PASS splash completion gate, release notes, compact app-bound blurred popup, X dismissal cleanup and Update action.");
    }
}
