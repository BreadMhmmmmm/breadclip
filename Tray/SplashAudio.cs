using System.Collections.Concurrent;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace InstantReplay.Tray;

// One preloaded mixer and one output device. All device/decoder work stays off the UI thread.
internal sealed class SplashAudio : IDisposable
{
    private readonly BlockingCollection<SplashCue> _commands = new();
    private readonly HashSet<SplashCue> _played = [];
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly bool _enabled;
    private readonly float _gain;
    private volatile bool _disposed;
    private int _next;
    private volatile bool _outputOpened;
    internal bool OutputOpened => _outputOpened;
    internal Task Ready => _ready.Task;
    internal int CueCount => _played.Count;
    internal SplashAudio(AppearancePreferences preferences)
    {
        _enabled=preferences.SaveSound&&preferences.SaveSoundVolume>0;
        _gain=Math.Clamp(preferences.SaveSoundVolume/100f,0,4)*.65f;
        if(_enabled)_=Task.Factory.StartNew(Run,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        else _ready.TrySetResult();
    }
    internal void Advance(double seconds)
    {
        while(_next<SplashTimeline.Cues.Length&&seconds>=SplashTimeline.Cues[_next].Seconds)
        {
            var cue=SplashTimeline.Cues[_next++];
            if(seconds-cue.Seconds<.14)Trigger(cue.Cue);
        }
    }
    internal void Trigger(SplashCue cue)
    {
        if(_disposed||!_enabled||!OutputOpened||!_played.Add(cue))return;
        try{_commands.TryAdd(cue);}catch(InvalidOperationException){ }
    }
    private static float[] Read(string name)
    {
        using var source=typeof(SplashAudio).Assembly.GetManifestResourceStream("InstantReplay.Tray.Assets.Splash."+name+".wav");
        if(source is null)return [];
        using var reader=new WaveFileReader(source);
        if(reader.WaveFormat.SampleRate!=48000||reader.WaveFormat.Channels!=2||reader.TotalTime.TotalSeconds>2)return [];
        var samples=reader.ToSampleProvider();
        var result=new float[(int)(reader.Length/reader.WaveFormat.BlockAlign)*reader.WaveFormat.Channels];
        var count=samples.Read(result,0,result.Length);
        return count==result.Length?result:result[..count];
    }
    private void Run()
    {
        WasapiOut? output=null;
        try
        {
            var sounds=new Dictionary<SplashCue,float[]>();
            foreach(var point in SplashTimeline.Cues)sounds[point.Cue]=Read(point.File);
            sounds[SplashCue.Reveal]=Read("reveal");
            if(_disposed){_ready.TrySetResult();return;}
            var mixer=new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000,2)){ReadFully=true};
            output=new WasapiOut(AudioClientShareMode.Shared,true,25);
            var limited=new LimitedSamples(mixer);
            output.Init(new SampleToWaveProvider(limited));
            output.Play();_outputOpened=true;_ready.TrySetResult();
            foreach(var cue in _commands.GetConsumingEnumerable())
            {
                if(_disposed)break;
                if(sounds.TryGetValue(cue,out var samples)&&samples.Length>0)mixer.AddMixerInput(new CueSamples(samples,_gain));
            }
            limited.BeginStop();Thread.Sleep(60);
        }
        catch(Exception error) when(error is System.Runtime.InteropServices.ExternalException or InvalidOperationException or ArgumentException or IOException)
        { _ready.TrySetResult(); }
        finally
        {
            output?.Stop();output?.Dispose();_ready.TrySetResult();
        }
    }
    private sealed class CueSamples(float[] samples,float gain) : ISampleProvider
    {
        private int _position;
        public WaveFormat WaveFormat { get; }=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);
        public int Read(float[] buffer,int offset,int count)
        {
            var read=Math.Min(count,samples.Length-_position);
            for(var i=0;i<read;i++)buffer[offset+i]=samples[_position+i]*gain;
            _position+=read;return read;
        }
    }
    private sealed class LimitedSamples(ISampleProvider source) : ISampleProvider
    {
        private volatile bool _stopping;
        private int _release = 1152;
        internal void BeginStop()=>_stopping=true;
        public WaveFormat WaveFormat=>source.WaveFormat;
        public int Read(float[] buffer,int offset,int count)
        {
            var read=source.Read(buffer,offset,count);
            for(var i=offset;i<offset+read;i++)
            {
                var gain=_stopping?Math.Max(0,_release--)/1152f:1;
                buffer[i]=ConfirmationSounds.Limited(buffer[i]*gain)*.85f;
            }
            return read;
        }
    }
    public void Dispose()
    {
        if(_disposed)return;_disposed=true;
        _commands.CompleteAdding();
    }
}
