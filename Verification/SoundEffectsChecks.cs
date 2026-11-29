using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using System.Buffers.Binary;

internal static class SoundEffectsChecks
{
    internal static async Task RunAsync(string source,string directory)
    {
        Directory.CreateDirectory(directory);
        var asset=SoundEffectAsset.Load(Path.Combine(AppContext.BaseDirectory,"Assets","Sounds","Boing.wav"));
        var clips=new[]{new SoundEffectClip(asset,.35,.5)};
        var edit=new VideoEdit(TimeSpan.Zero,TimeSpan.FromSeconds(1.5),new(),SoundEffects:clips);
        edit.Validate(TimeSpan.FromSeconds(2),1920,1080);
        var bytes=new byte[48000*4];SoundEffectMix.Apply(bytes,0,edit,clips,1);
        Require(bytes.Take(48000/4*4).All(value=>value==0),"Sound starts before its placement.");
        Require(bytes.Skip((int)(.4*192000)).Take(12000).Any(value=>value!=0),"Sound is missing at its placement.");
        Require(bytes.Skip((int)(.86*192000)).All(value=>value==0),"Sound continues beyond its end.");
        var quiet=new byte[bytes.Length];SoundEffectMix.Apply(quiet,0,edit,clips,0);
        Require(quiet.All(value=>value==0),"Master mute did not silence sound effects.");
        using var file=File.CreateText(Path.Combine(directory,"export.jsonl"));var log=new JsonLog(file);
        var result=await Mp4Transcoder.EditAsync(source,Path.Combine(directory,"edited.mp4"),edit,log,null,CancellationToken.None);
        CheckRetained(result.Path);
        var share=await Mp4Transcoder.CompressAsync(result.Path,Path.Combine(directory,"shared.mp4"),1000000,log,null,CancellationToken.None);
        CheckRetained(share.Path);
        Console.WriteLine("PASS sound placement, end cutoff, master mute, retained sound-effects source, export and compressed-share preservation.");
    }
    private static void CheckRetained(string path)
    {
        var layout=ClipAudioLayout.Read(path)??throw new InvalidDataException("Edited audio sources were lost.");
        var index=layout.Tracks.ToList().FindIndex(t=>t.Name=="Sound effects");Require(index>=0,"Sound-effects track was dropped.");
        using var audio=new EditedClipAudio(path);audio.Seek(TimeSpan.FromSeconds(.4));
        var packet=audio.ReadPacket()??throw new InvalidDataException("Exported audio is empty.");
        Require(packet.Sources[index].Any(value=>value!=0),"Exported sound-effects stem is silent.");
    }
    private static void Require(bool value,string reason){if(!value)throw new InvalidDataException(reason);}
}
