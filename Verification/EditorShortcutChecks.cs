using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Tray;

internal static class EditorShortcutChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    private static void Require(bool ok,string reason) { if(!ok)throw new InvalidDataException(reason); }
    internal static async Task RunAsync(RecorderWindow window,string evidence)
    {
        var editor=window.Editor; var preview=window.Preview;
        var path=preview.LoadedPath!; var hash=SHA256.HashData(File.ReadAllBytes(path));
        var clipboard=Clipboard.GetDataObject();
        try
        {
            await editor.ShowSectionAsync(2);
            var volume=(NumericUpDown)typeof(PreviewEditor).GetField("_clipVolume",Flags)!.GetValue(editor)!;
            var original=volume.Value; volume.Value=original==80?70:80;
            editor.Timeline.Focus();
            Require(window.TryEditorShortcut(Keys.Control|Keys.Z)&&volume.Value==original,"Undo failed with timeline focus.");
            Require(window.TryEditorShortcut(Keys.Control|Keys.Shift|Keys.Z)&&volume.Value!=original,"Ctrl+Shift+Z redo failed.");
            window.TryEditorShortcut(Keys.Control|Keys.Z);
            Require(window.TryEditorShortcut(Keys.Control|Keys.Y)&&volume.Value!=original,"Ctrl+Y redo failed.");
            volume.Focus();
            Require(!window.TryEditorShortcut(Keys.Control|Keys.Z)&&!window.TryEditorShortcut(Keys.Control|Keys.C),"Editor stole native field editing.");
            editor.Timeline.Focus(); window.TryEditorShortcut(Keys.Control|Keys.Z);
            Require(window.TryEditorShortcut(Keys.Control|Keys.C),"Copy not routed from the timeline.");
            Require(Clipboard.GetFileDropList().Cast<string>().Single()==WindowsStorage.ResolveFile(path),"Copy omitted the real file path.");
            preview.Seek(TimeSpan.FromSeconds(1));window.TryEditorShortcut(Keys.I);
            preview.Seek(TimeSpan.FromSeconds(3));window.TryEditorShortcut(Keys.O);
            var trim=editor.CurrentEdit;Require(Math.Abs(trim.Start.TotalSeconds-1)<.02&&Math.Abs(trim.End.TotalSeconds-3)<.02,"I/O did not mark trim.");
            await editor.ShowSectionAsync(0);editor.Timeline.Focus();
            Require(window.TryEditorShortcut(Keys.Control|Keys.Tab),"Tool category shortcut missing.");await editor.SectionTransition;
            Require(editor.SelectedSection==1,"Ctrl+Tab did not advance tools.");
            Require(window.TryEditorShortcut(Keys.Control|Keys.Shift|Keys.Tab),"Reverse category shortcut missing.");await editor.SectionTransition;
            Require(editor.SelectedSection==0,"Ctrl+Shift+Tab did not return tools.");
            editor.Timeline.Focus(); Require(window.TryEditorShortcut(Keys.Control|Keys.S),"Export shortcut missing.");
            await ((Task)typeof(PreviewEditor).GetField("_operation",Flags)!.GetValue(editor)!).WaitAsync(TimeSpan.FromSeconds(30));
            Require(editor.LastExportPath is {} exported&&new FileInfo(exported).Length>0,"Ctrl+S did not export.");
            Require(SHA256.HashData(File.ReadAllBytes(path)).SequenceEqual(hash),"Editor shortcuts modified the source.");
            window.ToggleInspector();await window.Controls.OfType<UiTransition>().Single().Completion;
            var exportTab=window.Controls.Find("EditorTabExport",true).OfType<RoundedButton>().Single();
            var share=(RoundedButton)typeof(PreviewEditor).GetField("_shareButton",Flags)!.GetValue(editor)!;
            Require(exportTab.Glyph!=share.Glyph,"Collapsed Export still uses the Share symbol.");
            Require(Math.Abs(exportTab.Left-(editor.ClientSize.Width-exportTab.Width)/2)<=1,"Collapsed icons are off centre.");
            exportTab.PerformClick();await window.Controls.OfType<UiTransition>().Single().Completion;
            Require(window.InspectorExpanded&&editor.SelectedSection==0,"Collapsed export icon did not reopen its tools.");
            File.WriteAllText(Path.Combine(evidence,"shortcuts.txt"),"PASS window-level undo/redo, text-field exclusions, real-file copy, trim I/O, tool cycling, Ctrl+S export, source preservation and distinct clickable collapsed Export/Share symbols.");
            Console.WriteLine(File.ReadAllText(Path.Combine(evidence,"shortcuts.txt")));
        }
        finally { if(clipboard is not null)Clipboard.SetDataObject(clipboard,true);else Clipboard.Clear(); }
    }
}
