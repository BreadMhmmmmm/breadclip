using System.Buffers.Binary;

namespace InstantReplay.Poc.Audio;

internal sealed record AudioProcessing(bool DuckGame = false, double DuckLevel = .3, bool Limiter = false)
{
    internal void Validate()
    { if (!double.IsFinite(DuckLevel) || DuckLevel is < .05 or > 1) throw new ArgumentOutOfRangeException(nameof(DuckLevel)); }
}

// Stateful, stereo-linked ducking and limiting. Used only by clip preview/export.
internal sealed class ClipAudioProcessor
{
    private double _voice, _duck = 1, _limit = 1;
    internal void Reset() { _voice = 0; _duck = _limit = 1; }
    internal byte[] Mix(IReadOnlyList<byte[]> sources, double[] gains, IReadOnlyList<ClipAudioTrack> tracks, double master, AudioProcessing options)
    {
        var frames = sources[0].Length / 4; var result = new byte[frames * 4];
        var voice = tracks.Select((track, index) => (track, index)).Where(x => x.track.Name is "Microphone" or "Discord").Select(x => x.index).ToArray();
        var game = tracks.Select((track, index) => (track, index)).Where(x => x.track.Name is "Gameplay / apps" or "Gameplay / other apps" or "Gameplay" or "System audio").Select(x => x.index).ToHashSet();
        for (var frame = 0; frame < frames; frame++)
        {
            double activity = 0;
            foreach (var source in voice)
                for (var channel = 0; channel < 2; channel++) activity = Math.Max(activity, Math.Abs(BinaryPrimitives.ReadInt16LittleEndian(sources[source].AsSpan(frame * 4 + channel * 2, 2)) / 32768d * gains[source]));
            _voice += (activity - _voice) * (activity > _voice ? .02 : .00015);
            var wanted = options.DuckGame && _voice > .018 ? options.DuckLevel : 1;
            _duck += (wanted - _duck) * (wanted < _duck ? .003 : .0001);
            double left = 0, right = 0;
            for (var source = 0; source < sources.Count; source++)
            {
                var gain = gains[source] * master * (options.DuckGame && game.Contains(source) ? _duck : 1);
                left += BinaryPrimitives.ReadInt16LittleEndian(sources[source].AsSpan(frame * 4, 2)) * gain;
                right += BinaryPrimitives.ReadInt16LittleEndian(sources[source].AsSpan(frame * 4 + 2, 2)) * gain;
            }
            var peak = Math.Max(Math.Abs(left), Math.Abs(right)); var limit = peak > 31128 ? 31128 / peak : 1;
            _limit = limit < _limit ? limit : Math.Min(limit, _limit + .0001);
            var final = options.Limiter ? _limit : 1;
            BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(frame * 4, 2), (short)Math.Clamp(Math.Round(left * final), short.MinValue, short.MaxValue));
            BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(frame * 4 + 2, 2), (short)Math.Clamp(Math.Round(right * final), short.MinValue, short.MaxValue));
        }
        return result;
    }
}
