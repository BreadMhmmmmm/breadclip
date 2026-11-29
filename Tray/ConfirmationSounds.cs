using System.Media;
using System.Security.Cryptography;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace InstantReplay.Tray;

internal sealed record ImportedCue(string File, string Label);

// Imported audio is copied as bounded PCM WAV. Playback never follows an arbitrary
// path from settings, decodes media on the UI thread, or retains the source file.
internal sealed class ConfirmationSounds(string appDirectory) : IDisposable
{
    internal const int Rate = 48000, Channels = 2, MaximumSeconds = 8;
    private readonly string _directory = Path.Combine(appDirectory, "Sounds");
    private SoundPlayer? _player;
    private MemoryStream? _stream;
    internal static string Label(SaveCue cue) => cue switch { SaveCue.SoftChime => "Soft chime", SaveCue.Pop => "Pop", SaveCue.Arcade => "Arcade", SaveCue.Custom => "Custom audio", SaveCue.Coin => "Coin pickup", SaveCue.LevelUp => "Level up", SaveCue.Achievement => "Achievement", SaveCue.Digital => "Digital ping", SaveCue.Click => "Soft click", SaveCue.Victory => "Victory", _ => "Windows notification" };
    internal Task<ImportedCue> ImportAsync(string source, CancellationToken token) => Task.Run(() =>
    {
        source = Path.GetFullPath(source);
        if (!new[] { ".wav", ".mp3", ".m4a" }.Contains(Path.GetExtension(source), StringComparer.OrdinalIgnoreCase)) throw new IOException("Choose a WAV, MP3 or M4A sound.");
        var info = new FileInfo(source);
        if (info.Length is <= 0 or > 20_000_000) throw new IOException("Choose a non-empty sound smaller than 20 MB.");
        using var reader = new MediaFoundationReader(source);
        if (reader.TotalTime.TotalSeconds > MaximumSeconds + .02 || reader.WaveFormat.Channels is < 1 or > 2 || reader.WaveFormat.SampleRate is < 8000 or > 192000)
            throw new IOException("Choose a mono or stereo sound no longer than 8 seconds.");
        ISampleProvider samples = reader.ToSampleProvider();
        if (samples.WaveFormat.Channels == 1) samples = new MonoToStereoSampleProvider(samples);
        if (samples.WaveFormat.SampleRate != Rate) samples = new WdlResamplingSampleProvider(samples, Rate);
        var values = new float[Rate * Channels * MaximumSeconds + Channels]; var count = 0;
        while (count < values.Length)
        {
            token.ThrowIfCancellationRequested(); var read = samples.Read(values, count, Math.Min(8192, values.Length - count));
            if (read == 0) break; count += read;
        }
        if (count == 0 || count > Rate * Channels * MaximumSeconds) throw new IOException("Choose a non-empty sound no longer than 8 seconds.");
        var peak = values.Take(count).Where(float.IsFinite).Select(Math.Abs).DefaultIfEmpty(0).Max();
        var gain = peak > .95f ? .95f / peak : 1;
        var bytes = Encode(values.AsSpan(0, count), gain); token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(_directory);
        if ((File.GetAttributes(_directory) & FileAttributes.ReparsePoint) != 0) throw new IOException("The managed sounds folder cannot be a link.");
        var name = "Custom-" + Convert.ToHexString(SHA256.HashData(bytes)) + ".wav";
        var target = Path.Combine(_directory, name); var temporary = target + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes); token.ThrowIfCancellationRequested();
            File.Move(temporary, target, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        var label = Path.GetFileNameWithoutExtension(source); if (label.Length > 128) label = label[..128];
        return new ImportedCue(name, label);
    }, token);

    internal bool CustomAvailable(AppearancePreferences preferences) => preferences.SaveSoundFile is { } name && File.Exists(Path.Combine(_directory, name));
    internal byte[] Audio(AppearancePreferences preferences)
    {
        preferences.Validate();
        if (preferences.SaveSoundCue != SaveCue.Custom) return BuiltIn(preferences.SaveSoundCue, preferences.SaveSoundVolume / 100f);
        var path = Path.Combine(_directory, preferences.SaveSoundFile!);
        if ((File.GetAttributes(_directory) & FileAttributes.ReparsePoint) != 0 || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || new FileInfo(path).Length > 2_000_000)
            throw new IOException("The copied sound is unavailable or invalid. Import it again.");
        using var reader = new WaveFileReader(path);
        if (reader.WaveFormat.Encoding != WaveFormatEncoding.Pcm || reader.WaveFormat.BitsPerSample != 16 || reader.WaveFormat.SampleRate != Rate || reader.WaveFormat.Channels != Channels || reader.TotalTime.TotalSeconds > MaximumSeconds + .01 || reader.Length <= 0 || reader.Length > Rate * Channels * MaximumSeconds * 2)
            throw new IOException("The copied sound is invalid. Import it again.");
        var data = new byte[checked((int)reader.Length)]; var count = 0;
        while (count < data.Length) { var read = reader.Read(data, count, data.Length - count); if (read == 0) break; count += read; }
        if (count == 0) throw new IOException("The copied sound is empty.");
        var samples = new float[count / 2]; for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(data, i * 2) / 32768f;
        return Encode(samples, preferences.SaveSoundVolume / 100f);
    }
    internal static byte[] BuiltIn(SaveCue cue, float volume)
    {
        var duration = cue switch { SaveCue.Pop => .16, SaveCue.Click=>.10, SaveCue.Coin=>.26, SaveCue.Arcade=>.36, SaveCue.LevelUp=>.55, SaveCue.Victory=>.7, SaveCue.Achievement=>.65, _=>.5 };
        var values = new float[(int)(Rate * duration) * Channels];
        var phase = 0d;
        for (var frame = 0; frame < values.Length / Channels; frame++)
        {
            var t = frame / (double)Rate; var envelope = Math.Min(1, t / .008) * Math.Pow(Math.Max(0, 1 - t / duration), 2);
            var frequency = cue switch { SaveCue.Pop => 550 + 900 * Math.Exp(-t * 35), SaveCue.Arcade => t < .12 ? 659.25 : t < .24 ? 830.61 : 987.77, SaveCue.Coin=>t<.09?1046.5:1568, SaveCue.LevelUp=>t<.13?523.25:t<.26?659.25:t<.39?783.99:1046.5, SaveCue.Victory=>t<.13?523.25:t<.26?659.25:t<.39?783.99:t<.52?1046.5:1318.5, SaveCue.Achievement=>t<.2?523.25:t<.4?783.99:1046.5, SaveCue.Digital=>t<.1?880:1320, SaveCue.Click=>1800*Math.Exp(-t*28), _ => t < .16 ? 659.25 : 987.77 };
            phase += 2 * Math.PI * frequency / Rate;
            var value = (float)(Math.Sin(phase) * envelope * .24);
            values[frame * 2] = values[frame * 2 + 1] = value;
        }
        return Encode(values, Math.Clamp(volume, 0, 4));
    }
    internal static float Limited(float value) => Math.Abs(value)<=.9f?value:MathF.CopySign(.9f+.1f*MathF.Tanh((Math.Abs(value)-.9f)/.1f),value);
    private static byte[] Encode(ReadOnlySpan<float> values, float gain)
    {
        using var output = new MemoryStream();
        using (var writer = new WaveFileWriter(new NAudio.Utils.IgnoreDisposeStream(output), new WaveFormat(Rate, 16, Channels)))
        {
            var buffer = new byte[values.Length * 2];
            for (var i = 0; i < values.Length; i++)
            { var value = float.IsFinite(values[i]) ? Limited(values[i] * gain) : 0; var sample = (short)Math.Round(value * 32767); buffer[i * 2] = (byte)sample; buffer[i * 2 + 1] = (byte)(sample >> 8); }
            writer.Write(buffer, 0, buffer.Length);
        }
        return output.ToArray();
    }
    internal void Play(AppearancePreferences preferences)
    {
        Stop();
        if (preferences.SaveSoundCue == SaveCue.System) { SystemSounds.Asterisk.Play(); return; }
        _stream = new MemoryStream(Audio(preferences), writable: false); _player = new SoundPlayer(_stream); _player.Load(); _player.Play();
    }
    internal void Stop() { _player?.Stop(); _player?.Dispose(); _player = null; _stream?.Dispose(); _stream = null; }
    public void Dispose() => Stop();
}

