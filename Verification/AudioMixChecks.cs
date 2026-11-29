using System.Buffers.Binary;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Tray;
using NAudio.Wave;

internal static class AudioMixChecks
{
    public static void Levels()
    {
        if (WasapiPcmBuffer.PcmPeak([]) != 0 || WasapiPcmBuffer.PcmPeak(new byte[16]) != 0)
            throw new InvalidDataException("Silent PCM produced audio activity.");
        foreach (var (samples, expected) in new[]
        {
            (new short[] { 0, -16384, 8192, 0 }, .5f),
            (new short[] { 0, short.MinValue }, 1f),
            (new short[] { short.MaxValue, 0 }, 32767f / 32768),
            (new short[] { 0, 0, 0, 4096 }, .125f)
        })
        {
            var pcm = new byte[samples.Length * 2];
            for (var index = 0; index < samples.Length; index++) BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(index * 2), samples[index]);
            var before = pcm.ToArray();
            if (WasapiPcmBuffer.PcmPeak(pcm) != expected || !pcm.SequenceEqual(before))
                throw new InvalidDataException("Audio activity lost a channel, overflowed negative full-scale, or modified PCM.");
        }
        try { WasapiPcmBuffer.PcmPeak([0]); throw new InvalidDataException("Truncated PCM accepted."); }
        catch (ArgumentException) { }
    }
    public static void Gains()
    {
        foreach (var (gameGain, micGain, discordGain, expected) in new[] { (1.0, .5, 0.0, 2000), (0.0, 0.0, 1.0, 4000), (0.0, 0.0, 0.0, 0), (4.0, 0.0, 0.0, 4000) })
        {
            using var game = Source(48000, 2, 256, _ => 1000);
            using var mic = Source(48000, 1, 256, _ => 2000);
            using var discord = Source(48000, 2, 256, _ => 4000);
            var mixer = new PcmAudioMixer(new (IWaveProvider, double)[] { (game, gameGain), (mic, micGain), (discord, discordGain) });
            var bytes = new byte[1024];
            if (mixer.Read(bytes, 0, bytes.Length) != bytes.Length) throw new InvalidDataException("Muted sources changed mix duration.");
            for (var offset = 0; offset < bytes.Length; offset += 2)
                if (Math.Abs(BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(offset, 2)) - expected) > 2)
                    throw new InvalidDataException("A recording-volume control affected the wrong source.");
        }
        foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, -.01, 4.01 })
        {
            try { new AudioMixSettings(invalid).Validate(); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new InvalidDataException("An invalid recording volume was accepted.");
        }
    }

    public static void GainPreferences()
    {
        using var fixture = new Fixture();
        var path = Path.Combine(fixture.Root, "settings.json");
        var settings = new AudioMixSettings(4, .5, 0);
        var log = new JsonLog(TextWriter.Null);
        RecorderPreferences.Save(path, 30, false, settings);
        RecorderPreferences.Save(path, 144);
        if (RecorderPreferences.LoadAudioMix(path, log) != settings || RecorderPreferences.LoadMicrophone(path, log))
            throw new InvalidDataException("Changing FPS reset saved recording volumes or microphone state.");
        var original = File.ReadAllText(path);
        var rejected = false;
        try { RecorderPreferences.Save(path, 60, true, new AudioMixSettings(double.NaN)); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        if (!rejected || File.ReadAllText(path) != original) throw new InvalidDataException("Invalid volumes overwrote settings.");
    }

    public static void MixAndLimit()
    {
        using var stereo = Source(48000, 2, 256, channel => channel == 0 ? (short)1000 : (short)-1000);
        using var mono = Source(48000, 1, 256, _ => 2000);
        var mixer = new PcmAudioMixer([stereo, mono]);
        var bytes = new byte[256 * 4];
        if (mixer.Read(bytes, 0, bytes.Length) != bytes.Length) throw new InvalidOperationException("The mix lost complete input frames.");
        for (var frame = 0; frame < 256; frame++)
        {
            var left = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(frame * 4, 2));
            var right = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(frame * 4 + 2, 2));
            if (Math.Abs(left - 3000) > 2 || Math.Abs(right - 1000) > 2)
                throw new InvalidOperationException("Mono microphone audio was not added to both system-audio channels.");
        }
        foreach (var amplitude in new short[] { 30000, -30000 })
        {
            using var first = Source(48000, 2, 32, _ => amplitude);
            using var second = Source(48000, 1, 32, _ => amplitude);
            var limited = new PcmAudioMixer([first, second]);
            var samples = new byte[128];
            if (limited.Read(samples, 0, samples.Length) != samples.Length) throw new InvalidOperationException("The limiter lost frames.");
            for (var index = 0; index < samples.Length; index += 2)
            {
                var value = BinaryPrimitives.ReadInt16LittleEndian(samples.AsSpan(index, 2));
                if (Math.Sign(value) != Math.Sign(amplitude) || Math.Abs((int)value) < 32760)
                    throw new InvalidOperationException("The audio mix overflowed instead of saturating at PCM limits.");
            }
        }
    }

    public static void Resampling()
    {
        foreach (var rate in new[] { 8000, 16000, 44100, 48000, 96000 })
        {
            using var input = Source(rate, 1, rate, _ => 6000);
            var mixer = new PcmAudioMixer([input]);
            var bytes = new byte[4096];
            var total = 0;
            var signal = 0;
            int read;
            while ((read = mixer.Read(bytes, 0, bytes.Length)) != 0)
            {
                total += read / 4;
                for (var frame = 0; frame < read / 4; frame++)
                    if (Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(frame * 4, 2))) > 5000) signal++;
                if (total > 49000) throw new InvalidOperationException("Resampling did not terminate at the input end.");
            }
            if (Math.Abs(total - 48000) > 128 || signal < 47000)
                throw new InvalidOperationException($"{rate} Hz microphone resampling lost audio or changed its duration: {total} frames.");
        }
    }

    public static void Preferences()
    {
        using var fixture = new Fixture();
        using var messages = new StringWriter();
        var log = new JsonLog(messages);
        var path = Path.Combine(fixture.Root, "settings.json");
        if (!RecorderPreferences.LoadMicrophone(path, log)) throw new InvalidOperationException("The requested microphone feature did not default on.");
        File.WriteAllText(path, "{\"frameRate\":30}");
        if (!RecorderPreferences.LoadMicrophone(path, log)) throw new InvalidOperationException("Existing frame-rate preferences prevented microphone startup.");
        RecorderPreferences.Save(path, 30, captureMicrophone: false);
        RecorderPreferences.Save(path, 144);
        if (RecorderPreferences.LoadMicrophone(path, log)) throw new InvalidOperationException("Changing FPS reset the user's microphone-off choice.");
        RecorderPreferences.Save(path, 47, captureMicrophone: true);
        if (!RecorderPreferences.LoadMicrophone(path, log) || RecorderPreferences.LoadFrameRate(path, log) != 47)
            throw new InvalidOperationException("Recording settings did not persist together.");
        foreach (var invalid in new[] { "{", "[]", "null", "{\"captureMicrophone\":1}", new string(' ', 4097) })
        {
            File.WriteAllText(path, invalid);
            if (RecorderPreferences.LoadMicrophone(path, log) || File.ReadAllText(path) != invalid)
                throw new InvalidOperationException("Corrupt preferences enabled microphone recording or rewrote settings.");
        }
    }

    private static RawSourceWaveStream Source(int rate, int channels, int frames, Func<int, short> sample)
    {
        var bytes = new byte[frames * channels * 2];
        for (var frame = 0; frame < frames; frame++)
        for (var channel = 0; channel < channels; channel++)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan((frame * channels + channel) * 2, 2), sample(channel));
        return new RawSourceWaveStream(new MemoryStream(bytes), new WaveFormat(rate, 16, channels));
    }
}
