namespace InstantReplay.Poc.Encoding;

internal sealed record ZoomKeyframe(double Seconds, double Zoom, double X = .5, double Y = .5);
internal sealed record SpeedSection(double Start, double End, double Rate);

internal sealed partial record VideoEdit
{
    internal double OutputSeconds => OutputAt(End.TotalSeconds);

    internal double SpeedAt(double source) => Speeds?.FirstOrDefault(range => source >= range.Start && source < range.End)?.Rate ?? 1;
    internal double OutputAt(double source)
    {
        source = Math.Clamp(source, Start.TotalSeconds, End.TotalSeconds);
        var at = Start.TotalSeconds; var output = 0d;
        foreach (var range in Speeds ?? [])
        {
            if (range.End <= at || range.Start >= source) continue;
            var begin = Math.Max(at, range.Start); output += begin - at;
            var end = Math.Min(source, range.End); output += (end - begin) / range.Rate; at = end;
        }
        return output + source - at;
    }
    internal double SourceAt(double output)
    {
        output = Math.Clamp(output, 0, OutputSeconds); var at = Start.TotalSeconds;
        foreach (var range in Speeds ?? [])
        {
            if (range.End <= at || range.Start >= End.TotalSeconds) continue;
            var begin = Math.Max(at, range.Start); var normal = begin - at;
            if (output <= normal) return at + output;
            output -= normal;
            var end = Math.Min(End.TotalSeconds, range.End); var slow = (end - begin) / range.Rate;
            if (output <= slow) return begin + output * range.Rate;
            output -= slow; at = end;
        }
        return Math.Min(End.TotalSeconds, at + output);
    }
    internal VideoCrop CropAt(double source)
    {
        if (ZoomRanges is { Count: > 0 })
        {
            var region=ZoomRanges.FirstOrDefault(r=>source>=r.Start&&source<r.End);
            if(region is null)return Crop;
            var ramp=Math.Min(.3,(region.End-region.Start)/2);
            var weight=Math.Min(region.SmoothIn?Math.Clamp((source-region.Start)/ramp,0,1):1,
                region.SmoothOut?Math.Clamp((region.End-source)/ramp,0,1):1);
            weight=.5-.5*Math.Cos(Math.PI*weight);
            return Resolve(new ZoomKeyframe(source,1+(region.Zoom-1)*weight,region.X,region.Y));
        }
        if (Zooms is not { Count: > 0 }) return Crop;
        var right = 0; while (right < Zooms.Count && Zooms[right].Seconds < source) right++;
        if (right == 0) return Resolve(Zooms[0]);
        if (right == Zooms.Count) return Resolve(Zooms[^1]);
        var a = Zooms[right - 1]; var b = Zooms[right];
        var blend = .5 - .5 * Math.Cos(Math.PI * Math.Clamp((source - a.Seconds) / (b.Seconds - a.Seconds), 0, 1));
        var first = Resolve(a); var last = Resolve(b);
        double Mix(double x, double y) => Math.Clamp(x + (y - x) * blend, Math.Min(x, y), Math.Max(x, y));
        return new(Mix(first.Left, last.Left), Mix(first.Top, last.Top), Mix(first.Right, last.Right), Mix(first.Bottom, last.Bottom));
    }
    private VideoCrop Resolve(ZoomKeyframe key)
    {
        if (key.Zoom == 1) return Crop;
        var w = (Crop.Right - Crop.Left) / key.Zoom; var h = (Crop.Bottom - Crop.Top) / key.Zoom;
        var x = Math.Clamp(Crop.Left + (Crop.Right - Crop.Left) * key.X - w / 2, Crop.Left, Crop.Right - w);
        var y = Math.Clamp(Crop.Top + (Crop.Bottom - Crop.Top) * key.Y - h / 2, Crop.Top, Crop.Bottom - h);
        return new(x, y, Math.Min(Crop.Right, x + w), Math.Min(Crop.Bottom, y + h));
    }
    private void ValidateTiming(TimeSpan duration, int width, int height)
    {
        if (Zooms?.Count > 256 || Speeds?.Count > 128) throw new ArgumentException("Use at most 256 zoom keyframes and 128 speed sections.");
        double last = -1;
        foreach (var key in Zooms ?? [])
        {
            if (key is null || !double.IsFinite(key.Seconds) || key.Seconds < 0 || key.Seconds > duration.TotalSeconds + .001 || key.Seconds <= last ||
                !double.IsFinite(key.Zoom) || key.Zoom is < 1 or > 4 || !double.IsFinite(key.X) || !double.IsFinite(key.Y) || key.X is < 0 or > 1 || key.Y is < 0 or > 1)
                throw new ArgumentException("Zoom keyframes must have unique ordered times, 100–400% zoom and positions inside the frame.");
            Resolve(key).Pixels(width, height); last = key.Seconds;
        }
        last = 0;
        foreach (var range in Speeds ?? [])
        {
            if (range is null || !double.IsFinite(range.Start) || !double.IsFinite(range.End) || !double.IsFinite(range.Rate) || range.Start < last || range.End > duration.TotalSeconds + .001 ||
                range.End - range.Start < ShortestEffect - 1e-7 || range.Rate is < .25 or > 2)
                throw new ArgumentException("Speed sections must not overlap, must lie inside the clip and use 0.25–2× speed.");
            last = range.End;
        }
        Processing?.Validate();
    }
}
