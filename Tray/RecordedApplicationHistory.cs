using System.Diagnostics;
namespace InstantReplay.Tray;

internal readonly record struct ApplicationActivity(double At,nint Monitor,string Game,string Application,string? Executable=null);
internal sealed record ReplayActivity(ApplicationActivity[] Samples,nint Monitor,double At,double SourceSeconds)
{
    internal string Label(double sourceStart,double duration)=>RecordedApplicationHistory.Resolve(Samples,Monitor,At-SourceSeconds+sourceStart,At-SourceSeconds+sourceStart+duration);
    internal string? ExecutableFor(string label,double sourceStart,double duration)
    {
        var start=At-SourceSeconds+sourceStart;
        var end=start+duration;
        var samples=Samples.Where(sample=>sample.Monitor==Monitor&&sample.At<end).OrderBy(sample=>sample.At).ToArray();
        for(var i=samples.Length-1;i>=0;i--)
        {
            if(i+1<samples.Length&&samples[i+1].At<=start)break;
            var sample=samples[i];
            if((sample.Game==label||sample.Application==label)&&!string.IsNullOrEmpty(sample.Executable))
                return sample.Executable;
        }
        return null;
    }
}
// Metadata follows the captured interval and monitor, never an arbitrary running process.
internal sealed class RecordedApplicationHistory
{
    private readonly List<ApplicationActivity> _samples=[];
    internal static double Now=>Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
    internal void Record(ApplicationActivity activity)
    {
        var previous=_samples.LastOrDefault(sample=>sample.Monitor==activity.Monitor);
        if(previous.Monitor==activity.Monitor&&previous.Game==activity.Game&&previous.Application==activity.Application&&previous.Executable==activity.Executable)return;
        _samples.Add(activity);
        var cutoff=activity.At-InstantReplay.Poc.ReplayDuration.MaximumSeconds-60;
        // Retain the state immediately preceding the oldest supported replay.
        foreach(var monitor in _samples.Select(sample=>sample.Monitor).Distinct().ToArray())
        {
            var preceding=_samples.LastOrDefault(sample=>sample.Monitor==monitor&&sample.At<cutoff);
            if(preceding!=default)_samples.RemoveAll(sample=>sample.Monitor==monitor&&sample.At<preceding.At);
        }
    }
    internal void EndGame(string game)
    {foreach(var sample in _samples.GroupBy(sample=>sample.Monitor).Select(group=>group.Last()).Where(sample=>sample.Game==game).ToArray())Record(new(Now,sample.Monitor,"","Desktop"));}
    internal ReplayActivity Capture(nint monitor,TimeSpan source)=>new(_samples.ToArray(),monitor,Now,source.TotalSeconds);
    internal static string Resolve(IEnumerable<ApplicationActivity> samples,nint monitor,double start,double end)
    {
        var ordered=samples.Where(sample=>sample.Monitor==monitor&&sample.At<end).OrderBy(sample=>sample.At).ToArray();
        var games=new Dictionary<string,double>();var apps=new Dictionary<string,double>();
        for(var i=0;i<ordered.Length;i++)
        {
            var sample=ordered[i];var seconds=Math.Min(end,i+1<ordered.Length?ordered[i+1].At:end)-Math.Max(start,sample.At);
            if(seconds<=0)continue;
            if(sample.Game.Length>0)games[sample.Game]=games.GetValueOrDefault(sample.Game)+seconds;
            if(sample.Application.Length>0)apps[sample.Application]=apps.GetValueOrDefault(sample.Application)+seconds;
        }
        return (games.Count>0?games:apps).OrderByDescending(pair=>pair.Value).Select(pair=>pair.Key).FirstOrDefault()??"Desktop";
    }
}
