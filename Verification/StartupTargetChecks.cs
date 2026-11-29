using System.Reflection;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class StartupTargetChecks
{
    internal static Task RunAsync(string evidence)
    {
        Directory.CreateDirectory(evidence); var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>
        {
            Exception? failure=null;
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
                var displays=InstantReplay.Poc.RollingSession.AvailableDisplays().Take(2).ToArray();
                if(displays.Length<2)throw new InvalidDataException("Two connected screens are required for startup selection proof");
                var preferences=Path.Combine(evidence,"settings.json");
                RecorderPreferences.Save(preferences,30,false,displayName:displays[0].Name,displayNames:displays.Select(d=>d.Name).ToArray());
                using var context=new TrayApplicationContext(evidence,enableEdgeTab:false,startRecording:false);
                using var timer=new System.Windows.Forms.Timer{Interval=50}; var watch=System.Diagnostics.Stopwatch.StartNew();
                timer.Tick+=async(_,_)=>
                {
                    var initializing=(bool)typeof(TrayApplicationContext).GetField("_initializing",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(context)!;
                    if(initializing&&watch.Elapsed.TotalSeconds<10)return; timer.Stop();
                    try
                    {
                        if(initializing||context.SelectedDisplays.Count!=2||context.RecordingSessions.Count!=0||!RecorderPreferences.LoadDisplayNames(preferences,new JsonLog(TextWriter.Null)).SequenceEqual(displays.Select(d=>d.Name)))
                            throw new InvalidDataException("Startup collapsed a stored multi-screen selection or started an unwanted capture");
                        Console.WriteLine("PASS startup retains both selected screens and persisted target order in library-only mode");
                    }
                    catch(Exception error){failure=error;}
                    finally{await context.ExitAsync();}
                };
                timer.Start(); Application.Run(context);
            }
            catch(Exception error){failure=error;}
            finally{System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();}
            if(failure is null)done.TrySetResult();else done.TrySetException(failure);
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();return done.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
