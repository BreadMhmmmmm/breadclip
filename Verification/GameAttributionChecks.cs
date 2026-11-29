using InstantReplay.Tray;
internal static class GameAttributionChecks
{
    private static void Check(bool value,string message){if(!value)throw new InvalidDataException(message);}
    internal static void Run()
    {
        Check(ForegroundGameTracker.Identify("forhonor",@"A:\ForHonor\forhonor.exe")=="For Honor","Custom-install For Honor was not identified.");
        ApplicationActivity[] events=[new(0,1,"EA Sports FC27","FC27"),new(20,1,"","Desktop"),new(30,1,"For Honor","forhonor"),new(50,1,"","Desktop"),new(70,1,"","notepad"),new(0,2,"EA Sports FC27","FC27")];
        string Label(double start,double end)=>RecordedApplicationHistory.Resolve(events,1,start,end);
        Check(Label(25,60)=="For Honor","Game plus desktop lost its game or inherited an older game.");
        Check(Label(51,69)=="Desktop","Desktop-only replay inherited stale game metadata.");
        Check(Label(71,80)=="notepad","Application-only replay lost its application.");
        Check(Label(0,60)=="EA Sports FC27","Dominant-game tie did not stay deterministic.");
        Check(Label(15,60)=="For Honor","Mixed-game replay did not choose its dominant captured game.");
        Check(RecordedApplicationHistory.Resolve(events,2,30,60)=="EA Sports FC27","Attribution leaked between monitors.");
        var snapshot=new ReplayActivity(events,1,100,80);
        Check(snapshot.Label(10,30)=="For Honor","Delayed save was not mapped back to its actual source interval.");
        Check(Label(90,90)=="Desktop","Empty interval invented a game.");
    }
}
