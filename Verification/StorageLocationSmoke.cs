using System.Reflection;
using System.Security.Cryptography;
using InstantReplay.Poc;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class StorageLocationSmoke
{
    internal static Task RunAsync(string evidence)
    {
        evidence = Path.GetFullPath(evidence);
        if (Directory.Exists(evidence)) throw new IOException("Choose a new evidence directory.");
        Directory.CreateDirectory(evidence);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            Exception? failure = null;
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                RecorderPreferences.Save(Path.Combine(evidence, "settings.json"), 30, captureMicrophone: false);
                using var context = new TrayApplicationContext(evidence);
                var fields = BindingFlags.Instance | BindingFlags.NonPublic;
                ((NotifyIcon)typeof(TrayApplicationContext).GetField("_icon", fields)!.GetValue(context)!).Visible = false;
                using var start = new System.Windows.Forms.Timer { Interval = 100 };
                var until = DateTime.UtcNow.AddSeconds(25);
                start.Tick += async (_, _) =>
                {
                    if ((!context.IsRecording || (bool)typeof(TrayApplicationContext).GetField("_initializing", fields)!.GetValue(context)!) && DateTime.UtcNow < until) return;
                    start.Stop();
                    try
                    {
                        if (!context.IsRecording) throw new IOException("Recorder did not start.");
                        await Task.Delay(4000);
                        var oldDirectory = context.ClipsDirectory;
                        var old = await context.SaveAsync(30) ?? throw new IOException("Initial save failed.");
                        var hash = SHA256.HashData(File.ReadAllBytes(old.Path));
                        var session = (RollingSession)typeof(TrayApplicationContext).GetField("_session", fields)!.GetValue(context)!;
                        var window = new RecorderWindow(context); // The host owns window shutdown/disposal.
                        typeof(TrayApplicationContext).GetField("_window", fields)!.SetValue(context, window);
                        var destination = Path.Combine(evidence, "Chosen clips é");
                        if (!await context.ChangeClipsDirectoryAsync(destination)) throw new IOException("Save folder did not change.");
                        if (!ReferenceEquals(session, typeof(TrayApplicationContext).GetField("_session", fields)!.GetValue(context)) ||
                            context.ClipsDirectory != session.SaveDirectory || !context.IsRecording)
                            throw new InvalidDataException("Changing folder restarted capture or changed the wrong destination.");
                        if (!File.Exists(old.Path) || !SHA256.HashData(File.ReadAllBytes(old.Path)).SequenceEqual(hash) ||
                            Directory.EnumerateFiles(context.ClipsDirectory).Any())
                            throw new InvalidDataException("Existing clips moved/changed or write validation left a file.");
                        if (window.Controls.Find("ClipsFolderPath", true).Single().Text != context.ClipsDirectory ||
                            ((ClipLibrary)typeof(RecorderWindow).GetField("_library", fields)!.GetValue(window)!).DirectoryPath != context.ClipsDirectory)
                            throw new InvalidDataException("Settings/library still point at the old folder.");
                        var settings = Path.Combine(evidence, "settings.json");
                        if (RecorderPreferences.LoadClipsDirectory(settings, new JsonLog(TextWriter.Null)) != context.ClipsDirectory)
                            throw new InvalidDataException("Save destination was not persisted.");
                        var saved = await context.SaveAsync(30) ?? throw new IOException("Save in selected folder failed.");
                        if (Path.GetDirectoryName(saved.Path) != context.ClipsDirectory || saved.Result.Duration < old.Result.Duration)
                            throw new InvalidDataException("New save missed its folder or lost existing replay history.");
                        _ = ClipMediaAnalysis.Thumbnail(saved.Path, CancellationToken.None);
                        var blocked = Path.Combine(evidence, "not-a-directory"); File.WriteAllText(blocked, "keep");
                        var selected = context.ClipsDirectory;
                        if (await context.ChangeClipsDirectoryAsync(blocked) || context.ClipsDirectory != selected || session.SaveDirectory != selected)
                            throw new InvalidDataException("Failed destination validation changed the active folder.");
                        var pending = context.SaveAsync(30);
                        if (await context.ChangeClipsDirectoryAsync(oldDirectory)) throw new InvalidDataException("Folder changed during an active save.");
                        if (await pending is null) throw new IOException("In-flight save failed during rejected folder change.");
                        var beforeSettings = File.ReadAllText(settings);
                        File.SetAttributes(settings, File.GetAttributes(settings) | FileAttributes.ReadOnly);
                        try
                        {
                            if (await context.ChangeClipsDirectoryAsync(Path.Combine(evidence, "Rejected publication")) ||
                                context.ClipsDirectory != selected || session.SaveDirectory != selected || File.ReadAllText(settings) != beforeSettings)
                                throw new InvalidDataException("Failed settings publication changed active storage.");
                        }
                        finally { File.SetAttributes(settings, FileAttributes.Normal); }
                        Console.WriteLine("PASS live folder selection/persistence, settings/library rebinding, unchanged recording session/history, decodable MP4 in new folder, old-file preservation, validation/publication failure rollback and active-save guard");
                    }
                    catch (Exception error) { failure = error; }
                    finally
                    {
                        Console.WriteLine("Storage smoke: closing host");
                        try { await context.ExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
                        catch (Exception error) { failure ??= error; context.ExitThread(); }
                        Console.WriteLine("Storage smoke: host closed");
                    }
                };
                start.Start(); Application.Run(context);
            }
            catch (Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
            if (failure is null) done.TrySetResult(); else done.TrySetException(failure);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return done.Task;
    }
}
