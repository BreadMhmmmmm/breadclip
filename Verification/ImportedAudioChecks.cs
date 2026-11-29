using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;
internal static class ImportedAudioChecks
{
    internal static async Task RunAsync(string source,string directory)
    {
        Directory.CreateDirectory(directory);using var runtime=new MediaFoundationRuntime();
        var sourceLayout=ClipAudioLayout.Read(source)??throw new InvalidDataException("Use a three-source test fixture.");
        var imported=Path.Combine(directory,"imported.mp4");
        using(var reader=MediaFactory.MFCreateSourceReaderFromURL(source,null))
        using(var attributes=MediaFactory.MFCreateAttributes(1))
        {
            attributes.Set(SinkWriterAttributeKeys.ReadwriteDisableConverters,1u).CheckError();
            using var writer=MediaFactory.MFCreateSinkWriterFromURL(imported,null,attributes);
            reader.SetStreamSelection(SourceReaderIndex.AllStreams,false);var map=new Dictionary<int,int>();
            var videoIndex=-1;
            for(var i=0;i<16;i++){using var type=reader.GetNativeMediaType((SourceReaderIndex)i,0);if(type.GetGUID(MediaTypeAttributeKeys.MajorType)==MediaTypeGuids.Video){videoIndex=i;break;}}
            var indices=new[]{videoIndex}.Concat(sourceLayout.Tracks.Select(t=>t.Stream)).ToArray();
            foreach(var i in indices){using var type=reader.GetNativeMediaType((SourceReaderIndex)i,0);var output=writer.AddStream(type);writer.SetInputMediaType(output,type,null);map.Add(i,output);reader.SetStreamSelection((SourceReaderIndex)i,true);}
            writer.BeginWriting();var ended=new HashSet<int>();
            while(ended.Count<indices.Length)
            {
                using var sample=reader.ReadSample(SourceReaderIndex.AnyStream,SourceReaderControlFlag.None,out var actual,out var flags,out _);
                if((flags&SourceReaderFlag.Error)!=0)throw new IOException("Fixture remux failed.");
                if(sample is not null)writer.WriteSample(map[actual],sample);
                if((flags&SourceReaderFlag.EndOfStream)!=0)ended.Add(actual);
            }
            writer.Finalize();
        }
        if(ClipAudioLayout.Read(imported)is not null)throw new InvalidDataException("Import unexpectedly contains app metadata.");
        var outputPath=Path.Combine(directory,"edited.mp4");
        await Mp4Transcoder.EditAsync(imported,outputPath,new(TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(3),new()),new JsonLog(),null,CancellationToken.None);
        using var audio=new DecodedClipAudio(outputPath);
        if(audio.Tracks.Count!=3||Math.Abs(audio.Duration.TotalSeconds-2)>.1)throw new InvalidDataException("Imported edit lost tracks or trim.");
        foreach(var track in audio.Tracks){foreach(var t in audio.Tracks)audio.SetGain(t.Stream,t.Stream==track.Stream?1:0);audio.Seek(TimeSpan.Zero);var packet=audio.ReadPacket()??throw new InvalidDataException("No source audio.");if(!packet.Mixed.Any(b=>b!=0))throw new InvalidDataException("A retained track is empty.");}
        Console.WriteLine("PASS imported MP4 without Bread Clip metadata retains three independently decodable source tracks after trimming/export.");
    }
}
