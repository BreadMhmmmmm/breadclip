using System.Buffers.Binary;
using InstantReplay.Poc.Encoding;
using NAudio.Wave;

namespace InstantReplay.Poc.Audio;

// Streaming, bounded WSOLA time stretch. All source lanes share the same
// alignment so retained tracks stay synchronized. No model or background worker.
internal sealed class EditedClipAudio : IWaveProvider, IDisposable
{
    private const int Hop = 480, Search = 240;
    private readonly DecodedClipAudio _source;
    private readonly List<(long Start, DecodedClipAudio.Packet Packet)> _chunks = [];
    private IReadOnlyList<SpeedSection> _speeds = [];
    private VideoEdit _edit = new(TimeSpan.Zero, TimeSpan.FromSeconds(1), new());
    private long _output, _decoded, _frames;
    internal IReadOnlyList<SoundEffectClip> SoundEffects {get;set;}=[];
    private byte[][]? _tail;
    private byte[][]? _pending;
    private int _pendingAt;
    private int SoundStream=>Enumerable.Range(0,64).Last(index=>_source.Tracks.All(track=>track.Stream!=index));
    internal IReadOnlyList<ClipAudioTrack> Tracks => SoundEffects.Count==0?_source.Tracks:_source.Tracks.Append(new ClipAudioTrack(SoundStream,"Sound effects",1)).ToArray();
    internal TimeSpan Duration => _source.Duration;
    internal TimeSpan Position => TimeSpan.FromSeconds(_edit.SourceAt(_output / 48000d));
    internal double MasterGain { get => _source.MasterGain; set => _source.MasterGain = value; }
    internal AudioProcessing Processing { get => _source.Processing; set { value.Validate(); _source.Processing = value; } }
    internal IReadOnlyList<SpeedSection> Speeds { get => _speeds; set => _speeds = value; }
    public WaveFormat WaveFormat => _source.WaveFormat;
    internal EditedClipAudio(string path) { _source = new(path); Seek(TimeSpan.Zero); }
    internal void SetGain(int stream, double gain) {if(stream!=SoundStream||SoundEffects.Count==0)_source.SetGain(stream,gain);}
    private bool HasActiveSpeed => _speeds.Any(s => s.Start < _edit.End.TotalSeconds && s.End > _edit.Start.TotalSeconds && s.Rate != 1);
    internal void Seek(TimeSpan begin, TimeSpan? end = null)
    {
        var clampedEnd = end is { } stop && stop > Duration ? Duration : end ?? Duration;
        _source.Seek(begin, clampedEnd); _edit = new(begin, clampedEnd, new(), Speeds: _speeds);
        _output = _decoded = 0; _frames = HasActiveSpeed ? (long)Math.Round(_edit.OutputSeconds * 48000) : _source.RemainingFrames;
        _chunks.Clear(); _tail = _pending = null; _pendingAt = 0;
    }
    internal DecodedClipAudio.Packet? ReadPacket(int maximumFrames = 1024, CancellationToken token = default)
    {
        if (maximumFrames is < 1 or > 16384) throw new ArgumentOutOfRangeException(nameof(maximumFrames));
        token.ThrowIfCancellationRequested();
        var count = (int)Math.Min(maximumFrames, _frames - _output); if (count <= 0 || Tracks.Count == 0&&SoundEffects.Count==0) return null;
        var time = _output * TimeSpan.TicksPerSecond / 48000;
        if (!HasActiveSpeed)
        {
            var packet = _source.ReadPacket(count, token) ?? new DecodedClipAudio.Packet(
                time, count * TimeSpan.TicksPerSecond / 48000, new byte[count * 4],
                _source.Tracks.Select(_ => new byte[count * 4]).ToArray());
            packet=MixSounds(packet,_output);
            _output += packet.Mixed.Length / 4;
            return packet with { Time = time };
        }
        var output = Enumerable.Range(0, _source.Tracks.Count + 1).Select(_ => new byte[count * 4]).ToArray(); var written = 0;
        while (written < count)
        {
            if (_pending is null || _pendingAt == Hop) { _pending = Grain(token); _pendingAt = 0; }
            var take = Math.Min(count - written, Hop - _pendingAt);
            for (var stream = 0; stream < output.Length; stream++) System.Buffer.BlockCopy(_pending[stream], _pendingAt * 4, output[stream], written * 4, take * 4);
            _pendingAt += take; written += take; _output += take;
        }
        return MixSounds(new(time, _output * TimeSpan.TicksPerSecond / 48000 - time, output[0], output.Skip(1).ToArray()),_output-count);
    }
    private DecodedClipAudio.Packet MixSounds(DecodedClipAudio.Packet packet,long frame)
    {
        var sounds=SoundEffects;if(sounds.Count==0)return packet;
        var effect=new byte[packet.Mixed.Length];SoundEffectMix.Apply(effect,frame,_edit,sounds,1);
        for(var at=0;at<effect.Length;at+=2)
        {
            var sample=BinaryPrimitives.ReadInt16LittleEndian(packet.Mixed.AsSpan(at,2))+BinaryPrimitives.ReadInt16LittleEndian(effect.AsSpan(at,2))*MasterGain;
            BinaryPrimitives.WriteInt16LittleEndian(packet.Mixed.AsSpan(at,2),(short)Math.Clamp(Math.Round(sample),short.MinValue,short.MaxValue));
        }
        return packet with{Sources=packet.Sources.Append(effect).ToArray()};
    }
    private byte[][] Grain(CancellationToken token)
    {
        var wanted = (long)Math.Round((_edit.SourceAt(_output / 48000d) - _edit.Start.TotalSeconds) * 48000);
        var minimum = Math.Max(0, wanted - Search); var maximum = wanted + Search;
        Ensure(maximum + Hop * 2, token);
        var best = wanted; var score = double.NegativeInfinity;
        if (_tail is not null)
        {
            // Sparse normalized correlation, centred first to keep silence stable.
            foreach (var offset in Enumerable.Range(-Search / 4, Search / 2 + 1).OrderBy(Math.Abs))
            {
                var candidate = wanted + offset * 4; if (candidate < minimum || candidate > maximum) continue;
                double dot = 0, first = 0, second = 0;
                for (var frame = 0; frame < Hop; frame += 8)
                {
                    var a = BinaryPrimitives.ReadInt16LittleEndian(_tail[0].AsSpan(frame * 4, 2)); var b = Sample(candidate + frame, 0, 0);
                    dot += a * (double)b; first += a * (double)a; second += b * (double)b;
                }
                var current = dot / Math.Sqrt(Math.Max(1, first * second));
                if (current > score) { score = current; best = candidate; }
            }
        }
        var result = Enumerable.Range(0, _source.Tracks.Count + 1).Select(_ => new byte[Hop * 4]).ToArray();
        var tail = Enumerable.Range(0, _source.Tracks.Count + 1).Select(_ => new byte[Hop * 4]).ToArray();
        for (var stream = 0; stream < result.Length; stream++)
            for (var frame = 0; frame < Hop; frame++)
                for (var channel = 0; channel < 2; channel++)
                {
                    var current = Sample(best + frame, stream, channel); var at = frame * 4 + channel * 2;
                    var blend = .5 - .5 * Math.Cos(Math.PI * frame / Hop);
                    var sample = _tail is null ? current : (short)Math.Clamp(Math.Round(BinaryPrimitives.ReadInt16LittleEndian(_tail[stream].AsSpan(at, 2)) * (1 - blend) + current * blend), short.MinValue, short.MaxValue);
                    BinaryPrimitives.WriteInt16LittleEndian(result[stream].AsSpan(at, 2), sample);
                    BinaryPrimitives.WriteInt16LittleEndian(tail[stream].AsSpan(at, 2), Sample(best + Hop + frame, stream, channel));
                }
        _tail = tail;
        _chunks.RemoveAll(chunk => chunk.Start + chunk.Packet.Mixed.Length / 4 < minimum - Hop * 2);
        return result;
    }
    private void Ensure(long end, CancellationToken token)
    {
        while (_decoded < end)
        {
            var packet = _source.ReadPacket(token: token); if (packet is null) break;
            _chunks.Add((_decoded, packet)); _decoded += packet.Mixed.Length / 4;
        }
    }
    private short Sample(long frame, int stream, int channel)
    {
        foreach (var chunk in _chunks)
        {
            var offset = frame - chunk.Start; if (offset < 0 || offset >= chunk.Packet.Mixed.Length / 4) continue;
            var bytes = stream == 0 ? chunk.Packet.Mixed : chunk.Packet.Sources[stream - 1];
            return BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan((int)offset * 4 + channel * 2, 2));
        }
        return 0;
    }
    public int Read(byte[] buffer, int offset, int count)
    {
        if (offset < 0 || count < 0 || offset > buffer.Length - count || count % 4 != 0) throw new ArgumentOutOfRangeException(nameof(count));
        var written = 0;
        while (written < count) { var packet = ReadPacket(Math.Min(1024, (count - written) / 4)); if (packet is null) break; packet.Mixed.CopyTo(buffer, offset + written); written += packet.Mixed.Length; }
        return written;
    }
    public void Dispose() => _source.Dispose();
}
