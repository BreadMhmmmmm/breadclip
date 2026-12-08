using System.Buffers.Binary;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Muxing;
using InstantReplay.Poc.Platform;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Vortice.MediaFoundation;

namespace InstantReplay.Poc.Audio;

// Bounded offline/preview PCM decoding. Each source keeps its own timestamps;
// missing coverage becomes silence. Video capture/encoding never uses this reader.
internal sealed class DecodedClipAudio : IWaveProvider, IDisposable
{
    internal sealed record Packet(long Time, long Duration, byte[] Mixed, IReadOnlyList<byte[]> Sources);
    private readonly MediaFoundationRuntime _runtime = new();
    private readonly List<PcmReader> _readers = [];
    private readonly double[] _gains;
    private long _position, _end;
    private double _masterGain = 1;
    private readonly ClipAudioProcessor _processor = new();
    internal AudioProcessing Processing { get; set; } = new();
    internal IReadOnlyList<ClipAudioTrack> Tracks { get; }
    internal TimeSpan Duration { get; }
    internal TimeSpan Position => TimeSpan.FromTicks(_position * TimeSpan.TicksPerSecond / 48000);
    public WaveFormat WaveFormat { get; } = new(48000, 16, 2);
    internal double MasterGain { get => _masterGain; set => _masterGain = AudioMixSettings.ValidateGain(value); }

    internal DecodedClipAudio(string path)
    {
        try
        {
            using var probe = MediaFactory.MFCreateSourceReaderFromURL(path, null);
            Tracks = ClipAudioLayout.Resolve(path, probe);
            _masterGain = ClipAudioLayout.Read(path)?.MasterGain ?? 1;
            Processing = ClipAudioLayout.Read(path)?.Processing ?? new();
            Duration = TimeSpan.FromTicks(checked((long)probe.GetPresentationAttribute<ulong>(SourceReaderIndex.MediaSource,
                new MediaAttributeKey<ulong>(new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a")))));
            _gains = Tracks.Select(track => track.Gain).ToArray();
            foreach (var track in Tracks) _readers.Add(new PcmReader(path, track.Stream));
            _end = Frame(Duration);
        }
        catch { Dispose(); throw; }
    }
    internal long RemainingFrames => Math.Max(0, _end - _position);
    private static long Frame(TimeSpan time) => checked((long)Math.Round(time.TotalSeconds * 48000));
    internal void SetGain(int stream, double gain)
    {
        var index = Tracks.ToList().FindIndex(track => track.Stream == stream);
        if (index < 0) throw new ArgumentException("The selected audio source is not in this clip.", nameof(stream));
        Volatile.Write(ref _gains[index], AudioMixSettings.ValidateGain(gain));
    }
    internal void Seek(TimeSpan position, TimeSpan? end = null)
    {
        if (position < TimeSpan.Zero || position > Duration || end is { } stop && (stop <= position || stop > Duration + TimeSpan.FromMilliseconds(1)))
            throw new ArgumentOutOfRangeException(nameof(position));
        _position = Frame(position); _end = Frame(end is { } limit ? (limit > Duration ? Duration : limit) : Duration);
        _processor.Reset();
        foreach (var reader in _readers) reader.Seek(_position);
    }
    internal Packet? ReadPacket(int maximumFrames = 1024, CancellationToken token = default)
    {
        if (maximumFrames is < 1 or > 16384) throw new ArgumentOutOfRangeException(nameof(maximumFrames));
        token.ThrowIfCancellationRequested();
        var frames = (int)Math.Min(maximumFrames, _end - _position);
        if (frames <= 0 || _readers.Count == 0) return null;
        var sources = _readers.Select(reader => reader.ReadFrames(frames, token)).ToArray();
        var mixed = new byte[frames * 4];
        var gains = _gains.Select(gain => gain).ToArray(); var master = _masterGain;
        if (Processing.DuckGame || Processing.Limiter) mixed = _processor.Mix(sources, gains, Tracks, master, Processing);
        else
        for (var sample = 0; sample < frames * 2; sample++)
        {
            double value = 0;
            for (var source = 0; source < sources.Length; source++)
                value += BinaryPrimitives.ReadInt16LittleEndian(sources[source].AsSpan(sample * 2, 2)) * gains[source];
            BinaryPrimitives.WriteInt16LittleEndian(mixed.AsSpan(sample * 2, 2), (short)Math.Clamp(Math.Round(value * master), short.MinValue, short.MaxValue));
        }
        var time = _position * TimeSpan.TicksPerSecond / 48000;
        _position += frames;
        return new Packet(time, _position * TimeSpan.TicksPerSecond / 48000 - time, mixed, sources);
    }
    public int Read(byte[] buffer, int offset, int count)
    {
        if (offset < 0 || count < 0 || offset > buffer.Length - count || count % 4 != 0) throw new ArgumentOutOfRangeException(nameof(count));
        var written = 0;
        while (written < count)
        {
            var packet = ReadPacket(Math.Min(1024, (count - written) / 4));
            if (packet is null) break;
            packet.Mixed.CopyTo(buffer, offset + written); written += packet.Mixed.Length;
        }
        return written;
    }
    public void Dispose() { foreach (var reader in _readers) reader.Dispose(); _readers.Clear(); _runtime.Dispose(); }

    private sealed class PcmReader : IWaveProvider, IDisposable
    {
        private readonly IMFSourceReader _reader;
        private readonly SourceReaderIndex _stream;
        private byte[]? _pending;
        private long _at;
        private int _offset;
        private bool _ended;
        private IWaveProvider _normalized = null!;
        private long _nativePosition;
        private CancellationToken _token;
        public WaveFormat WaveFormat { get; }
        internal PcmReader(string path, int stream)
        {
            _stream = (SourceReaderIndex)stream;
            _reader = MediaFactory.MFCreateSourceReaderFromURL(path, null);
            try
            {
                _reader.SetStreamSelection(SourceReaderIndex.AllStreams, false);
                _reader.SetStreamSelection(_stream, true);
                using var native = _reader.GetNativeMediaType(_stream, 0);
                var rate = (int)native.GetUInt32(MediaTypeAttributeKeys.AudioSamplesPerSecond);
                var channels = (int)native.GetUInt32(MediaTypeAttributeKeys.AudioNumChannels);
                if (rate is < 8000 or > 192000 || channels is < 1 or > 2) throw new NotSupportedException("Clip mixing supports mono or stereo audio from 8 to 192 kHz.");
                WaveFormat = new WaveFormat(rate, 16, channels);
                using var pcm = Mp4Remuxer.CreatePcmType(new AudioPcmFormat(rate, channels));
                _reader.SetCurrentMediaType(_stream, pcm);
                ResetConverter();
            }
            catch { _reader.Dispose(); throw; }
        }
        internal void Seek(long frame)
        {
            _reader.SetCurrentPosition(frame * TimeSpan.TicksPerSecond / 48000);
            _pending = null; _offset = 0; _ended = false;
            _nativePosition = (long)Math.Round(frame * WaveFormat.SampleRate / 48000.0); ResetConverter();
        }
        private void ResetConverter()
        {
            ISampleProvider provider = new Pcm16BitToSampleProvider(this);
            if (WaveFormat.Channels == 1) provider = new MonoToStereoSampleProvider(provider);
            if (WaveFormat.SampleRate != 48000) provider = new WdlResamplingSampleProvider(provider, 48000);
            _normalized = new SampleToWaveProvider16(provider);
        }
        internal byte[] ReadFrames(int frames, CancellationToken token)
        {
            _token = token; var result = new byte[frames * 4];
            var read = _normalized.Read(result, 0, result.Length);
            if (read < result.Length) Array.Clear(result, read, result.Length - read);
            return result;
        }
        public int Read(byte[] result, int offset, int count)
        {
            var align = WaveFormat.BlockAlign; var rate = WaveFormat.SampleRate;
            if (count % align != 0) throw new InvalidDataException("The resampler requested a partial audio frame.");
            Array.Clear(result, offset, count);
            var at = _nativePosition; var frames = count / align; var written = 0;
            while (written < frames)
            {
                _token.ThrowIfCancellationRequested();
                if (_pending is null)
                {
                    if (_ended) break;
                    using var sample = _reader.ReadSample(_stream, SourceReaderControlFlag.None, out _, out var flags, out _);
                    if ((flags & SourceReaderFlag.Error) != 0) throw new InvalidDataException("Decoding a clip audio source failed.");
                    _ended = (flags & SourceReaderFlag.EndOfStream) != 0;
                    if ((flags & SourceReaderFlag.CurrentMediaTypeChanged) != 0)
                    {
                        using var type = _reader.GetCurrentMediaType(_stream);
                        if (type.GetUInt32(MediaTypeAttributeKeys.AudioSamplesPerSecond) != rate || type.GetUInt32(MediaTypeAttributeKeys.AudioNumChannels) != WaveFormat.Channels ||
                            type.GetUInt32(MediaTypeAttributeKeys.AudioBitsPerSample) != 16 || type.GetGUID(MediaTypeAttributeKeys.Subtype) != AudioFormatGuids.Pcm)
                            throw new NotSupportedException("The clip changes its audio format.");
                    }
                    if (sample is null) continue;
                    using var media = sample.ConvertToContiguousBuffer(); media.Lock(out var pointer, out _, out var length);
                    try
                    {
                        if (length % align != 0 || length > 4 * rate * align) throw new InvalidDataException("Invalid decoded audio packet size.");
                        _pending = new byte[length]; Marshal.Copy(pointer, _pending, 0, length);
                        _at = (long)Math.Round(sample.SampleTime * (double)rate / TimeSpan.TicksPerSecond); _offset = 0;
                    }
                    finally { media.Unlock(); }
                }
                var cursor = at + written;
                var packetAt = _at + _offset / align;
                if (packetAt > cursor) { written += (int)Math.Min(frames - written, packetAt - cursor); continue; }
                if (packetAt < cursor) _offset += (int)Math.Min(_pending.Length - _offset, (cursor - packetAt) * align);
                var copy = Math.Min((frames - written) * align, _pending.Length - _offset);
                _pending.AsSpan(_offset, copy).CopyTo(result.AsSpan(offset + written * align));
                written += copy / align; _offset += copy;
                if (_offset == _pending.Length) _pending = null;
            }
            _nativePosition += frames; return count;
        }
        public void Dispose() => _reader.Dispose();
    }
}
