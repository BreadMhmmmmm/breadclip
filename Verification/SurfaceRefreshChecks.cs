using System.Reflection;
using InstantReplay.Tray;
internal static class SurfaceRefreshChecks
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd,uint message,nint wparam,nint lparam);
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static IEnumerable<Control> All(Control owner){foreach(Control child in owner.Controls){yield return child;foreach(var nested in All(child))yield return nested;}}
    private static void Require(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var context=(TrayApplicationContext)typeof(RecorderWindow).GetField("_context",Flags)!.GetValue(window)!;
        window.Text="";
        Require(!window.ShowIcon&&window.AccessibleName=="Bread Clip"&&MainWindowIdentity.Find()!=0,"Caption-free window lost branding/discovery");
        var heading=(Label)typeof(RecorderWindow).GetField("_pageTitle",Flags)!.GetValue(window)!;Require(heading.Text=="Bread Clip","Home heading was not renamed");
        var gallery=window.Gallery;var clip=gallery.Clips.First();
        var sidebar=window.Controls.Find("Sidebar",true).OfType<NavigationSidebar>().Single();
        using var beforeGradient=new Bitmap(sidebar.Width,sidebar.Height);using(var g=Graphics.FromImage(beforeGradient))sidebar.PaintSidebarSurface(g);
        var originalBounds=window.Bounds;window.Location=new Point(window.Left+140,window.Top+90);
        using var afterGradient=new Bitmap(sidebar.Width,sidebar.Height);using(var g=Graphics.FromImage(afterGradient))sidebar.PaintSidebarSurface(g);
        var changed=0;for(var y=0;y<sidebar.Height;y+=5)if(beforeGradient.GetPixel(10,y)!=afterGradient.GetPixel(10,y))changed++;
        Require(changed>sidebar.Height/20,"Window movement produced no immediate visible gradient feedback");window.Bounds=originalBounds;window.Refresh();await Task.Delay(180);
        var transition=(UiTransition)typeof(RecorderWindow).GetField("_transition",Flags)!.GetValue(window)!;
        var gradientFrames=0;
        void VerifyGradient(object? sender,EventArgs args)
        {
            if(gradientFrames>=6||transition.Kind!=NavigationMotion.Sidebar||transition.SidebarEdge is not (>90 and <160)||transition.CaptureFrame() is not{} frame)return;
            var colours=new HashSet<int>();var sample=new byte[4];
            for(var y=20;y<frame.PixelHeight-50;y+=24)for(var x=220;x<frame.PixelWidth-20;x+=24){frame.CopyPixels(new System.Windows.Int32Rect(x,y,1,1),sample,4,0);colours.Add(sample[0]|sample[1]<<8|sample[2]<<16);}
            if(colours.Count<=6)
            {
                void Save(System.Windows.Media.Imaging.BitmapSource source,string name){var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));using var file=File.Create(Path.Combine(evidence,name));png.Save(file);}
                Save(frame,"failed-sidebar.png");if(transition.CaptureDestination() is{} destination)Save(destination,"failed-destination.png");
            }
            Require(colours.Count>6,"Sidebar transition lost the app content snapshot");
            var backgroundPixel=new byte[4];frame.CopyPixels(new System.Windows.Int32Rect(250,230,1,1),backgroundPixel,4,0);
            Require(Math.Abs(backgroundPixel[0]-WindowTheme.Background.B)+Math.Abs(backgroundPixel[1]-WindowTheme.Background.G)+Math.Abs(backgroundPixel[2]-WindowTheme.Background.R)<18,"Sidebar snapshot has a washed-out content background");
            var pixel=new byte[4];frame.CopyPixels(new System.Windows.Int32Rect(8,8,1,1),pixel,4,0);
            using var expected=new Bitmap(sidebar.Width,sidebar.Height);using(var g=Graphics.FromImage(expected))sidebar.PaintSidebarSurface(g);
            var bandX=Math.Max(72,(int)transition.SidebarEdge!.Value-6);
            using(var full=new Bitmap((int)Math.Ceiling(transition.SidebarEdge.Value),sidebar.Height))
            {
                using(var g=Graphics.FromImage(full))sidebar.PaintSidebarSurface(g,new Rectangle(0,0,full.Width,full.Height));
                var backdrop=full.GetPixel(Math.Min(full.Width-1,bandX),500);var actual=new byte[4];frame.CopyPixels(new System.Windows.Int32Rect(bandX,500,1,1),actual,4,0);
                Require(Math.Abs(actual[0]-backdrop.B)+Math.Abs(actual[1]-backdrop.G)+Math.Abs(actual[2]-backdrop.R)<12,"Black canvas exposed behind moving sidebar");
            }
            var colour=expected.GetPixel(8,8);Require(Math.Abs(pixel[0]-colour.B)+Math.Abs(pixel[1]-colour.G)+Math.Abs(pixel[2]-colour.R)<9,"Collapse toggle mask breaks the gradient");
            var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));using var output=File.Create(Path.Combine(evidence,$"sidebar-gradient-{gradientFrames++}.png"));encoder.Save(output);
        }
        transition.FramePresented+=VerifyGradient;
        try{for(var cycle=0;cycle<2;cycle++){await (Task)typeof(RecorderWindow).GetMethod("ToggleSidebarAsync",Flags)!.Invoke(window,null)!;}}
        finally{transition.FramePresented-=VerifyGradient;}
        Require(gradientFrames>0,"No intermediate sidebar gradient frames checked");
        Console.WriteLine($"PASS immediate movement gradient ({changed} sampled rows changed), collapse/reopen");

        var dashboard=(DashboardView)typeof(RecorderWindow).GetField("_dashboard",Flags)!.GetValue(window)!;
        var storage=dashboard.Controls.Find("DashboardStorage",true).Single();
        var cpu=dashboard.Controls.Find("DashboardPerformance",true).Single();
        Console.WriteLine($"Storage info: visible={storage.Visible}, bounds={storage.Bounds}, cpu={cpu.Bounds}");
        Require(storage.Visible&&storage.Parent==cpu&&storage.Top==11&&storage.Height==28,"Storage info not aligned to pop-out");
        typeof(Control).GetMethod("OnMouseEnter",Flags)!.Invoke(cpu,[EventArgs.Empty]);await Task.Delay(250);
        using(var image=new Bitmap(dashboard.Width,dashboard.Height)){dashboard.DrawToBitmap(image,new(Point.Empty,image.Size));image.Save(Path.Combine(evidence,"storage-hover.png"));}
        Require(gallery.IsUnread?.Invoke(clip)==true,"New clip has no unread marker");
        using(var image=new Bitmap(window.Width,window.Height)){window.DrawToBitmap(image,new(Point.Empty,image.Size));image.Save(Path.Combine(evidence,"unread-home.png"));}
        typeof(RecorderWindow).GetMethod("MarkClipOpened",Flags)!.Invoke(window,[clip]);
        Require(gallery.IsUnread?.Invoke(clip)==false,"Opening clip did not clear unread marker");
        window.WindowState=FormWindowState.Normal;window.Bounds=new(100,80,1200,820);
        typeof(RecorderWindow).GetMethod("SaveWindowPreferences",Flags)!.Invoke(window,null);
        using(var restored=new RecorderWindow(context))
        {
            restored.Show();await Task.Delay(350);
            Require(restored.Bounds==window.Bounds,"Window size/position did not restore");
            Require(restored.Gallery.IsUnread?.Invoke(clip)==false,"Opened clip state did not survive recreation");
            restored.CloseForExit();
        }
        using(var dialog=new DisplaySelectionPanel(context))
        using(var popup=new CaptureOptionsDropdown(dialog))
        {
            popup.ShowAt(window.Controls.Find("QuickTarget",true).Single());await Task.Delay(400);
            Require(popup.Visible&&Application.OpenForms.OfType<Form>().All(f=>f.Name!="ChooseRecordingScreens"),"Display picker opened as a dialog");
            var map=dialog.Controls.Find("DisplayMap",true).Single();var buttons=map.Controls.OfType<RoundedButton>().ToArray();
            Require(buttons.Length==context.AvailableDisplays().Count,"Monitor diagram missing a screen");
            if(buttons.Length>1){foreach(var button in buttons.Where(b=>!b.Emphasized))button.PerformClick();Require(dialog.SelectedDisplays.Length==buttons.Length,"Cannot select both monitors");buttons[0].PerformClick();Require(dialog.SelectedDisplays.Length==buttons.Length-1,"Cannot deselect one monitor");}
            Require(buttons.All(b=>map.ClientRectangle.Contains(b.Bounds)),"Monitor diagram clipped");
            using var image=new Bitmap(dialog.Width,dialog.Height);dialog.DrawToBitmap(image,new(Point.Empty,image.Size));Require(image.GetPixel(1,1).ToArgb()==WindowTheme.Surface.ToArgb(),"Display card corner has black overpaint");image.Save(Path.Combine(evidence,"display-picker.png"));popup.Close();
        }
        using(var duration=new ReplayDurationPanel(context,[("30 seconds",30),("1 minute",60),("2 minutes",120),("3 minutes",180),("4 minutes",240),("5 minutes",300)]))
        using(var popup=new CaptureOptionsDropdown(duration))
        {
            popup.ShowAt(window.Controls.Find("QuickTarget",true).Single());await Task.Delay(300);
            var inputs=All(duration).OfType<DurationWheel>().ToArray();
            Require(inputs.Length==3,"Inline custom duration fields missing");
            var hour=inputs.Single(c=>c.AccessibleName=="Hours");var minute=inputs.Single(c=>c.AccessibleName=="Minutes");var second=inputs.Single(c=>c.AccessibleName=="Seconds");
            hour.Value=1;minute.Value=2;second.Value=3;Require(duration.Seconds==3723,"Inline duration conversion wrong");
            var applied=0;duration.Applied+=()=>applied++;
            All(duration).OfType<Button>().Single(b=>b.Text=="5 minutes").PerformClick();Require(duration.Seconds==300&&applied==1,"Duration preset did not apply inside dropdown");
            using var image=new Bitmap(duration.Width,duration.Height);duration.DrawToBitmap(image,new(Point.Empty,image.Size));Require(image.GetPixel(1,1).ToArgb()==WindowTheme.Surface.ToArgb(),"Duration card corner has black overpaint");image.Save(Path.Combine(evidence,"duration-dropdown.png"));popup.Close();
        }
        using(var combo=new ModernComboBox())
        {
            combo.Items.AddRange(["First","Second"]);window.Controls.Add(combo);combo.SelectedIndex=1;
            SendMessage(combo.Handle,0x20A,(nint)(120<<16),0);Require(combo.SelectedIndex==1,"Wheel changed combo selection");
            SendMessage(combo.Handle,0x20A,(nint)(-120<<16),0);Require(combo.SelectedIndex==1,"Reverse wheel changed combo selection");window.Controls.Remove(combo);
        }
        await window.ChooseRecordingScreensAsync();await Task.Delay(80);
        var toggled=(CaptureOptionsDropdown)typeof(RecorderWindow).GetField("_captureDropdown",Flags)!.GetValue(window)!;
        Require(toggled.Visible,"Display dropdown did not open");await window.ChooseRecordingScreensAsync();Require(!toggled.Visible,"Second display click did not close");
        typeof(RecorderWindow).GetMethod("ShowDurationDropdown",Flags)!.Invoke(window,null);await Task.Delay(80);
        toggled=(CaptureOptionsDropdown)typeof(RecorderWindow).GetField("_captureDropdown",Flags)!.GetValue(window)!;
        Require(toggled.Visible,"Duration dropdown did not open");typeof(RecorderWindow).GetMethod("ShowDurationDropdown",Flags)!.Invoke(window,null);Require(!toggled.Visible,"Second duration click did not close");
        CaptureOptionsDropdown? previous=null;
        for(var cycle=0;cycle<6;cycle++)
        {
            if(cycle%2==0)await window.ChooseRecordingScreensAsync();
            else typeof(RecorderWindow).GetMethod("ShowDurationDropdown",Flags)!.Invoke(window,null);
            await Task.Delay(80);
            var current=(CaptureOptionsDropdown)typeof(RecorderWindow).GetField("_captureDropdown",Flags)!.GetValue(window)!;
            Require(current.Visible,"Owned dropdown failed to reopen");
            if(previous is not null)Require(previous.IsDisposed,"Replaced dropdown was not released");
            var content=((ToolStripControlHost)current.Items[0]).Control;
            Require(All(content).OfType<SmoothPanel>().All(p=>!p.VerticalScroll.Visible),"Dropdown requires scrolling at normal desktop size");
            current.Close(ToolStripDropDownCloseReason.AppClicked);
            Require(!current.IsDisposed,"Popup disposed inside native close event");
            await Task.Delay(50);previous=current;
        }
        var feedback=new RoundedButton("Save Clip",true).WithIcon("\uE72D");window.Controls.Add(feedback);
        feedback.TransitionContent("Saved clip","\uE73E");await Task.Delay(330);
        Require(feedback.Text=="Saved clip"&&feedback.Glyph=="\uE73E","Save success content failed");
        feedback.TransitionContent("Save Clip","\uE72D");await Task.Delay(330);
        Require(feedback.Text=="Save Clip"&&feedback.Glyph=="\uE72D","Save content did not restore");window.Controls.Remove(feedback);feedback.Dispose();
        Console.WriteLine("PASS six owned display/duration outside-click dismissals/reopens, no scrolling, and animated save/tick restoration");
        var tray=(ContextMenuStrip)typeof(TrayApplicationContext).GetField("_menu",Flags)!.GetValue(context)!;
        tray.Show(window,new Point(220,120));tray.Items[1].Select();await Task.Delay(200);
        using(var image=new Bitmap(tray.Width,tray.Height)){tray.DrawToBitmap(image,new(Point.Empty,image.Size));image.Save(Path.Combine(evidence,"tray-menu.png"));}tray.Close();
        tray.Show(window,new Point(220,120));
        var rate=(ToolStripMenuItem)typeof(TrayApplicationContext).GetField("_frameRates",Flags)!.GetValue(context)!;
        rate.ShowDropDown();await Task.Delay(200);
        Require(rate.DropDown.Region is{} rounded&&!rounded.IsVisible(0,0)&&rounded.IsVisible(rate.DropDown.Width/2,rate.DropDown.Height/2),"Tray submenu HWND is not rounded");
        Require(((ToolStripDropDownMenu)rate.DropDown).ShowImageMargin,"Checked submenu has no checkmark gutter");
        using(var image=new Bitmap(rate.DropDown.Width,rate.DropDown.Height)){rate.DropDown.DrawToBitmap(image,new(Point.Empty,image.Size));image.Save(Path.Combine(evidence,"tray-checked-submenu.png"));}rate.HideDropDown();tray.Close();
        var poster=new Rectangle(20,20,160,90);var dot=ClipGallery.UnreadBounds(poster);
        Require(dot.Left+dot.Width*3/4==poster.Right&&dot.Top+dot.Height/2==poster.Top,"Unread marker does not straddle the corner");
        Console.WriteLine("PASS unread marker clear/persistence, restored bounds, visual multi-display selection and diagram bounds");
        await PixelWelcomeChecks.RunAsync(window,evidence);
    }
}
