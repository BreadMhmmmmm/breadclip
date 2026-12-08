namespace InstantReplay.Poc.Encoding;

internal sealed record ZoomSection(double Start, double End, double Zoom = 1.6, double X = .5, double Y = .5,
    bool SmoothIn = true, bool SmoothOut = true);
internal enum VideoFilter { Original, Mono, Cinema, Vivid, SoftFilm, Noir, Golden, Frost, Neon }
internal sealed record FilterSection(double Start, double End, VideoFilter Filter, double Strength = .7);

// One colour transform shared by preview, thumbnail swatches and exported NV12.
// Y is normalized video luma; U/V are signed chroma, not UI colours.
internal readonly record struct FilterColour(double Contrast, double Brightness, double Saturation, double U, double V)
{
    internal static FilterColour For(VideoFilter filter, double strength = 1)
    {
        var target = filter switch
        {
            VideoFilter.Mono => new FilterColour(1,0,0,0,0),
            VideoFilter.Cinema => new FilterColour(1.12,-.02,.78,.012,.018),
            VideoFilter.Vivid => new FilterColour(1.10,0,1.35,0,0),
            VideoFilter.SoftFilm => new FilterColour(.84,.035,.80,-.014,.018),
            VideoFilter.Noir => new FilterColour(1.42,-.025,0,0,0),
            VideoFilter.Golden => new FilterColour(1.04,.018,1.08,-.025,.032),
            VideoFilter.Frost => new FilterColour(1.08,.005,.9,.035,-.025),
            VideoFilter.Neon => new FilterColour(1.2,-.018,1.55,.025,.045),
            _ => new FilterColour(1,0,1,0,0)
        };
        return new(1+(target.Contrast-1)*strength,target.Brightness*strength,1+(target.Saturation-1)*strength,target.U*strength,target.V*strength);
    }
}

internal sealed partial record VideoEdit
{
    // One frame at 240 FPS, the fastest clip.
    internal const double ShortestEffect=.004;
    internal bool DynamicFraming => Zooms is { Count: > 0 } || ZoomRanges is { Count: > 0 };
    internal FilterSection? FilterAt(double source) => Filters?.FirstOrDefault(r=>source>=r.Start&&source<r.End);
    private void ValidateEffects(TimeSpan duration, int width, int height)
    {
        if (ZoomRanges?.Count>128 || Filters?.Count>128) throw new ArgumentException("Use at most 128 regions per effect track.");
        static void Range(double start,double end,double last,double duration)
        {
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<last||end>duration+.001||end-start<ShortestEffect-1e-7)
                throw new ArgumentException("Effect ranges must not overlap and must be at least one frame long, inside the video.");
        }
        double previous=0;
        foreach(var region in ZoomRanges??[])
        {
            if(region is null)throw new ArgumentException("Missing zoom region.");
            Range(region.Start,region.End,previous,duration.TotalSeconds);
            if(!double.IsFinite(region.Zoom)||region.Zoom is <1 or >4||!double.IsFinite(region.X)||!double.IsFinite(region.Y)||region.X is <0 or >1||region.Y is <0 or >1)
                throw new ArgumentException("Zoom must be 100–400%, with focus inside the video.");
            Resolve(new ZoomKeyframe(0,region.Zoom,region.X,region.Y)).Pixels(width,height); previous=region.End;
        }
        previous=0;
        foreach(var region in Filters??[])
        {
            if(region is null)throw new ArgumentException("Missing filter region.");
            Range(region.Start,region.End,previous,duration.TotalSeconds);
            if(!Enum.IsDefined(region.Filter)||!double.IsFinite(region.Strength)||region.Strength is <0 or >1)
                throw new ArgumentException("Choose a filter and strength from 0–100%.");
            previous=region.End;
        }
    }
}
