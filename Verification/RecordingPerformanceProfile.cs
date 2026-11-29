using System.Diagnostics;
using System.Text.Json;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Platform;
using Vortice;
using Vortice.Direct3D11;
using Vortice.DXGI;

internal static class RecordingPerformanceProfile
{
    internal static void Run(string evidence)
    {
        evidence=Path.GetFullPath(evidence);if(Directory.Exists(evidence))throw new IOException("Choose a fresh profile directory.");Directory.CreateDirectory(evidence);
        object audio;
        using(var fixture=new Fixture())
        using(var buffer=new AudioSegmentBuffer(fixture.Root,new(48000,2),new JsonLog(TextWriter.Null)))
        {
            buffer.SetRetention(TimeSpan.FromHours(1));var seed=new byte[192];
            for(var i=0;i<200;i++)buffer.Append(new(TimeSpan.FromSeconds(i*3),seed));
            var pcm=new byte[1920];var allocated=GC.GetAllocatedBytesForCurrentThread();using var process=Process.GetCurrentProcess();var cpu=process.TotalProcessorTime;var clock=Stopwatch.StartNew();
            for(var i=0;i<10000;i++)buffer.Append(new(TimeSpan.FromTicks(TimeSpan.FromSeconds(600).Ticks+i*100000L),pcm));
            clock.Stop();process.Refresh();audio=new {packets=10000,retainedSegments=200,wallMs=clock.Elapsed.TotalMilliseconds,cpuMs=(process.TotalProcessorTime-cpu).TotalMilliseconds,allocatedBytes=GC.GetAllocatedBytesForCurrentThread()-allocated};
        }
        object gpu;
        using(var device=new CaptureDevice())
        using(var processor=new GpuVideoProcessor(device,1920,1080,1280,720,60,new RawRect(0,0,1920,1080),true))
        {
            var textures=new List<ID3D11Texture2D>();
            try
            {
                for(var i=0;i<3;i++)
                {
                    var texture=device.NativeDevice.CreateTexture2D(new Texture2DDescription { Width=1920,Height=1080,MipLevels=1,ArraySize=1,Format=Format.B8G8R8A8_UNorm,SampleDescription=new(1,0),Usage=ResourceUsage.Default,BindFlags=BindFlags.RenderTarget|BindFlags.ShaderResource });
                    textures.Add(texture);using var view=device.NativeDevice.CreateRenderTargetView(texture);device.Context.ClearRenderTargetView(view,new Vortice.Mathematics.Color4(i==0?1:0,i==1?1:0,i==2?1:0,1));
                }
                for(var i=0;i<20;i++)processor.Process(textures[i%3],0);
                device.Context.Flush();var allocated=GC.GetAllocatedBytesForCurrentThread();using var process=Process.GetCurrentProcess();var cpu=process.TotalProcessorTime;var clock=Stopwatch.StartNew();
                for(var i=0;i<240;i++)processor.Process(textures[i%3],0);
                device.Context.Flush();clock.Stop();process.Refresh();
                var creations=processor.InputViewCreations;
                if(creations!=3)throw new InvalidDataException("GPU conversion did not reuse the three pooled input views.");
                gpu=new { frames=240,sourceTextures=3,wallMs=clock.Elapsed.TotalMilliseconds,cpuMs=(process.TotalProcessorTime-cpu).TotalMilliseconds,allocatedBytes=GC.GetAllocatedBytesForCurrentThread()-allocated,inputViewCreations=creations };
            }
            finally { foreach(var texture in textures)texture.Dispose(); }
        }
        var result=JsonSerializer.Serialize(new {audio,gpu,limits="Synthetic audio append and GPU conversion API work; not gameplay FPS or end-to-end recording latency."},new JsonSerializerOptions {WriteIndented=true});
        File.WriteAllText(Path.Combine(evidence,"profile.json"),result);Console.WriteLine(result);
    }
}
