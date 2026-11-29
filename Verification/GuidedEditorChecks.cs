using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Tray;
using Wpf = System.Windows;

internal static class GuidedEditorChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Require(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
    internal static async Task PrepareAsync(string source, string evidence)
    {
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        var media = Path.Combine(evidence, "media"); Directory.CreateDirectory(media);
        using var file = File.CreateText(Path.Combine(evidence, "fixture.jsonl"));
        await Mp4Transcoder.EditAsync(source, Path.Combine(media, "Gameplay.mp4"), new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(40), new()), new JsonLog(file), null, CancellationToken.None);
        await LibraryPreview.RunAsync(media, Path.Combine(evidence, "screens"), "guided-editor");
    }
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        Geometry();
        Require(ClipTimeInput.TrySeconds("01:02.5", out var seconds) && seconds == 62.5m && ClipTimeInput.TrySeconds("1:02:03", out seconds) && seconds == 3723 &&
            !ClipTimeInput.TrySeconds("00:99", out _) && !ClipTimeInput.TrySeconds("-1", out _) && !ClipTimeInput.TrySeconds("99999999999999999999999999", out _), "Timecode parsing invalid.");
        window.ClientSize = new(1471, 1019); await Task.Delay(200);
        var sidebar = window.Controls.Find("Sidebar", true).Single();
        sidebar.Controls.OfType<Button>().Single(b => b.Text == "Clips").PerformClick();
        await window.Controls.OfType<UiTransition>().Single().Completion;
        var collapse = (Button)window.Controls.Find("ToggleSidebar", true).Single();
        if (collapse.AccessibleName?.StartsWith("Collapse", StringComparison.Ordinal) == true) { collapse.PerformClick(); await Task.Delay(450); }
        var clip = window.Gallery.Clips.Single(); var originalHash = SHA256.HashData(File.ReadAllBytes(clip.Path));
        window.OpenClip(clip); await window.PreviewLoad;
        var editor = window.Editor; var preview = window.Preview;
        await editor.ShowSectionAsync((int)ClipToolSection.Video);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var tiles = (List<FilterPresetButton>)typeof(PreviewEditor).GetField("_filterTiles", Flags)!.GetValue(editor)!;
        while (tiles.Any(t => typeof(FilterPresetButton).GetField("_thumbnail", Flags)!.GetValue(t) is null) && clock.ElapsedMilliseconds < 6000) await Task.Delay(50);
        Require(tiles.All(t => typeof(FilterPresetButton).GetField("_thumbnail", Flags)!.GetValue(t) is not null), "Filter previews did not load.");
        Save("guided-wide.png");
        var groups = (Dictionary<string, EditorToolGroup>)typeof(PreviewEditor).GetField("_toolGroups", Flags)!.GetValue(editor)!;
        foreach (var title in new[] { "Frame", "Motion", "Style", "Highlights" })
        {
            var group = groups[title]; group.SetExpanded(true, false); var height = group.Height;
            group.SetExpanded(false); await Settle(group);
            Require(!group.Expanded && group.BodyHeight == 0 && group.Height < height, title + " did not collapse.");
            group.SetExpanded(true); await Settle(group); Require(group.Expanded && group.Height == height, title + " did not reopen.");
        }
        groups["Highlights"].SetExpanded(false, false);
        var draw = (Button)editor.Controls.Find("DrawVideoFrame", true).Single(); draw.PerformClick();
        Require(preview.CropMode, "Crop action did not arm the overlay.");
        var overlay = (CropOverlay)typeof(ClipPreview).GetField("_crop", Flags)!.GetValue(preview)!;
        var fit = VideoFraming.Fit(overlay.ActualWidth, overlay.ActualHeight, preview.SourceSize.Width, preview.SourceSize.Height);
        Require(overlay.BeginSelection(new(fit.X + fit.Width*.2, fit.Y + fit.Height*.2)), "Could not begin crop inside the full frame.");
        overlay.MoveSelection(new(fit.X + fit.Width*.8, fit.Y + fit.Height*.8)); await Task.Delay(120); Save("drawing-frame.png");
        overlay.CompleteSelection(); await Task.Delay(120);
        Require(!preview.CropMode && Math.Abs(preview.Crop.Left-.2)<.001 && Math.Abs(preview.Crop.Right-.8)<.001, $"Snip did not commit the requested crop: mode={preview.CropMode}, crop={preview.Crop}.");
        var retained = preview.Crop;
        await Task.Delay(250); ((Button)editor.Controls.Find("UndoEdit",true).Single()).PerformClick(); Require(preview.Crop==new VideoCrop(),"One undo did not remove the snip.");
        ((Button)editor.Controls.Find("RedoEdit",true).Single()).PerformClick(); Require(preview.Crop==retained,"Redo did not restore the snip.");
        draw.PerformClick(); overlay.BeginSelection(new(fit.X+fit.Width*.3,fit.Y+fit.Height*.3)); overlay.MoveSelection(new(fit.Right,fit.Bottom)); preview.CancelCropDraw();
        Require(!preview.CropMode && preview.Crop == retained, "Escape/cancel lost the previous framing.");
        draw.PerformClick(); overlay.BeginSelection(new(fit.X+fit.Width*.3,fit.Y+fit.Height*.3)); overlay.MoveSelection(new(fit.Right,fit.Bottom)); await editor.ShowSectionAsync((int)ClipToolSection.Audio);
        Require(!preview.CropMode && preview.Crop==retained,"Switching tools left an unfinished crop active."); await editor.ShowSectionAsync((int)ClipToolSection.Video);
        editor.OpenTool("Crop");
        var adjust=(CheckBox)typeof(PreviewEditor).GetField("_drawCrop",Flags)!.GetValue(editor)!;
        adjust.Checked=true;Require(preview.CropMode,"Existing frame handles did not enter adjustment mode.");
        overlay.BeginSelection(new(fit.X+fit.Width*.2,fit.Y+fit.Height*.2));overlay.MoveSelection(new(fit.X+fit.Width*.25,fit.Y+fit.Height*.25));overlay.CompleteSelection();adjust.Checked=false;
        Require(!preview.CropMode&&Math.Abs(preview.Crop.Left-.25)<.001,"Existing frame handles could not resize the frame.");preview.SetCrop(retained); groups["Frame"].SetExpanded(true,false);
        Save("cropped-frame.png");
        var pixels = preview.Crop.Pixels(preview.SourceSize.Width, preview.SourceSize.Height);
        await editor.SaveAsync().WaitAsync(TimeSpan.FromSeconds(90));
        Require(editor.LastExportPath is not null && new FileInfo(editor.LastExportPath).Length > 0, "Cropped export is missing.");
        var metadata = (await Task.Run(() => ClipMediaAnalysis.Thumbnail(editor.LastExportPath!, CancellationToken.None, 160))).Metadata;
        Require(metadata.Width == pixels.Right-pixels.Left && metadata.Height == pixels.Bottom-pixels.Top, $"Exported crop differs from preview: {metadata.Width}x{metadata.Height} vs {pixels}.");
        Require(SHA256.HashData(File.ReadAllBytes(clip.Path)).SequenceEqual(originalHash), "Crop export changed the original.");
        await editor.ShowSectionAsync((int)ClipToolSection.Video);
        ((Button)editor.Controls.Find("GuidedZoom", true).Single()).PerformClick(); await Task.Delay(350);
        Require(editor.CurrentEdit.ZoomRanges?.Count > 0 && groups["Zoom"].Expanded, "Zoom shortcut did not create/select a range.");
        ((Button)editor.Controls.Find("GuidedSpeed", true).Single()).PerformClick(); await Task.Delay(350);
        Require(editor.CurrentEdit.Speeds?.Count > 0 && groups["Slow motion & speed"].Expanded, "Speed shortcut did not create/select a section.");
        ((Button)editor.Controls.Find("FilterMono", true).Single()).PerformClick();
        Require(editor.CurrentEdit.Filters?.Count == 1 && editor.CurrentEdit.Filters[0].Filter == VideoFilter.Mono, "Quick Mono preview did not apply.");
        foreach (var index in new[] { 0, 2, 3 }) { await editor.ShowSectionAsync(index); Save($"section-{index}.png"); }
        await editor.ShowSectionAsync(1); window.ClientSize = new(1060, 760); await Task.Delay(200); Save("guided-compact.png");
        Require(editor.Width == PreviewEditor.ExpandedWidth && editor.Width > 380, "Inspector width was not applied.");
        Console.WriteLine("PASS guided editor: all four sections collapse/reopen, real source filter previews, armed snip from full-frame, cancel restoration, crop output dimensions and unchanged original, Zoom/Speed shortcuts, quick Mono, all editor categories and compact/wide layouts.");
        void Save(string name) { window.Update(); using var bitmap = new Bitmap(window.Width,window.Height); using(var graphics=Graphics.FromImage(bitmap))graphics.CopyFromScreen(window.Location,Point.Empty,bitmap.Size); bitmap.Save(Path.Combine(evidence,name)); }
        static async Task Settle(EditorToolGroup group) { var deadline=DateTime.UtcNow.AddSeconds(4); while(group.MotionRunning&&DateTime.UtcNow<deadline)await Task.Delay(20); Require(!group.MotionRunning,"Disclosure did not settle."); }
    }
    private static void Geometry()
    {
        var overlay = new CropOverlay { VideoWidth=1920,VideoHeight=1080 };
        overlay.Measure(new Wpf.Size(1000,600)); overlay.Arrange(new Wpf.Rect(0,0,1000,600));
        var fit=VideoFraming.Fit(1000,600,1920,1080);
        overlay.BeginDraw();Require(!overlay.BeginSelection(new(10,0)),"Crop accepted a letterbox click.");
        Require(overlay.BeginSelection(new(fit.X+fit.Width*.8,fit.Y+fit.Height*.8)),"Crop rejected a valid point.");
        overlay.MoveSelection(new(fit.X+fit.Width*.2,fit.Y+fit.Height*.2));overlay.CompleteSelection();
        Require(Math.Abs(overlay.Selection.Left-.2)<.0001&&Math.Abs(overlay.Selection.Bottom-.8)<.0001,"Reverse snip geometry wrong.");
        var retained=overlay.Selection;
        overlay.BeginDraw();overlay.BeginSelection(new(fit.X+20,fit.Y+20));overlay.MoveSelection(new(fit.Right+500,fit.Bottom+500));overlay.CancelDraw();
        Require(overlay.Selection==retained,"Cancelled snip changed the selection.");
        overlay.BeginDraw();overlay.BeginSelection(new(fit.X+100,fit.Y+100));overlay.CompleteSelection();Require(overlay.Selection==retained,"Click-only snip changed the selection.");
        overlay.BeginDraw();overlay.BeginSelection(new(fit.X+fit.Width*.2,fit.Y+fit.Height*.2));overlay.MoveSelection(new(fit.Right+500,fit.Bottom+500));overlay.CompleteSelection();
        Require(overlay.Selection.Right==1&&overlay.Selection.Bottom==1,"Outside drag did not clamp to the video.");
    }
}
