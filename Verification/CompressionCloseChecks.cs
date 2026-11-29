using System.Diagnostics;
using InstantReplay.Tray;

internal static class CompressionCloseChecks
{
    internal static async Task RunAsync(RecorderWindow window, string evidence)
    {
        var source = window.Gallery.Clips.First();
        window.OpenClip(source);
        await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(40));
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var editor = (PreviewEditor)typeof(RecorderWindow).GetField("_editor", flags)!.GetValue(window)!;
        var start = (NumericUpDown)typeof(PreviewEditor).GetField("_start", flags)!.GetValue(editor)!;
        var end = (NumericUpDown)typeof(PreviewEditor).GetField("_end", flags)!.GetValue(editor)!;
        if (Environment.GetEnvironmentVariable("BREADCLIP_PROBE_EDIT_ACTIONS") == "1")
        {
            var saveAction = (Button)typeof(RecorderWindow).GetField("_saveEditedHeader", flags)!.GetValue(window)!;
            Button Header(string field) => (Button)typeof(RecorderWindow).GetField(field, flags)!.GetValue(window)!;
            foreach (var action in new[] { "_saveEditedHeader", "_compressHeader", "_quickShare" })
            {
                window.OpenClip(source);
                await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(40));
                end.Value = Math.Min(5, end.Maximum);
                if (!editor.HasChanges || !saveAction.Enabled)
                    throw new InvalidDataException("The editor did not enable the actions for a trimmed clip.");
                CompressionDialog? opened = null;
                using var poll = new System.Windows.Forms.Timer { Interval = 100 };
                poll.Tick += (_, _) =>
                {
                    opened = Application.OpenForms.OfType<CompressionDialog>().FirstOrDefault();
                    opened?.Close();
                };
                poll.Start();
                Header(action).PerformClick();
                var deadline = DateTime.UtcNow.AddSeconds(15);
                while ((editor.Busy || action != "_saveEditedHeader" && opened is null && editor.LastExportError is null) &&
                    DateTime.UtcNow < deadline)
                    await Task.Delay(50);
                poll.Stop();
                if (editor.LastExportError is { } error) throw new InvalidDataException(error);
                if (editor.LastExportPath is null || action != "_saveEditedHeader" && opened is null)
                    throw new InvalidDataException($"Edited clip action did not complete: {action}.");
                Console.WriteLine("PASS " + action + " on trimmed clip.");
                if (action != "_saveEditedHeader")
                    await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(40));
            }
            return;
        }
        // Reproduce the logged crash when a long trimmed clip is replaced by
        // a shorter result. Changing Maximum fires ValueChanged mid-reset.
        typeof(PreviewEditor).GetField("_syncing", flags)!.SetValue(editor, true);
        try { start.Maximum = end.Maximum = 600; start.Value = 274; end.Value = 280; }
        finally { typeof(PreviewEditor).GetField("_syncing", flags)!.SetValue(editor, false); }
        typeof(PreviewEditor).GetMethod("Reset", flags)!.Invoke(editor, null);
        if (start.Value != 0 || end.Value != (decimal)window.Preview.Duration.TotalSeconds)
            throw new InvalidDataException("Short-clip reset did not publish a complete trim range.");
        File.AppendAllText(Path.Combine(evidence, "closing.txt"), "PASS long-to-short trim reset from crash log\n");
        for (var iteration = 0; iteration < 5; iteration++)
        {
            window.OpenClip(source);
            await window.PreviewLoad.WaitAsync(TimeSpan.FromSeconds(40));
            window.Controls.Find("ShareQuality2", true).OfType<Button>().Single().PerformClick();
            CompressionDialog? dialog = null;
            Task? job = null;
            var closed = false;
            using var poll = new System.Windows.Forms.Timer { Interval = 5 };
            poll.Tick += (_, _) =>
            {
                dialog ??= Application.OpenForms.OfType<CompressionDialog>().FirstOrDefault();
                if (dialog is null || closed) return;
                job ??= dialog.StartCompressionAsync();
                if (dialog.Preview.Ready && (iteration % 2 == 0 || job.IsCompleted))
                {
                    closed = true;
                    File.AppendAllText(Path.Combine(evidence, "closing.txt"), $"{iteration}: ready={dialog.Preview.Ready}, busy={dialog.Busy}{Environment.NewLine}");
                    dialog.Close();
                }
            };
            poll.Start();
            await window.CompressSelectedAsync().WaitAsync(TimeSpan.FromSeconds(90));
            poll.Stop();
            if (!closed || dialog?.Result is not { } result || !File.Exists(result.Path))
                throw new InvalidDataException("Ready/close did not preserve a completed compression.");
            if (window.IsDisposed || window.Preview.Duration <= TimeSpan.Zero)
                throw new InvalidDataException("Closing the share window lost the editor.");
            if (iteration % 2 == 0)
            {
                window.Controls.Find("Sidebar", true).Single().Controls.OfType<Button>().Single(button => button.Text == "Home").PerformClick();
                await Task.Delay(700);
                var column = window.Controls.Find("DashboardWidgetColumn", true).OfType<DashboardWidgetColumn>().Single();
                if (column.HasOverflow) { column.ScrollTo(120); column.ScrollTo(0); }
            }
            await Task.Delay(15000);
            File.AppendAllText(Path.Combine(evidence, "closing.txt"), $"{iteration}: responsive after 15 seconds{Environment.NewLine}");
        }
    }
}
