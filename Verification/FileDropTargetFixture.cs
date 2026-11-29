using System.Text.Json;

internal static class FileDropTargetFixture
{
    internal static Task RunAsync(string evidence)
    {
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);Application.EnableVisualStyles();
                var area=Screen.PrimaryScreen!.WorkingArea;
                using var target=new Form{Text="Bread Clip — local drop test",FormBorderStyle=FormBorderStyle.FixedToolWindow,
                    StartPosition=FormStartPosition.Manual,Bounds=new(area.Right-310,area.Top+90,280,230),TopMost=true,ShowInTaskbar=false,AllowDrop=true,
                    BackColor=Color.FromArgb(25,28,32),ForeColor=Color.White};
                target.Controls.Add(new Label{Text="LOCAL TEST RECEIVER\nDrop a clip here",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Enabled=false});
                target.DragEnter+=(_,e)=>{File.AppendAllText(Path.Combine(evidence,"drop-events.txt"),$"enter {e.KeyState} allowed {e.AllowedEffect}\n");e.Effect=e.Data?.GetDataPresent(DataFormats.FileDrop)==true?DragDropEffects.Copy:DragDropEffects.None;};
                target.DragOver+=(_,e)=>{File.AppendAllText(Path.Combine(evidence,"drop-events.txt"),$"over {e.KeyState} allowed {e.AllowedEffect}\n");e.Effect=DragDropEffects.Copy;};
                target.DragDrop+=(_,e)=>
                {
                    File.AppendAllText(Path.Combine(evidence,"drop-events.txt"),"drop\n");
                    var paths=(string[]?)e.Data?.GetData(DataFormats.FileDrop)??[];
                    var files=paths.Select(path=>new{path,bytes=new FileInfo(path).Length,header=Convert.ToHexString(File.ReadAllBytes(path).Take(12).ToArray())}).ToArray();
                    File.WriteAllText(Path.Combine(evidence,"drop-result.json"),JsonSerializer.Serialize(new{files,formats=e.Data?.GetFormats(),copy=(e.AllowedEffect&DragDropEffects.Copy)!=0}));
                    e.Effect=DragDropEffects.Copy;target.BeginInvoke(()=>target.Close());
                };
                using var timeout=new System.Windows.Forms.Timer{Interval=20000};timeout.Tick+=(_,_)=>target.Close();timeout.Start();
                target.Shown+=(_,_)=>File.WriteAllText(Path.Combine(evidence,"drop-ready.json"),JsonSerializer.Serialize(target.RectangleToScreen(target.ClientRectangle)));
                Application.Run(target);done.TrySetResult();
            }
            catch(Exception error){done.TrySetException(error);}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();return done.Task;
    }
}
