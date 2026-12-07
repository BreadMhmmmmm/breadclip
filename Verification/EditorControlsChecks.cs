using System.Reflection;
using InstantReplay.Tray;
internal static class EditorControlsChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]private static extern bool SetWindowDisplayAffinity(nint hwnd,uint affinity);
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    private static T Field<T>(object owner,string name)=>(T)owner.GetType().GetField(name,Flags)!.GetValue(owner)!;
    private static IEnumerable<Control> All(Control parent){foreach(Control child in parent.Controls){yield return child;foreach(var nested in All(child))yield return nested;}}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        window.ClientSize=new(1536,1024);await Task.Delay(180);
        var toolbar=window.Controls.Find("CaptureToolbar",true).OfType<RecordingToolbar>().Single();
        var save=Field<Button>(window,"_save");Require(save is RoundedButton{RaisedSurface:true,AnimatedBorder:true},"Save lacks Share treatment.");
        save.Enabled=true;Save(window,"home-toolbar.png");save.Enabled=false;
        var duration=window.Controls.Find("CaptureToolbar",true).Single().Controls.OfType<RecordingField>().SelectMany(c=>c.Controls.OfType<ComboBox>()).Single(c=>c.AccessibleName=="Replay duration to save");
        var original=duration.SelectedIndex;
        window.ShowCaptureControls();await Task.Delay(200);
        var popout=Application.OpenForms.OfType<CaptureControlsWindow>().Single(); popout.TopMost=true; popout.Activate();
        Require(toolbar.FindForm()==popout&&toolbar.Compact,"Pop-out duplicated rather than moved the live toolbar.");
        Require(save.FindForm()==popout&&save.Top+save.Parent!.Top>=toolbar.SettingsBounds.Bottom,"Save is not below compact settings.");
        Require(popout.CaptureExcluded,"Pop-out is not excluded from capture.");
        foreach(var field in toolbar.Controls.OfType<RecordingField>())Require(toolbar.SettingsBounds.Contains(field.Bounds),$"Compact recording field clipped: {field.GetType().Name} {field.Bounds}.");
        duration.SelectedIndex=0;Require(duration.SelectedIndex==0,"Live duration control failed in popout.");duration.SelectedIndex=original;
        // This isolated, non-recording fixture temporarily allows its own pixels
        // to be photographed for QA; the production window remains excluded.
        Require(SetWindowDisplayAffinity(popout.Handle,0),"Cannot temporarily inspect isolated popout.");
        try { await Task.Delay(180);save.Enabled=true;Save(popout,"capture-popout.png");save.Enabled=false; }
        finally { Require(SetWindowDisplayAffinity(popout.Handle,0x11),"Cannot restore fixture capture exclusion."); }
        // Actual display/duration dropdown lifetimes must survive being anchored in the detached form.
        await window.ChooseRecordingScreensAsync();await Task.Delay(100);Field<CaptureOptionsDropdown>(window,"_captureDropdown").Close();
        typeof(RecorderWindow).GetMethod("ShowDurationDropdown",Flags)!.Invoke(window,null);await Task.Delay(100);Field<CaptureOptionsDropdown>(window,"_captureDropdown").Close();
        window.Hide();Require(popout.Visible,"Capture pop-out followed the hidden main window.");window.Show();window.Activate();
        popout.Close();await Task.Delay(150);Require(!toolbar.Compact&&toolbar.FindForm()==window&&save.FindForm()==window,"Closing popout failed to restore the same controls.");
        window.ShowCaptureControls();await Task.Delay(80);Application.OpenForms.OfType<CaptureControlsWindow>().Single().Close();
        var clip=window.Gallery.Clips.First();window.OpenClip(clip);await window.PreviewLoad;window.Preview.Pause();await Task.Delay(150);
        var editor=window.Editor;var transition=Field<UiTransition>(window,"_transition");
        var groups=Field<Dictionary<string,EditorToolGroup>>(editor,"_toolGroups");
        var history=window.Controls.Find("EditorHistory",true).Single();
        foreach(var name in new[]{"UndoEdit","RedoEdit","ResetAllEdits"})Require(history.Contains(window.Controls.Find(name,true).Single()),name+" remains outside editing tools.");
        var move=window.Controls.Find("MoveEditorTools",true).OfType<RoundedButton>().Single();Require(move.Width<=42,"Dock action is not compact/icon-only.");
        var paneToggle=Field<Button>(window,"_inspectorToggle");
        for(var pass=0;pass<2;pass++)
        {
            window.ToggleInspector();await window.InspectorMotion;await Task.Delay(40);
            Require(Math.Abs(paneToggle.Left+paneToggle.Width/2d-editor.ClientSize.Width/2d)<1,"Collapsed arrow not centered.");Save(window,$"collapsed-{pass}.png");
            window.ToggleInspector();await window.InspectorMotion;await Task.Delay(40);
            // The first docking frame must reproduce the intact preview perimeter, not a synthesized card.
            var body=Field<TableLayoutPanel>(window,"_editorBody");var workspace=Field<TimelineWorkspace>(window,"_editorWorkspace");
            using var before=new Bitmap(body.Width,body.Height);using(var g=Graphics.FromImage(before))g.CopyFromScreen(body.PointToScreen(Point.Empty),Point.Empty,before.Size);
            var samples=0;var matched=0;var captured=false;
            void Presented(object? sender,EventArgs e)
            {
                if(captured||transition.Kind!=NavigationMotion.Layout||transition.CaptureFrame() is not{} image)return;captured=true;
                var bytes=new byte[4];var bounds=workspace.Bounds;
                foreach(var p in new[]{new Point(bounds.Left+2,2),new Point(bounds.Right-3,2),new Point(bounds.Left+2,bounds.Height/2),new Point(bounds.Right-3,bounds.Height/2),new Point(bounds.Left+2,bounds.Bottom-3),new Point(bounds.Right-3,bounds.Bottom-3)})
                {
                    image.CopyPixels(new System.Windows.Int32Rect(p.X,p.Y,1,1),bytes,4,0);var expected=before.GetPixel(p.X,p.Y);samples++;
                    if(Math.Abs(expected.R-bytes[2])+Math.Abs(expected.G-bytes[1])+Math.Abs(expected.B-bytes[0])<18)matched++;
                }
                var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));using var file=File.Create(Path.Combine(evidence,$"dock-first-{pass}.png"));png.Save(file);
            }
            transition.FramePresented+=Presented;move.PerformClick();await transition.Completion;await Task.Delay(40);transition.FramePresented-=Presented;
            Require(!UiMotion.Enabled||captured&&matched==samples,$"Dock perimeter flashed: {matched}/{samples} matched.");
        }
        foreach(var size in new[]{new Size(1536,1024),new Size(1060,760)})
        {
            window.ClientSize=size;await Task.Delay(180);
            foreach(var section in new[]{0,1,2,3})
            {
                await editor.ShowSectionAsync(section);
                var column=Field<FlowLayoutPanel>(editor,new[]{"_exportTools","_tools","_audioTools","_captionTools"}[section]);
                foreach(var group in All(column).OfType<EditorToolGroup>().ToArray())
                {
                    for(var ancestor=group.Parent;ancestor is not null&&ancestor!=column;ancestor=ancestor.Parent)
                        if(ancestor is EditorToolGroup parentGroup)parentGroup.SetExpanded(true,false);
                    group.SetExpanded(true);await group.Expansion;
                    var body=Field<FlowLayoutPanel>(group,"_body");
                    foreach(Control child in body.Controls)
                    {
                        if(!child.Visible)continue;
                        Require(child.Right<=body.ClientSize.Width+1,$"{group.Title} child exceeds body width: {child.Name} {child.Bounds}.");
                        if(child is EditorActionButton)Require(child.Height>=56&&child.Bottom<=body.Height+1,$"{group.Title} action clips vertically: {child.Bounds} body={body.Size}.");
                    }
                    foreach(var layout in All(body).Where(c=>c is FlowLayoutPanel or TableLayoutPanel))
                        foreach(Control child in layout.Controls)
                            if(child.Visible && child.Width>0)Require(child.Right<=layout.ClientSize.Width+1,$"Nested field clips in {group.Title}: {child.Name} {child.Bounds}, parent={layout.Size}.");
                    Save(window,$"tools-{size.Width}-{section}-{group.Name}.png");group.SetExpanded(false);await group.Expansion;
                }
            }
        }
        foreach(var name in new[]{"ShowZoomTracks","ShowSpeedTracks","ShowFiltersTracks","ShowAudioTracks"})
        {
            var button=window.Controls.Find(name,true).OfType<RoundedButton>().Single();Require(button.RaisedSurface&&!button.NavigationStyle,"Timeline choice still renders as a text-only tag.");
            typeof(Control).GetMethod("OnMouseEnter",Flags)!.Invoke(button,[EventArgs.Empty]);await Task.Delay(80);
            Require(!UiMotion.Enabled||Field<double>(button,"_hover")>0,"Track button hover did not animate.");
            typeof(Control).GetMethod("OnMouseLeave",Flags)!.Invoke(button,[EventArgs.Empty]);await Task.Delay(200);
            var wasSelected=button.Emphasized;button.PerformClick();await Task.Delay(350);Require(button.Emphasized!=wasSelected,"Track button stopped toggling.");
            Require(button.Glyph==(button.Emphasized?"\uE890":"\uE891"),"Track eye icon disagrees with visibility.");button.PerformClick();await Task.Delay(350);
        }
        Console.WriteLine("PASS compact live recording popout/reattach, capture exclusion, native dropdown anchors, in-pane history, icon docking, centered arrows, identical initial docking perimeter, all expanded sections at wide/compact sizes and tactile track buttons.");
        void Save(Form form,string name){form.Refresh();
using var bitmap=new Bitmap(form.Width,form.Height);using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(form.Location,Point.Empty,bitmap.Size);bitmap.Save(Path.Combine(evidence,name));}
    }
}
