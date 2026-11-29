using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
internal static class SharedAudioChecks
{
    internal static async Task RunAsync(string source,string directory)
    {
        Directory.CreateDirectory(directory);using var runtime=new MediaFoundationRuntime();var log=new JsonLog();
        var original=ClipAudioLayout.Read(source)??throw new InvalidDataException("Use a three-track fixture.");
        var mic=original.Tracks.First(t=>t.Name.Contains("Microphone"));
        var edited=Path.Combine(directory,"edited.mp4");
        await Mp4Transcoder.EditAsync(source,edited,new(TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(3),new(),1,original.Tracks.ToDictionary(t=>t.Stream,t=>t.Stream==mic.Stream?0d:1d)),log,null,CancellationToken.None);
        var layout=ClipAudioLayout.Read(edited)!;if(layout.Tracks.Count!=3)throw new InvalidDataException("Edited copy lost sources.");
        var native=Path.Combine(directory,"native.mp4");await Mp4Transcoder.ShareNativeAsync(edited,native,log,null,CancellationToken.None);NativeShareChecks.AssertSameMedia(edited,native);
        var compressed=Path.Combine(directory,"compressed.mp4");await Mp4Transcoder.CompressAsync(edited,compressed,5_000_000,log,null,CancellationToken.None);
        foreach(var path in new[]{native,compressed})
        {
            var shared=ClipAudioLayout.Read(path)??throw new InvalidDataException("Shared file lost its source map.");
            if(shared.Tracks.Count!=3||shared.Tracks.Any(t=>t.Gain!=1)||shared.MasterGain!=1)throw new InvalidDataException("Shared source count/gains are wrong.");
            using var audio=new DecodedClipAudio(path);var packet=audio.ReadPacket(16384)??throw new InvalidDataException("Shared audio is empty.");
            var micIndex=shared.Tracks.ToList().FindIndex(t=>t.Name.Contains("Microphone"));
            if(WasapiPcmBuffer.PcmPeak(packet.Sources[micIndex])>.001)throw new InvalidDataException("Muted microphone can be recovered from shared source.");
            if(packet.Sources.Where((b,i)=>i!=micIndex).Any(b=>WasapiPcmBuffer.PcmPeak(b)<.001))throw new InvalidDataException("An audible source was discarded.");
            Console.WriteLine($"PASS {Path.GetFileName(path)}: three independent sources retained; muted microphone irrecoverably silent; original video/copy preserved.");
        }
    }
}
