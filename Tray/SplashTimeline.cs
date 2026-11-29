namespace InstantReplay.Tray;

internal enum SplashPhase { Heating, Pop, Reaction, BrushLeft, BrushRight, Satisfied, Reveal }
internal enum SplashStage { Preloading, SplashIntroduction, LayoutReadiness, WindowExpansion, ProgressiveReveal, ApplicationReady }
internal enum SplashCue { Heating, Pop, Launch, Steam, BrushLeft, BrushRight, Reveal }
internal readonly record struct SplashCuePoint(double Seconds, SplashCue Cue, string File);

internal static class SplashTimeline
{
    internal const double PopTime = .70, LeftContact = 1.72, RightContact = 2.12, RevealTime = 2.50, RevealDuration = .75;
    internal const double ExpansionDuration = .45, RevealStart = .08; // Begin gliding UI in immediately as window expands
    internal static readonly SplashCuePoint[] Cues =
    [new(0,SplashCue.Heating,"heating"), new(PopTime,SplashCue.Pop,"pop"), new(.72,SplashCue.Launch,"launch"),
     new(.96,SplashCue.Steam,"steam"), new(LeftContact,SplashCue.BrushLeft,"brush-a"), new(RightContact,SplashCue.BrushRight,"brush-b")];
    private static readonly (double Time,int Frame)[] Poses =
    [(0,0),(.70,1),(1.50,2),(LeftContact,3),(1.82,4),(1.94,5),(2.02,6),(RightContact,7),(2.22,8),(2.32,9),(2.40,10),(2.46,11)];
    internal static int Pose(double seconds)
    {
        var frame=0;
        foreach(var pose in Poses){if(seconds<pose.Time)break;frame=pose.Frame;}
        return frame;
    }
    internal static SplashPhase Phase(double seconds) => seconds switch
    { <.70=>SplashPhase.Heating, <1.20=>SplashPhase.Pop, <1.50=>SplashPhase.Reaction, <2.02=>SplashPhase.BrushLeft,
      <2.40=>SplashPhase.BrushRight, <RevealTime=>SplashPhase.Satisfied, _=>SplashPhase.Reveal };
    internal static double Soot(double seconds)=>seconds<PopTime?0:seconds<LeftContact?1:seconds<RightContact?.5:0;
    internal static float Rise(double seconds)
    {
        ReadOnlySpan<(double Time,float Value)> points=[(0,0),(.70,0),(.78,60),(.88,114),(.98,104),(1.10,108)];
        for(var i=1;i<points.Length;i++)
        {
            if(seconds>points[i].Time)continue;
            var t=Math.Clamp((seconds-points[i-1].Time)/(points[i].Time-points[i-1].Time),0,1);
            return points[i-1].Value+(points[i].Value-points[i-1].Value)*(float)(t*t*(3-2*t));
        }
        return 108;
    }
    internal static double Expansion(double t) => MotionTokens.PageGlideEase(Math.Clamp(t, 0, 1));
}
