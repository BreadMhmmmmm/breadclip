using System.Reflection;
using InstantReplay.Tray;
using InstantReplay.Poc.Encoding;
internal static class EditorHierarchyChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Require(bool value, string why) { if (!value) throw new InvalidDataException(why); }
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        window.ClientSize = new(1536, 1024); window.Refresh(); await Task.Delay(180);
        var sidebar = window.Controls.Find("Sidebar", true).OfType<NavigationSidebar>().Single();
        var originalIcons = sidebar.Controls.OfType<RoundedButton>().Select(b => (b.Text,b.Glyph)).ToArray();
        var clip = window.Gallery.Clips.First(); var originalBytes = new FileInfo(clip.Path).Length;
        window.OpenClip(clip); await window.PreviewLoad; await Task.Delay(250);
        var editor = window.Editor;
        var transition = (UiTransition)typeof(RecorderWindow).GetField("_transition", Flags)!.GetValue(window)!;
        var groups = (Dictionary<string,EditorToolGroup>)typeof(PreviewEditor).GetField("_toolGroups", Flags)!.GetValue(editor)!;
        var dock = window.Controls.Find("MoveEditorTools", true).OfType<Button>().Single();
        var share = window.Controls.Find("EditorShareAction", true).Single().Controls.OfType<RoundedButton>().Single();
        Require(share.AnimatedBorder && share.RaisedSurface && share.HoverShimmer, "Share lost its tactile surface or animation.");
        Require(window.InspectorOnRight && dock.Text == "Move tools left", "Initial editor docking is not explicit/right aligned.");
        foreach (var section in new[] {0,1,2,3})
        {
            await editor.ShowSectionAsync(section); Save($"wide-section-{section}.png");
            Require(share.Visible && share.Height >= 40 && share.Bottom <= share.Parent!.ClientSize.Height, "Share is clipped.");
        }
        await editor.ShowSectionAsync(1);
        foreach (var key in new[]{"Frame","Zoom","Slow motion & speed","Style","Highlights"})
        {
            var group=groups[key]; group.SetExpanded(true); await Settle(group); Save($"tool-{key.Replace(" ","-")}.png");
            group.SetExpanded(false); await Settle(group); Require(!group.Expanded,"Tool could not close.");
        }
        groups["Frame"].SetExpanded(true,false);
        editor.OpenTool("Crop");
        var beforeCrop=window.Preview.Crop;
        window.Controls.Find("DrawVideoFrame",true).OfType<Button>().Single().PerformClick();
        var overlay=(CropOverlay)typeof(ClipPreview).GetField("_crop",Flags)!.GetValue(window.Preview)!; var fit=VideoFraming.Fit(overlay.ActualWidth,overlay.ActualHeight,window.Preview.SourceSize.Width,window.Preview.SourceSize.Height);
        overlay.BeginSelection(new(fit.X+fit.Width*.1,fit.Y+fit.Height*.1)); overlay.MoveSelection(new(fit.X+fit.Width*.9,fit.Y+fit.Height*.9)); overlay.CompleteSelection();
        Require(window.Preview.Crop!=beforeCrop,"Draw crop failed."); var crop=window.Preview.Crop;
        await Task.Delay(250);window.Controls.Find("UndoEdit",true).OfType<Button>().Single().PerformClick();
        Require(window.Preview.Crop==beforeCrop,"Undo no longer works.");window.Controls.Find("RedoEdit",true).OfType<Button>().Single().PerformClick();
        Require(window.Preview.Crop==crop,"Redo no longer works.");
        var frames=0; void Frame(object? s, EventArgs e) { if (transition.Kind==NavigationMotion.Layout) frames++; }
        transition.FramePresented+=Frame;
        foreach(var right in new[]{false,true,false,true})
        {
            dock.PerformClick(); await transition.Completion; await Task.Delay(40);
            Require(window.InspectorOnRight==right && dock.Text==(right?"Move tools left":"Move tools right"),"Dock side did not toggle.");
            Require(window.Preview.Crop==crop && window.Preview.LoadedPath==clip.Path,"Docking lost media/edits.");
            var motionFrame = false;
            void CaptureRail(object? sender, EventArgs e)
            {
                if (motionFrame || transition.Kind != NavigationMotion.Inspector || transition.InspectorWidth is not (>100 and <320) || transition.CaptureFrame() is not {} frame) return;
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
                using var output=File.Create(Path.Combine(evidence,$"collapse-moving-{right}.png"));png.Save(output);motionFrame=true;
            }
            transition.FramePresented += CaptureRail;
            window.ToggleInspector(); await window.InspectorMotion; transition.FramePresented -= CaptureRail; Require(!window.InspectorExpanded,"Collapse failed."); Save($"rail-{right}.png");
            window.Controls.Find("EditorTabAudio",true).OfType<Button>().Single().PerformClick(); await transition.Completion;
            Require(window.InspectorExpanded && editor.SelectedSection==2,"Collapsed tab did not reopen correct tool."); await Task.Delay(40);
        }
        transition.FramePresented-=Frame; Require(!UiMotion.Enabled || frames>4,"Docking did not present intermediate frames.");
        window.ClientSize=new(1060,760); await Task.Delay(180);
        foreach(var section in new[]{0,1,2,3}) { await editor.ShowSectionAsync(section); Save($"compact-section-{section}.png"); Require(share.Visible && share.Width>200,"Compact share action disappeared."); }
        window.ClientSize=new(1536,1024); await Task.Delay(180); await editor.ShowSectionAsync(0);
        await editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(90));
        Require(editor.LastExportPath is{} output && new FileInfo(output).Length>0,"Export failed after redesign.");
        Require(new FileInfo(clip.Path).Length==originalBytes,"Source clip changed.");
        Require(sidebar.Controls.OfType<RoundedButton>().Select(b=>(b.Text,b.Glyph)).SequenceEqual(originalIcons),"Main sidebar changed.");
        var preferences=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(evidence,"window.json")));
        Require(preferences.RootElement.GetProperty("ToolsOnRight").GetBoolean(),"Dock side was not saved."); preferences.Dispose();
        Save("export-complete.png");
        Console.WriteLine($"PASS editor hierarchy: four tabs, five collapsible tools, crop/undo/redo, left/right dock ({frames} frames), both collapsed rails, compact/wide layout, export, unchanged main sidebar/source.");
        void Save(string name) { window.Refresh(); using var b=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(b))g.CopyFromScreen(window.Location,Point.Empty,b.Size);b.Save(Path.Combine(evidence,name)); }
        static async Task Settle(EditorToolGroup g) { var until=DateTime.UtcNow.AddSeconds(4);while(g.MotionRunning&&DateTime.UtcNow<until)await Task.Delay(20);Require(!g.MotionRunning,"Disclosure did not settle."); }
    }
}


