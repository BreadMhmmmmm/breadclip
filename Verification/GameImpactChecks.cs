using InstantReplay.Tray;
using System.Diagnostics;
using System.Globalization;

internal static class GameImpactChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    internal static void Statistics()
    {
        var header = "Application,ProcessID,SwapChainAddress,msBetweenPresents\n";
        var csv = header + "\"Game, example.exe\",123,A,9000\n" + string.Concat(Enumerable.Repeat("\"Game, example.exe\",123,A,20\n", 1000))
            + string.Concat(Enumerable.Repeat("Game.exe,123,B,10\n", 100));
        var sample = GameFrameObserver.Parse(new StringReader(csv), 123)!;
        Require(sample.Chain == "A" && sample.Frames == 1000 && sample.Seconds == 20 && sample.Fps == 50 && sample.P95Ms == 20, "FPS math, quoted CSV, first-interval exclusion or active-chain selection failed.");
        void Reject(string text)
        { var rejected = false; try { GameFrameObserver.Parse(new StringReader(text), 123); } catch (IOException) { rejected = true; } Require(rejected, "Invalid frames were accepted."); }
        Reject(csv.Replace(",123,B,", ",999,B,"));
        Reject(header + "Game.exe,123,A,20\nGame.exe,123,A,20\n");
        Reject(header + "Game.exe,123,A,NaN\nGame.exe,123,A,Infinity\n");
        Reject("Unexpected,columns\n");
        Require(GameFrameObserver.Parse(new StringReader(""),123,false) is null, "No-CSV preflight required frame data.");
        var streamed=new List<GameFrameSample>();
        using(var reader=new SlowReader(header+"Game.exe,123,A,9000\n"+string.Concat(Enumerable.Repeat("Game.exe,123,A,20\n",1000))))
            GameFrameObserver.Parse(reader,123,true,new InlineProgress(streamed));
        Require(streamed.Count>0&&streamed.All(value=>value.Fps==50),"Live FPS samples were missing or miscomputed.");
        var result = new GameImpactResult("Example", sample, sample with { Fps = 45 }, sample);
        Require(result.Comparable && Math.Abs(result.ChangePercent + 10) < .001, "FPS comparison miscomputed loss.");
        Require(!(result with { After = sample with { Fps = 40 } }).Comparable, "Drifting baseline produced a trusted comparison.");
        Require(!(result with { After = sample with { Chain = "C" } }).Comparable, "Different rendering surfaces were compared.");
        var previous = 0.0;
        for (var i = 0; i <= 100; i++)
        { var value = MotionTokens.Ease(i / 100d); Require(value >= previous && value <= 1, "Shared motion overshoots or reverses."); previous = value; }
        Require(MotionTokens.Ease(0) == 0 && MotionTokens.Ease(1) == 1, "Motion endpoints drift.");
    }
    private sealed class InlineProgress(List<GameFrameSample> samples):IProgress<GameFrameSample>
    { public void Report(GameFrameSample value)=>samples.Add(value); }
    private sealed class SlowReader(string value):StringReader(value)
    { public override int Read(char[] buffer,int index,int count){Thread.Sleep(30);return base.Read(buffer,index,Math.Min(count,400));} }
    internal static async Task ObserverAsync(int pid, string evidence)
    {
        Directory.CreateDirectory(evidence);
        await GameFrameObserver.ValidateToolAsync(CancellationToken.None);
        var clock = Stopwatch.StartNew(); var outcome = "Trace access passed; no impact comparison attempted.";
        try { await GameFrameObserver.MeasureAsync(pid,1,true,CancellationToken.None); }
        catch (IOException error)
        { outcome = error.Message; Require(outcome.Contains("blocked frame tracing"), "Unexpected observer failure: " + outcome); }
        Require(clock.Elapsed.TotalSeconds < 15, "Preflight was not bounded.");
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        try { await GameFrameObserver.MeasureAsync(pid,20,false,cancel.Token); throw new InvalidDataException("Canceled observer succeeded."); }
        catch (OperationCanceledException) { }
        catch (IOException error) { Require(error.Message.Contains("blocked frame tracing"),error.Message); }
        Require(!Process.GetProcessesByName("PresentMon-2.6.0-x64").Any(), "Observer process survived cleanup.");
        File.WriteAllText(Path.Combine(evidence,"observer.txt"),outcome + "\nPASS bounded preflight/cancellation, no surviving observer process. Recorder was not touched.\n");
        Console.WriteLine(outcome); Console.WriteLine("PASS bounded observer cleanup; no recording changes.");
    }
}
