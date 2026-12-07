using System.Security.Cryptography;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using InstantReplay.Tray;

internal static class VideoEffectsChecks
{
    private static void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    // One frame of a five-minute clip slowed, filtered and zoomed, each on its own.
    internal static async Task TinyAsync(string source,string evidence)
    {
        Directory.CreateDirectory(evidence);using var file=File.CreateText(Path.Combine(evidence,"tiny.jsonl"));var log=new JsonLog(file);var original=SHA256.HashData(File.ReadAllBytes(source));
        const double frame=1/60d;double F(int n)=>n*frame;var length=HighlightReel.Duration(source);Require(length.TotalSeconds>290,"The clip is too short for this check");
        var edit=new VideoEdit(TimeSpan.Zero,length,new(),ZoomRanges:[new(F(17460),F(17461),2)],Speeds:[new(F(17400),F(17401),.25)],Filters:[new(F(17430),F(17431),VideoFilter.Mono,1)]);edit.Validate(length,1280,720);
        Require(Math.Abs(edit.OutputSeconds-(length.TotalSeconds+3*frame))<.002,"Slowing one frame to a quarter must add three frames: "+(edit.OutputSeconds-length.TotalSeconds));
        foreach(var (name,cut) in new[]{("whole",edit),("around",edit with{Start=TimeSpan.FromSeconds(288),End=TimeSpan.FromSeconds(293)})})
        {
            var output=Path.Combine(evidence,name+".mp4");var clock=System.Diagnostics.Stopwatch.StartNew();await Mp4Transcoder.EditAsync(source,output,cut,log,null,CancellationToken.None);
            var made=HighlightReel.Duration(output).TotalSeconds;Require(Math.Abs(made-cut.OutputSeconds)<.1,$"{name}: {made:0.000} s instead of {cut.OutputSeconds:0.000} s");
            using var runtime=new MediaFoundationRuntime();double Chroma(double at){var p=EditorSmoke.Frame(output,(long)(cut.OutputAt(at)*TimeSpan.TicksPerSecond),1280,720);double sum=0;var n=0;for(var y=20;y<700;y+=20)for(var x=20;x<1260;x+=20){var i=(y*1280+x)*4;sum+=Math.Max(p[i],Math.Max(p[i+1],p[i+2]))-Math.Min(p[i],Math.Min(p[i+1],p[i+2]));n++;}return sum/n;}
            var near=Enumerable.Range(17426,9).Select(n=>Chroma(F(n)+frame/2)).ToArray();var grey=near.Count(c=>c<12);
            Console.WriteLine($"{name}: {made:0.000} s in {clock.Elapsed.TotalSeconds:0.0} s; colour around the filtered frame {string.Join(' ',near.Select(c=>c.ToString("0")))}");Require(grey==1,$"{name}: {grey} grey frames instead of one");
        }
        Require(SHA256.HashData(File.ReadAllBytes(source)).SequenceEqual(original),"The original changed");Console.WriteLine("PASS one-frame speed, filter and zoom sections in a five-minute clip");
    }
    internal static async Task RunAsync(string evidence)
    {
        Directory.CreateDirectory(evidence);var source=Path.Combine(evidence,"source.mp4");CreatorMediaChecks.FixtureVideo(source,320,180,true,colour:true);
        var original=SHA256.HashData(File.ReadAllBytes(source));using var file=File.CreateText(Path.Combine(evidence,"effects.jsonl"));var log=new JsonLog(file);
        var edit=new VideoEdit(TimeSpan.FromSeconds(.25),TimeSpan.FromSeconds(3.75),new(),ZoomRanges:[new(1,2.5,2,.75,.25)],Speeds:[new(.5,1,.5)],Filters:[new(1,2,VideoFilter.Mono,1)]);
        edit.Validate(TimeSpan.FromSeconds(4),320,180);
        Require(edit.CropAt(.5)==new VideoCrop()&&edit.CropAt(3)==new VideoCrop(),"Zoom escaped its selected range");
        Require(edit.CropAt(1)==new VideoCrop()&&edit.CropAt(1.5)==new VideoCrop(.5,0,1,.5),"Zoom ramp/focus has wrong framing");
        Require(edit.FilterAt(.5) is null&&edit.FilterAt(2) is null&&edit.FilterAt(1.5)?.Filter==VideoFilter.Mono,"Filter escaped its selected range");
        foreach(var bad in new[]{edit with{ZoomRanges=[new(1,2),new(1.5,3)]},edit with{Filters=[new(0,5,VideoFilter.Mono)]},edit with{Filters=[new(0,2,(VideoFilter)999)]},edit with{ZoomRanges=[new(0,2,double.NaN)]}})
        {var rejected=false;try{bad.Validate(TimeSpan.FromSeconds(4),320,180);}catch(ArgumentException){rejected=true;}Require(rejected,"Invalid timed effect accepted");}
        Require(ForegroundGameTracker.Identify("cod","")=="Call of Duty"&&ForegroundGameTracker.Identify("FC27","")=="EA Sports FC27"&&ForegroundGameTracker.Identify("cs2","")=="Counter-Strike 2"&&ForegroundGameTracker.Identify("steam",@"C:\steamapps\common\steam.exe")==""&&ForegroundGameTracker.Identify("notepad",@"C:\Windows\notepad.exe")=="","Game detection assigned a false title");
        var output=Path.Combine(evidence,"timed-effects.mp4");await Mp4Transcoder.EditAsync(source,output,edit,log,null,CancellationToken.None);
        Require(Math.Abs(HighlightReel.Duration(output).TotalSeconds-edit.OutputSeconds)<.1,"Timed effects changed export duration");
        using(var runtime=new MediaFoundationRuntime())
        {
            var before=EditorSmoke.Frame(output,(long)(edit.OutputAt(.4)*TimeSpan.TicksPerSecond),320,180);var inside=EditorSmoke.Frame(output,(long)(edit.OutputAt(1.5)*TimeSpan.TicksPerSecond),320,180);var after=EditorSmoke.Frame(output,(long)(edit.OutputAt(3)*TimeSpan.TicksPerSecond),320,180);
            double Chroma(byte[] pixels){double sum=0;var count=0;for(var y=20;y<160;y+=20)for(var x=20;x<300;x+=20){var i=(y*320+x)*4;sum+=Math.Max(pixels[i],Math.Max(pixels[i+1],pixels[i+2]))-Math.Min(pixels[i],Math.Min(pixels[i+1],pixels[i+2]));count++;}return sum/count;}
            Require(Chroma(before)>25&&Chroma(inside)<8&&Chroma(after)>25,$"Export did not confine Mono to its range: {Chroma(before):0.0}/{Chroma(inside):0.0}/{Chroma(after):0.0}");
            Console.WriteLine($"PASS timed GPU export with trim/speed mapping, zoom focus/ramp, Mono inside range only; chroma {Chroma(before):0.0}/{Chroma(inside):0.0}/{Chroma(after):0.0}");
        }
        var newLooks=new List<string>();
        foreach(var filter in Enum.GetValues<VideoFilter>().Where(f=>f!=VideoFilter.Original))
        {
            var target=Path.Combine(evidence,filter+".mp4");await Mp4Transcoder.EditAsync(source,target,new(TimeSpan.Zero,TimeSpan.FromSeconds(.5),new(),Filters:[new(0,4,filter,1)]),log,null,CancellationToken.None);
            Require(new FileInfo(target).Length>0,"Empty filtered export");
            if(filter is VideoFilter.Golden or VideoFilter.Frost or VideoFilter.Neon)
                newLooks.Add(Convert.ToHexString(SHA256.HashData(ClipMediaAnalysis.Thumbnail(target,CancellationToken.None,320,.1).Bgra)));
        }
        Require(newLooks.Distinct().Count()==3,"New GPU looks did not produce distinct decoded frames");
        Require(SHA256.HashData(File.ReadAllBytes(source)).SequenceEqual(original),"Effects modified original");
        Require(!Directory.EnumerateFiles(evidence,"*.partial.mp4").Any(),"Effects left partial files");
        Console.WriteLine("PASS eight filter exports, range/bounds validation, source preservation and known-game/launcher detection");
    }
}
