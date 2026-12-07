using InstantReplay.Poc.Audio;
using Vortice;

namespace InstantReplay.Poc.Encoding;

internal sealed record VideoCrop(double Left = 0, double Top = 0, double Right = 1, double Bottom = 1)
{
    internal RawRect Pixels(int width, int height)
    {
        if (new[] { Left, Top, Right, Bottom }.Any(value => !double.IsFinite(value) || value < 0 || value > 1) ||
            Right <= Left || Bottom <= Top) throw new ArgumentException("Choose a crop rectangle inside the video.");
        var x = (int)(Left * width) & ~1; var y = (int)(Top * height) & ~1;
        var right = (int)(Right * width) & ~1; var bottom = (int)(Bottom * height) & ~1;
        if (right - x < 16 || bottom - y < 16) throw new ArgumentException("The crop must be at least 16 × 16 pixels.");
        return new RawRect(x, y, right, bottom);
    }
}

internal sealed partial record VideoEdit(TimeSpan Start, TimeSpan End, VideoCrop Crop, double Volume = 1,
    IReadOnlyDictionary<int, double>? TrackGains = null, IReadOnlyList<ZoomKeyframe>? Zooms = null,
    IReadOnlyList<SpeedSection>? Speeds = null, AudioProcessing? Processing = null,
    IReadOnlyList<ZoomSection>? ZoomRanges = null, IReadOnlyList<FilterSection>? Filters = null,IReadOnlyList<SoundEffectClip>? SoundEffects=null,
    // What someone wrote or hid is never written to the log.
    [property: System.Text.Json.Serialization.JsonIgnore] IReadOnlyList<TextSection>? Texts = null, [property: System.Text.Json.Serialization.JsonIgnore] IReadOnlyList<BlurSection>? Blurs = null,
    [property: System.Text.Json.Serialization.JsonIgnore] Func<TextSection, int, int, TextPicture?>? DrawText = null)
{
    internal void Validate(TimeSpan duration, int width, int height)
    {
        if (Start < TimeSpan.Zero || End > duration + TimeSpan.FromMilliseconds(1) || End - Start < TimeSpan.FromMilliseconds(100))
            throw new ArgumentException("Choose an end after the start, within the clip (at least 0.1 seconds).");
        if(SoundEffects?.Count>64)throw new ArgumentException("Keep up to 64 sound effects per clip.");
        foreach(var sound in SoundEffects??[])sound.Validate(duration.TotalSeconds);
        Crop.Pixels(width, height);
        ValidateTiming(duration, width, height);
        ValidateEffects(duration, width, height);
        ValidateOverlays(duration);
        AudioMixSettings.ValidateGain(Volume);
        if (TrackGains is not null)
        foreach (var (stream, gain) in TrackGains)
        {
            if (stream is < 0 or >= 64) throw new ArgumentOutOfRangeException(nameof(TrackGains));
            AudioMixSettings.ValidateGain(gain);
        }
    }
}
