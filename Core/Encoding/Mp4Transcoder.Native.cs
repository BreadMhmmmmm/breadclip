using System.Buffers.Binary;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Encoding;

internal static partial class Mp4Transcoder
{
    // Keep native picture packets. Shared source tracks have their current gains
    // baked in, so a muted voice cannot be recovered by selecting another track.
    internal static Task<VideoExportResult> ShareNativeAsync(string source,string destination,JsonLog log,
        IProgress<VideoExportProgress>? progress,CancellationToken token)=>Task.Run(()=>
    {
        token.ThrowIfCancellationRequested();source=Path.GetFullPath(source);destination=Path.GetFullPath(destination);ValidatePaths(source,destination);
        var temporary=destination+$".{Guid.NewGuid():N}.partial.mp4";
        using var runtime=new MediaFoundationRuntime();
        try
        {
            using var reader=MediaFactory.MFCreateSourceReaderFromURL(source,null);
            reader.SetStreamSelection(SourceReaderIndex.AllStreams,false);reader.SetStreamSelection(SourceReaderIndex.FirstVideoStream,true);
            using var videoType=reader.GetNativeMediaType(SourceReaderIndex.FirstVideoStream,0);
            var layout=ClipAudioLayout.Read(source);var tracks=ClipAudioLayout.Resolve(source,reader);
            using var shared=layout is not null||tracks.Count>1?new EditedClipAudio(source):null;
            var audioIndex=layout is not null?(SourceReaderIndex)layout.MixStream:SourceReaderIndex.FirstAudioStream;
            using var audioType=shared is null&&tracks.Count>0?reader.GetNativeMediaType(audioIndex,0):null;
            if(audioType is not null)reader.SetStreamSelection(audioIndex,true);
            using var attributes=MediaFactory.MFCreateAttributes(1);
            attributes.Set(SinkWriterAttributeKeys.ReadwriteDisableConverters,shared is null?1u:0u).CheckError();
            using var writer=MediaFactory.MFCreateSinkWriterFromURL(temporary,null,attributes);
            var video=writer.AddStream(videoType);writer.SetInputMediaType(video,videoType,null);
            var audio=-1;var outputs=new List<ClipAudioTrack>();
            if(shared is not null)
            {
                var format=new AudioPcmFormat(48000,2);using var pcm=Mp4Remuxer.CreatePcmType(format);
                // The full mix is the first audio track: browsers and Discord play only that one.
                using var mix=Mp4Remuxer.CreateAacType(format,192_000);audio=writer.AddStream(mix);writer.SetInputMediaType(audio,pcm,null);
                foreach(var track in shared.Tracks){using var aac=Mp4Remuxer.CreateAacType(format,128_000);var stream=writer.AddStream(aac);writer.SetInputMediaType(stream,pcm,null);outputs.Add(new(stream,track.Name,1));}
            }
            else if(audioType is not null){audio=writer.AddStream(audioType);writer.SetInputMediaType(audio,audioType,null);}
            writer.BeginWriting();
            var duration=(long)reader.GetPresentationAttribute<ulong>(SourceReaderIndex.MediaSource,
                new MediaAttributeKey<ulong>(new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a")));
            var ended=new HashSet<int>();var count=0;var packet=shared?.ReadPacket(token:token);
            while(ended.Count<(audioType is null?1:2))
            {
                token.ThrowIfCancellationRequested();using var sample=reader.ReadSample(SourceReaderIndex.AnyStream,SourceReaderControlFlag.None,out var actual,out var flags,out var time);
                if((flags&(SourceReaderFlag.Error|SourceReaderFlag.NativeMediaTypeChanged|SourceReaderFlag.CurrentMediaTypeChanged))!=0)throw new InvalidDataException("The clip format changed while preparing its native copy.");
                if(sample is not null){WriteAudio(sample.SampleTime);using var type=reader.GetNativeMediaType((SourceReaderIndex)actual,0);writer.WriteSample(type.GetGUID(MediaTypeAttributeKeys.MajorType)==MediaTypeGuids.Video?video:audio,sample);count++;}
                if((flags&SourceReaderFlag.EndOfStream)!=0)ended.Add(actual);
                if(count%60==0)progress?.Report(new(Math.Clamp((int)(time*100d/Math.Max(1,duration)),0,99),1));
            }
            WriteAudio(long.MaxValue);if(count==0)throw new InvalidDataException("The clip contains no media samples.");
            writer.Finalize();writer.Dispose();token.ThrowIfCancellationRequested();
            if(outputs.Count>0)ClipAudioLayout.AppendFromSink(temporary,audio,outputs,1,shared!.Processing);
            var bytes=new FileInfo(temporary).Length;if(bytes<=0)throw new IOException("The native copy is empty.");
            File.Move(temporary,destination);progress?.Report(new(100,1));log.Info("clip_native_shared",new{source,destination,bytes,sources=outputs.Count});
            return new VideoExportResult(destination,bytes,false,"Original video and separate audio sources");
            void WriteAudio(long until)
            {
                while(packet is not null&&packet.Time<=until)
                {
                    token.ThrowIfCancellationRequested();using(var mixed=PcmSample(packet.Mixed,packet.Time,packet.Duration))writer.WriteSample(audio,mixed);
                    for(var i=0;i<outputs.Count;i++){using var stem=PcmSample(ApplySharedGain(packet.Sources[i],shared!.Tracks[i].Gain*shared.MasterGain),packet.Time,packet.Duration);writer.WriteSample(outputs[i].Stream,stem);}
                    packet=shared!.ReadPacket(token:token);
                }
            }
        }
        catch(Exception original)
        {
            try{if(File.Exists(temporary))File.Delete(temporary);}
            catch(Exception cleanup){throw new AggregateException("Native export failed and its partial file could not be removed.",original,cleanup);}
            throw;
        }
    },token);
    private static byte[] ApplySharedGain(byte[] input,double gain)
    {
        if(gain==1)return input;var output=new byte[input.Length];
        for(var i=0;i<input.Length;i+=2)BinaryPrimitives.WriteInt16LittleEndian(output.AsSpan(i,2),(short)Math.Clamp(Math.Round(BinaryPrimitives.ReadInt16LittleEndian(input.AsSpan(i,2))*gain),short.MinValue,short.MaxValue));
        return output;
    }
}
