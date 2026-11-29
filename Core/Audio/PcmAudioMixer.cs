using System.Buffers.Binary;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace InstantReplay.Poc.Audio;

// Only used while exporting a replay. Capture keeps each endpoint's native PCM.
internal sealed class PcmAudioMixer : IWaveProvider
{
    private readonly MixingSampleProvider _mix;
    private float[] _samples = new float[2048];
    public WaveFormat WaveFormat { get; } = new(48000, 16, 2);

    public PcmAudioMixer(IEnumerable<IWaveProvider> inputs) : this(inputs.Select(input => (input, 1.0))) { }

    public PcmAudioMixer(IEnumerable<(IWaveProvider Input, double Gain)> inputs)
    {
        var providers = inputs.Select(input =>
        {
            var gain = AudioMixSettings.ValidateGain(input.Gain);
            ISampleProvider source = new Pcm16BitToSampleProvider(input.Input);
            if (source.WaveFormat.Channels == 1) source = new MonoToStereoSampleProvider(source);
            if (source.WaveFormat.Channels != 2) throw new NotSupportedException("Audio mixing requires mono or stereo input.");
            if (source.WaveFormat.SampleRate != 48000) source = new WdlResamplingSampleProvider(source, 48000);
            if (gain != 1) source = new VolumeSampleProvider(source) { Volume = (float)gain };
            return source;
        }).ToArray();
        if (providers.Length == 0) throw new ArgumentException("At least one audio input is required.", nameof(inputs));
        _mix = new MixingSampleProvider(providers);
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (offset < 0 || count < 0 || offset > buffer.Length - count || count % WaveFormat.BlockAlign != 0)
            throw new ArgumentOutOfRangeException(nameof(count), "Read whole stereo PCM frames within the output buffer.");
        var samples = count / sizeof(short);
        if (_samples.Length < samples) _samples = new float[samples];
        var read = _mix.Read(_samples, 0, samples);
        for (var index = 0; index < read; index++)
        {
            var value = _samples[index];
            if (float.IsNaN(value)) value = 0;
            var pcm = (short)Math.Clamp((int)Math.Round(Math.Clamp(value, -1f, 1f) * 32767), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan(offset + index * sizeof(short), sizeof(short)), pcm);
        }
        return read * sizeof(short);
    }
}
