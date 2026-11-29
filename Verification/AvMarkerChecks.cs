internal static class AvMarkerChecks
{
    public static void Metadata()
    {
        var valid = Enumerable.Range(0, 6).Select(index =>
            new AvMarkerSmoke.Marker(2 + index * 2, 2.001 + index * 2, 2.002 + index * 2)).ToArray();
        AvMarkerInspector.ValidateMarkers(valid);
        Reject(null);
        Reject([]);
        Reject(valid[..5]);
        Reject([.. valid, valid[^1]]);
        foreach (var invalid in new AvMarkerSmoke.Marker?[]
        {
            null, new(double.NaN, 2, 2), new(2, double.PositiveInfinity, 2),
            new(2, 2, double.NaN), new(-1, 2, 2), new(2, 1, 2), new(2, 3, 2)
        })
        {
            var changed = valid.ToArray();
            changed[0] = invalid!;
            Reject(changed);
        }
        var unordered = valid.ToArray();
        unordered[1] = unordered[0];
        Reject(unordered);
    }

    public static void Video()
    {
        var detector = new AvMarkerInspector.OnsetDetector();
        detector.Video(0, false);
        detector.Video(1.02, true);
        detector.Video(1.04, true);
        detector.Video(1.06, true);
        detector.Video(1.4, false);
        detector.Video(3.01, true);
        detector.Video(3.03, true);
        RequireTimes(detector.Onsets, [1.02, 3.01]);
    }

    public static void Audio()
    {
        var detector = new AvMarkerInspector.OnsetDetector();
        // Stereo packets with signal confined to one channel. The second packet
        // continues the same beep; a long silent interval precedes the next one.
        detector.Audio(1, [0, 0, 0, 101, 0, 0, short.MinValue, 0], 2, 1000);
        detector.Audio(1.004, [0, 102, 0, 0, 103, 0], 2, 1000);
        detector.Audio(1.007, [100, -100, 0, 0], 2, 1000);
        detector.Audio(2, [0, 0, -101, 0], 2, 1000);
        RequireTimes(detector.Onsets, [1.001, 2.001]);
        foreach (var format in new[] { (Channels: 0, Rate: 1000), (Channels: 2, Rate: 0), (Channels: 2, Rate: 1000) })
        {
            try { detector.Audio(3, [0], format.Channels, format.Rate); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Invalid PCM format or a partial stereo frame was accepted.");
        }
    }

    public static void Layout()
    {
        // Visible 1080-line picture in a decoder's 1088-line allocation.
        if (AvMarkerInspector.CenterOffset(0, 7680, 1920, 1080, 8355840) != 4151040 ||
            AvMarkerInspector.CenterOffset(0, 24, 4, 3, 72) != 32 ||
            AvMarkerInspector.CenterOffset(48, -24, 4, 3, 72) != 32)
            throw new InvalidOperationException("Padded or bottom-up RGB32 center pixel was calculated incorrectly.");
        foreach (var layout in new[]
        {
            (Row: 0L, Pitch: 12, Width: 4, Height: 3, Bytes: 72),
            (Row: 0L, Pitch: -24, Width: 4, Height: 3, Bytes: 72),
            (Row: 0L, Pitch: 24, Width: 4, Height: 3, Bytes: 63),
            (Row: 0L, Pitch: 24, Width: 0, Height: 3, Bytes: 72)
        })
        {
            try { AvMarkerInspector.CenterOffset(layout.Row, layout.Pitch, layout.Width, layout.Height, layout.Bytes); }
            catch (InvalidDataException) { continue; }
            throw new InvalidOperationException("Invalid RGB32 buffer bounds were accepted.");
        }
    }

    private static void Reject(AvMarkerSmoke.Marker[]? markers)
    {
        try { AvMarkerInspector.ValidateMarkers(markers); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid marker evidence was accepted.");
    }

    private static void RequireTimes(IReadOnlyList<double> actual, double[] expected)
    {
        if (actual.Count != expected.Length || actual.Where((time, index) => Math.Abs(time - expected[index]) > 0.000001).Any())
            throw new InvalidOperationException("Marker onsets differ from the known sample/frame timestamps.");
    }
}
