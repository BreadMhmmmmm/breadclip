using InstantReplay.Poc.Encoding;

internal static class HardwareCompatibilityChecks
{
    internal static void MediaFoundationProfiles()
    {
        // These are synthetic transform names and registrations. They exercise the
        // hardware-only gate without requiring any vendor driver in the test process.
        (string Profile, string Selected, string[] Registered, Type? ExpectedFailure)[] profiles =
        [
            ("Low-end Intel laptop", "Intel H264", ["Intel H264"], null),
            ("AMD integrated laptop", "AMD H264", ["AMD H264"], null),
            ("AMD hardware URL fallback", "AMDh264Encoder", ["AMD H264", "AMDh264Encoder"], null),
            ("Older NVIDIA PC", "Software H264", [], typeof(NotSupportedException)),
            ("Mid-range AMD PC", "Software H264", ["AMD H264"], typeof(InvalidOperationException)),
            ("Modern Intel PC", "intel h264", ["Intel H264"], null),
            ("High-end NVIDIA PC using Media Foundation", "NVIDIA H264", ["NVIDIA H264"], null),
            ("Hybrid laptop", "Intel H264", ["NVIDIA H264", "Intel H264"], null),
            ("Low-memory PC with no registered encoder", "Unknown", [], typeof(NotSupportedException)),
            ("Driver exposes no selected transform identity", "Unknown", ["AMD H264"], typeof(InvalidOperationException))
        ];
        foreach (var profile in profiles)
        {
            try
            {
                MediaFoundationSinkWriterEncoder.ValidateHardwareSelection(profile.Selected, profile.Registered);
            }
            catch (Exception error) when (profile.ExpectedFailure == error.GetType())
            {
                continue;
            }
            if (profile.ExpectedFailure is not null)
                throw new InvalidDataException($"{profile.Profile} admitted an unverified encoder.");
        }

        // Verify bug-report builder sanitizes user paths and constructs a valid GitHub issue URL.
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var summary = InstantReplay.Tray.BugReportBuilder.BuildSummary(
            "0.345.0-preview",
            $"Failed writing to {userProfile}\\Clips\\test.mp4",
            "System.IO.IOException: Test failure",
            "Display=DISPLAY1; FPS=60",
            logPath: null);
        if (!string.IsNullOrWhiteSpace(userProfile) && summary.Contains(userProfile, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("BugReportBuilder leaked user profile path.");
        var url = InstantReplay.Tray.BugReportBuilder.BuildGitHubIssueUrl("0.345.0-preview", "Test failure", summary);
        if (!url.StartsWith("https://github.com/BreadMhmmmmm/breadclip/issues/new?", StringComparison.Ordinal) || url.Length > 7500)
            throw new InvalidDataException("BugReportBuilder produced an invalid or oversized GitHub issue URL.");
    }
}
