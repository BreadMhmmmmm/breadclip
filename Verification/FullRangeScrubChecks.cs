using System.Reflection;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;

internal static class FullRangeScrubChecks
{
    internal static Task RunAsync()
    {
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{try{Run();done.SetResult();}catch(Exception error){done.SetException(error);}}){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();return done.Task;
    }
    private static void Run()
    {
        using var timeline=new WaveformTimeline{Size=new(700,240)};timeline.CreateControl();
        var wheel=typeof(WaveformTimeline).GetMethod("OnMouseWheel",BindingFlags.Instance|BindingFlags.NonPublic)!;
        foreach(var (numerator,denominator) in new[]{(30,1),(60,1),(144,1),(240,1),(30000,1001),(60000,1001)})
        {
            const int seconds=300;var count=seconds*numerator/denominator;
            var frames=Enumerable.Range(0,count).Select(i=>(long)i*denominator*TimeSpan.TicksPerSecond/numerator).ToArray();
            timeline.Loading(TimeSpan.FromSeconds(seconds));timeline.SetData(new(new(TimeSpan.FromSeconds(seconds),1920,1080,numerator/(double)denominator),[],VideoFrames:frames));
            timeline.Position=TimeSpan.FromTicks(frames[0]);
            var mismatches=0;
            foreach(var direction in new[]{1,-1})
            {
                for(var i=1;i<count;i++)
                {
                    var before=timeline.Position;wheel.Invoke(timeline,[new HandledMouseEventArgs(MouseButtons.None,0,350,80,-120*direction)]);
                    var expected=frames[direction>0?i:count-1-i];
                    if(direction*(timeline.Position.Ticks-before.Ticks)<=0)throw new InvalidDataException($"Wheel stuck at {numerator}/{denominator} FPS, direction {direction}, step {i}: {before.Ticks}->{timeline.Position.Ticks}; expected {expected}");
                    if(timeline.Position.Ticks!=expected)mismatches++;
                    // The seek callback/preview feeds the position back to the timeline.
                    timeline.Position=timeline.Position;
                }
                var edge=timeline.Position;wheel.Invoke(timeline,[new HandledMouseEventArgs(MouseButtons.None,0,350,80,-120*direction)]);
                if(timeline.Position!=edge)throw new InvalidDataException("Scrubbing crossed a source endpoint");
            }
            if(mismatches!=0)throw new InvalidDataException($"Source timestamp precision lost on {mismatches} steps at {numerator}/{denominator} FPS");
            Console.WriteLine($"PASS every frame to end and back: {numerator}/{denominator} FPS, {count} frames, exact timestamps, reversible endpoints");
        }
    }
}
