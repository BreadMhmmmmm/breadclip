using InstantReplay.Poc;

internal static class FrameRateArgument
{
    public static int Parse(ref string[] args)
    {
        var remaining = args.ToList();
        var index = remaining.FindIndex(argument => argument.Equals("--fps", StringComparison.OrdinalIgnoreCase));
        if (index < 0) return VideoFrameRate.Default;
        if (remaining.FindLastIndex(argument => argument.Equals("--fps", StringComparison.OrdinalIgnoreCase)) != index ||
            index + 1 >= remaining.Count || !int.TryParse(remaining[index + 1], out var value))
            throw new ArgumentException("Use --fps followed by a whole number from 1 to 144, once.");
        VideoFrameRate.Validate(value);
        remaining.RemoveRange(index, 2);
        args = remaining.ToArray();
        return value;
    }
}
