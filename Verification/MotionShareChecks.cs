using System.Reflection;
using InstantReplay.Tray;

internal static class MotionShareChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        window.Refresh();await Task.Delay(300);Save("home-current.png");
        await NavigationMotionChecks.RunAsync(window,evidence,strictPacing:false);
        window.OpenClip(window.Gallery.Clips.First());await window.PreviewLoad;
        var editor=window.Editor;await editor.ShowSectionAsync(1);editor.OpenTool("Style");
        var motion=(UiTransition)typeof(PreviewEditor).GetField("_sectionMotion",Flags)!.GetValue(editor)!;
        var toggle=(Button)editor.Controls.Find("AllVideoFilters",true).Single();
        var grid=editor.Controls.Find("StylePresets",true).Single();
        for(var cycle=0;cycle<4;cycle++)
        {
            var positions=new List<int>();var heights=new List<int>();
            void Frame(object? sender,EventArgs e)
            {
                if(motion.ToolBounds?.TryGetValue("AllVideoFilters",out var bounds)==true)positions.Add(bounds.Top);
                if(motion.ToolBounds?.TryGetValue("StylePresets",out var style)==true)heights.Add(style.Height);
            }
            motion.FramePresented+=Frame;toggle.PerformClick();await editor.SectionTransition;motion.FramePresented-=Frame;
            Require(positions.Count>8&&positions.Distinct().Count()>8&&heights.Distinct().Count()>8,"Styles did not glide as individual children");
            Require(cycle%2==0?positions.Last()>positions.First():positions.Last()<positions.First(),"Styles glided in the wrong direction");
            Require(grid.Height==heights.Last(),"Style grid jumped at handoff");
            Console.WriteLine($"Styles {(cycle%2==0?"open":"close")}: {positions.Count} frames, {positions.Distinct().Count()} positions, grid {heights.First()}->{heights.Last()}px");
            Save($"styles-{cycle}.png");
        }
        using var source=new CompressionPreview();
        foreach(var effect in new[]{DragDropEffects.None,DragDropEffects.Copy})
        {
            var feedback=new GiveFeedbackEventArgs(effect,true);
            typeof(CompressionPreview).GetMethod("OnGiveFeedback",Flags)!.Invoke(source,[feedback]);
            Require(!feedback.UseDefaultCursors&&Cursor.Current?.Handle==Cursors.Arrow.Handle,"Drag used a prohibited/no-drop cursor");
        }
        Console.WriteLine("PASS native page/selection transitions, nested styles opening/closing and neutral drag feedback for accepted/unsupported surfaces");
        void Save(string name){using var image=new Bitmap(window.Width,window.Height);using(var g=Graphics.FromImage(image))g.CopyFromScreen(window.Location,Point.Empty,image.Size);image.Save(Path.Combine(evidence,name));}
    }
}
