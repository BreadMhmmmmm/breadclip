using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using Vortice.MediaFoundation;

internal static class AudioTracksProbe
{
    internal static void Inspect(string path)
    {
        using var runtime = new MediaFoundationRuntime();
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        using var media = new IMFMediaSource(reader.GetServiceForStream(SourceReaderIndex.MediaSource, Guid.Empty, typeof(IMFMediaSource).GUID));
        using var presentation = media.CreatePresentationDescriptor();
        for (var i = 0; i < 10; i++)
        {
            try
            {
                using var type = reader.GetNativeMediaType((SourceReaderIndex)i, 0);
                presentation.GetStreamDescriptorByIndex(i, out _, out var descriptor);
                using (descriptor) Console.WriteLine($"Descriptor {i}: {descriptor.StreamIdentifier}");
                var major = type.GetGUID(MediaTypeAttributeKeys.MajorType);
                Console.WriteLine($"Stream {i}: {major}, {type.GetGUID(MediaTypeAttributeKeys.Subtype)}" +
                    (major == MediaTypeGuids.Audio ? $", {type.GetUInt32(MediaTypeAttributeKeys.AudioSamplesPerSecond)} Hz, {type.GetUInt32(MediaTypeAttributeKeys.AudioNumChannels)} ch" : ""));
            }
            catch (SharpGen.Runtime.SharpGenException error) { Console.WriteLine($"Stream {i}: {error.Message}"); break; }
        }
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(ClipAudioLayout.Read(path)));
    }
    internal static void Run(string path)
    {
        if (File.Exists(path)) throw new IOException("Choose a new test output.");
        using var runtime = new MediaFoundationRuntime();
        using (var writer = MediaFactory.MFCreateSinkWriterFromURL(path, null, null))
        {
            var format = new AudioPcmFormat(48000, 2);
            var streams = new List<int>();
            for (var i = 0; i < 4; i++)
            {
                using var output = Mp4Remuxer.CreateAacType(format);
                using var input = Mp4Remuxer.CreatePcmType(format);
                var stream = writer.AddStream(output);
                writer.SetInputMediaType(stream, input, null); streams.Add(stream);
            }
            writer.BeginWriting();
            for (var packet = 0; packet < 48; packet++)
            foreach (var stream in streams)
            {
                using var buffer = MediaFactory.MFCreateMemoryBuffer(4096);
                buffer.Lock(out var pointer, out _, out _);
                try { System.Runtime.InteropServices.Marshal.Copy(new byte[4096], 0, pointer, 4096); }
                finally { buffer.Unlock(); }
                buffer.CurrentLength = 4096;
                using var sample = MediaFactory.MFCreateSample(); sample.AddBuffer(buffer);
                sample.SampleTime = packet * 1024L * TimeSpan.TicksPerSecond / 48000;
                sample.SampleDuration = 1024L * TimeSpan.TicksPerSecond / 48000;
                writer.WriteSample(stream, sample);
            }
            writer.Finalize();
        }
        using var reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
        for (var i = 0; i < 4; i++) { using var type = reader.GetNativeMediaType((SourceReaderIndex)i, 0); }
        Console.WriteLine("PASS native MPEG-4 sink writes and reads four AAC tracks.");
    }
}
