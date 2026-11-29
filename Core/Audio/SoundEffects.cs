using System.Buffers.Binary;
using System.Text.Json.Serialization;
using InstantReplay.Poc.Encoding;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace InstantReplay.Poc.Audio;

internal sealed record SoundEffectAsset(string Name,[property:JsonIgnore] byte[] Pcm)
{
    internal string Id {get;}=Guid.NewGuid().ToString("N");
    internal double Seconds=>Pcm.Length/192000d;
    internal static SoundEffectAsset Load(string path)
    {
        using var reader=new MediaFoundationReader(path);
        if(reader.TotalTime.TotalSeconds is <=0 or >180)throw new ArgumentException("Choose audio up to three minutes long.");
        ISampleProvider samples=reader.ToSampleProvider();
        if(samples.WaveFormat.Channels==1)samples=new MonoToStereoSampleProvider(samples);
        if(samples.WaveFormat.Channels!=2)throw new ArgumentException("Choose mono or stereo audio.");
        if(samples.WaveFormat.SampleRate!=48000)samples=new WdlResamplingSampleProvider(samples,48000);
        var pcm=new SampleToWaveProvider16(samples);
        using var data=new MemoryStream();var buffer=new byte[16384];int count;
        while((count=pcm.Read(buffer,0,buffer.Length))>0)
        {
            if(data.Length+count>32*1024*1024)throw new ArgumentException("Choose a smaller audio file (32 MB decoded maximum).");
            data.Write(buffer,0,count);
        }
        if(data.Length<4)throw new InvalidDataException("The audio file contains no samples.");
        return new(Path.GetFileNameWithoutExtension(path),data.ToArray());
    }
}
internal sealed record SoundEffectClip(SoundEffectAsset Asset,double Start,double Duration,double Offset=0,double Gain=1)
{
    internal double End=>Start+Duration;
    internal void Validate(double duration)
    {
        if(Asset is null||Asset.Pcm.Length==0||Asset.Pcm.Length%4!=0||!double.IsFinite(Start)||!double.IsFinite(Duration)||!double.IsFinite(Offset)||Start<0||Offset<0||Duration<=0||End>duration+.001||Offset+Duration>Asset.Seconds+.001)
            throw new ArgumentException("Place sound effects inside the clip and their source audio.");
        AudioMixSettings.ValidateGain(Gain);
    }
}
internal static class SoundEffectMix
{
    internal static void Apply(byte[] mixed,long outputFrame,VideoEdit edit,IReadOnlyList<SoundEffectClip> clips,double master)
    {
        if(clips.Count==0)return;
        for(var frame=0;frame<mixed.Length/4;frame++)
        {
            var time=edit.Speeds is {Count:>0}?edit.SourceAt((outputFrame+frame)/48000d):edit.Start.TotalSeconds+(outputFrame+frame)/48000d;
            for(var channel=0;channel<2;channel++)
            {
                var at=frame*4+channel*2;
                double value=BinaryPrimitives.ReadInt16LittleEndian(mixed.AsSpan(at,2));
                foreach(var clip in clips)
                {
                    if(time<clip.Start||time>=clip.End)continue;
                    var sourceFrame=(int)((time-clip.Start+clip.Offset)*48000);
                    if(sourceFrame<0||sourceFrame>=clip.Asset.Pcm.Length/4)continue;
                    var fade=Math.Min(1,Math.Min((time-clip.Start)*200,(clip.End-time)*200));
                    value+=BinaryPrimitives.ReadInt16LittleEndian(clip.Asset.Pcm.AsSpan(sourceFrame*4+channel*2,2))*clip.Gain*master*fade;
                }
                BinaryPrimitives.WriteInt16LittleEndian(mixed.AsSpan(at,2),(short)Math.Clamp(Math.Round(value),short.MinValue,short.MaxValue));
            }
        }
    }
}
