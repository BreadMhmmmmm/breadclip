using System.Threading.Channels;
using InstantReplay.Poc.Capture;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
internal static class MfRecordingSmoke
{
    internal static async Task RunAsync(string directory)
    {
        Directory.CreateDirectory(directory);
        using var runtime=new MediaFoundationRuntime();using var device=new CaptureDevice();
        var display=Displays.Enumerate().First(d=>d.IsPrimary);
        using var capture=new WgcDisplayCapture(device.Device,display,new RecorderStats(),new JsonLog());capture.Start();
        using var seed=await capture.Frames.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));capture.Stop();
        for(var i=0;i<2;i++)
        {
            using var frames=new FrozenFrames(seed);var encoder=new MediaFoundationSinkWriterEncoder(device,new RecorderStats(),30,i==0?RecordingQuality.Compact:RecordingQuality.Balanced);
            var path=Path.Combine(directory,$"mf-{i}.mp4");await encoder.EncodeAsync(frames,display,path).WaitAsync(TimeSpan.FromSeconds(40));
            Mp4Inspector.Inspect(path,expectAudio:false,maximumFrameRate:30);
            Console.WriteLine($"PASS forced Media Foundation recording session {i}: {encoder.Description}, {new FileInfo(path).Length} bytes; GPU NV12 input and decoded output. Adapter={device.AdapterName}");
        }
    }
    private sealed class FrozenFrames:IFrameSource,IDisposable
    {
        private readonly Channel<CapturedFrame> _frames=Channel.CreateUnbounded<CapturedFrame>();
        internal FrozenFrames(CapturedFrame seed){for(var i=0;i<60;i++)_frames.Writer.TryWrite(seed.DuplicateAt(TimeSpan.FromSeconds(i/30d)));_frames.Writer.TryComplete();}
        public ChannelReader<CapturedFrame> Frames=>_frames.Reader;
        public TimeSpan StartTimestamp=>TimeSpan.Zero;
        public TimeSpan EndTimestamp=>TimeSpan.FromSeconds(2);
        public void Dispose(){while(_frames.Reader.TryRead(out var frame))frame.Dispose();}
    }
}

