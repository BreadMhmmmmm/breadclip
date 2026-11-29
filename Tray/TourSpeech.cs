using System.Media;

namespace InstantReplay.Tray;

// Original, wordless chatter. A single clock drives the mouth and the syllables.
internal sealed class TourSpeech(Action<int> setMouth) : IDisposable
{
    private const int Rate = 22050, SyllableMs = 104, Syllables = 12;
    private static readonly Lazy<byte[]>[] Voices =
        Enumerable.Range(0, 4).Select(voice => new Lazy<byte[]>(() => BuildVoice(voice))).ToArray();
    private readonly UiMotion _motion = new();
    private MemoryStream? _stream;
    private SoundPlayer? _player;
    private int _mouth;

    internal void Speak(int variant)
    {
        Stop();
        try
        {
            _stream = new MemoryStream(Voices[variant % Voices.Length].Value, writable: false);
            _player = new SoundPlayer(_stream);
            _player.Play();
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or System.ComponentModel.Win32Exception) { }
        _motion.Start(SyllableMs * Syllables, t =>
        {
            var beat = t * Syllables;
            var fraction = beat - Math.Floor(beat);
            Set(t >= 1 || fraction >= .72 ? 0 : fraction < .26 ? 2 : 1);
        }, () => Set(0), easing: t => t);
    }

    private void Set(int mouth)
    {
        if (_mouth == mouth) return;
        _mouth = mouth;
        setMouth(mouth);
    }

    internal void Stop()
    {
        _motion.Stop();
        _player?.Stop();
        _player?.Dispose();
        _stream?.Dispose();
        _player = null;
        _stream = null;
        Set(0);
    }

    private static byte[] BuildVoice(int variant)
    {
        var perSyllable = Rate * SyllableMs / 1000;
        var bytes = perSyllable * Syllables * sizeof(short);
        using var stream = new MemoryStream(44 + bytes);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8); writer.Write(36 + bytes); writer.Write("WAVEfmt "u8); writer.Write(16);
        writer.Write((short)1); writer.Write((short)1); writer.Write(Rate); writer.Write(Rate * 2);
        writer.Write((short)2); writer.Write((short)16); writer.Write("data"u8); writer.Write(bytes);
        var random = new Random(61 + variant);
        for (var syllable = 0; syllable < Syllables; syllable++)
        {
            var pitch = 310 + variant * 29 + random.Next(20, 142) - syllable * 11;
            var vowel = random.Next(2, 6);
            var phase = 0d;
            for (var i = 0; i < perSyllable; i++)
            {
                var time = i / (double)perSyllable;
                phase += Math.Tau * (pitch + 32 * (1 - time)) / Rate;
                var envelope = Math.Min(1, time * 17) * Math.Clamp((.74 - time) * 6, 0, 1);
                var sample = Math.Sin(phase) * .60 + Math.Sin(phase * 2) * .20 + Math.Sin(phase * vowel) * .16;
                writer.Write((short)(sample * envelope * 2450));
            }
        }
        return stream.ToArray();
    }

    public void Dispose() { Stop(); _motion.Dispose(); }
}
