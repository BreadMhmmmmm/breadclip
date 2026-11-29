using System.Runtime.InteropServices;
using System.Security.Cryptography;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class NativeShareChecks
{
    internal static async Task RunAsync(string source,string evidence)
    {
        source=Path.GetFullPath(source);evidence=Path.GetFullPath(evidence);if(Directory.Exists(evidence))throw new IOException("Use a new evidence directory.");Directory.CreateDirectory(evidence);
        using var file=File.CreateText(Path.Combine(evidence,"native.jsonl"));var log=new JsonLog(file);
        var original=SHA256.HashData(File.ReadAllBytes(source));var destination=Path.Combine(evidence,"native.mp4");
        var result=await Mp4Transcoder.ShareNativeAsync(source,destination,log,null,CancellationToken.None);
        AssertSameMedia(source,result.Path);
        var refused=false;try{await Mp4Transcoder.ShareNativeAsync(source,destination,log,null,CancellationToken.None);}catch(IOException){refused=true;}
        if(!refused)throw new InvalidDataException("Native share overwrote an existing destination.");
        using var cancel=new CancellationTokenSource();var cancelled=Path.Combine(evidence,"cancel.mp4");
        try{await Mp4Transcoder.ShareNativeAsync(source,cancelled,log,new CancelProgress(cancel),cancel.Token);throw new InvalidDataException("Native export ignored cancellation.");}catch(OperationCanceledException){}
        if(File.Exists(cancelled)||Directory.EnumerateFiles(evidence,"*.partial.mp4").Any()||!original.SequenceEqual(SHA256.HashData(File.ReadAllBytes(source))))throw new InvalidDataException("Native cancellation left files or changed its source.");
        Console.WriteLine("PASS native resolution/FPS and encoded video packets unchanged, separate gain-baked audio sources, source preservation, overwrite refusal and cancellation cleanup");
    }
    internal static void AssertSameMedia(string source,string output)
    {
        using var runtime=new MediaFoundationRuntime();
        var a=Read(source,SourceReaderIndex.FirstVideoStream);var b=Read(output,SourceReaderIndex.FirstVideoStream);
        if(a.Size!=b.Size||a.Rate!=b.Rate||a.Count!=b.Count||a.Hash!=b.Hash||Math.Abs(a.First-b.First)>10000||Math.Abs(a.End-b.End)>10000)throw new InvalidDataException($"Native share changed video: source={a}, output={b}");
        using var input=MediaFactory.MFCreateSourceReaderFromURL(source,null);using var destination=MediaFactory.MFCreateSourceReaderFromURL(output,null);
        var sources=ClipAudioLayout.Resolve(source,input);var outputs=ClipAudioLayout.Resolve(output,destination);
        if(outputs.Count!=sources.Count)throw new InvalidDataException("Native share lost separate audio sources.");
        if(sources.Count==1&&ClipAudioLayout.Read(source) is null)
        {
            var mix=ClipAudioLayout.Read(source)?.MixStream;
            var original=Read(source,mix is{} index?(SourceReaderIndex)index:SourceReaderIndex.FirstAudioStream);var final=Read(output,SourceReaderIndex.FirstAudioStream);
            if(original.Count!=final.Count||original.Hash!=final.Hash)throw new InvalidDataException("Native share changed or replaced the final mix.");
        }
        Mp4Inspector.Inspect(output,outputs.Count>0);
    }
    private sealed record Media(ulong Size,ulong Rate,int Count,string Hash,long First,long End);
    private static Media Read(string path,SourceReaderIndex stream)
    {
        using var reader=MediaFactory.MFCreateSourceReaderFromURL(path,null);reader.SetStreamSelection(SourceReaderIndex.AllStreams,false);reader.SetStreamSelection(stream,true);
        using var type=reader.GetNativeMediaType(stream,0);var video=type.GetGUID(MediaTypeAttributeKeys.MajorType)==MediaTypeGuids.Video;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);var count=0;long first=0,end=0;
        while(true)
        {
            using var sample=reader.ReadSample(stream,SourceReaderControlFlag.None,out _,out var flags,out _);
            if(sample is not null)
            {
                if(count++==0)first=sample.SampleTime;end=Math.Max(end,sample.SampleTime+sample.SampleDuration);
                using var buffer=sample.ConvertToContiguousBuffer();buffer.Lock(out var pointer,out _,out var length);
                try{var bytes=new byte[length];Marshal.Copy(pointer,bytes,0,length);hash.AppendData(bytes);}finally{buffer.Unlock();}
            }
            if((flags&SourceReaderFlag.EndOfStream)!=0)break;
        }
        return new(video?type.GetUInt64(MediaTypeAttributeKeys.FrameSize):0,video?type.GetUInt64(MediaTypeAttributeKeys.FrameRate):0,count,Convert.ToHexString(hash.GetHashAndReset()),first,end);
    }
    private sealed class CancelProgress(CancellationTokenSource cancel):IProgress<VideoExportProgress>{public void Report(VideoExportProgress p)=>cancel.Cancel();}
}
