using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace InstantReplay.Tray;

internal static class BugReportBuilder
{
    private const string NewIssueBaseUrl = "https://github.com/BreadMhmmmmm/breadclip/issues/new";
    private const int MaxUrlBodyChars = 3200;

    internal static string CurrentVersion()
    {
        var info = typeof(BugReportBuilder).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return string.IsNullOrWhiteSpace(info)
            ? typeof(BugReportBuilder).Assembly.GetName().Version?.ToString() ?? "unknown"
            : info.Split('+')[0];
    }

    internal static string SanitizeText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var sanitized = text;
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
            sanitized = sanitized.Replace(userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        var userName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 2)
            sanitized = sanitized.Replace($"\\Users\\{userName}\\", "\\Users\\%USERNAME%\\", StringComparison.OrdinalIgnoreCase);
        return sanitized;
    }

    internal static string ReadRecentErrorLines(string? logPath, int maxLines = 8)
    {
        if (string.IsNullOrWhiteSpace(logPath) || !File.Exists(logPath)) return "(no log file found)";
        try
        {
            using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > 262_144)
                stream.Seek(-262_144, SeekOrigin.End);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var errorLines = new Queue<string>(maxLines + 1);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                if (!line.Contains("\"level\":\"error\"", StringComparison.OrdinalIgnoreCase) &&
                    !line.Contains("interrupted", StringComparison.OrdinalIgnoreCase) &&
                    !line.Contains("failed", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (errorLines.Count >= maxLines) errorLines.Dequeue();
                errorLines.Enqueue(SanitizeText(line));
            }
            return errorLines.Count == 0 ? "(no recent error entries in log)" : string.Join(Environment.NewLine, errorLines);
        }
        catch (Exception ex)
        {
            return $"(unable to read log: {SanitizeText(ex.Message)})";
        }
    }

    internal static string BuildSummary(
        string version,
        string? lastError,
        string? lastDetails,
        string settingsSummary,
        string? logPath)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"App Version: {version}");
        sb.AppendLine($"OS: {Environment.OSVersion} (x64={Environment.Is64BitOperatingSystem})");
        sb.AppendLine($"Settings: {SanitizeText(settingsSummary)}");
        sb.AppendLine($"Last Error: {(string.IsNullOrWhiteSpace(lastError) ? "None" : SanitizeText(lastError))}");
        if (!string.IsNullOrWhiteSpace(lastDetails))
        {
            sb.AppendLine();
            sb.AppendLine("Error Details:");
            var cleanDetails = SanitizeText(lastDetails);
            sb.AppendLine(cleanDetails.Length > 1200 ? cleanDetails[..1200] + "..." : cleanDetails);
        }
        sb.AppendLine();
        sb.AppendLine("Recent Log Errors:");
        sb.AppendLine(ReadRecentErrorLines(logPath));
        return sb.ToString().TrimEnd();
    }

    internal static string BuildGitHubIssueUrl(string version, string? lastError, string summary)
    {
        var shortError = string.IsNullOrWhiteSpace(lastError)
            ? "Bug report"
            : SanitizeText(lastError).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)[0];
        if (shortError.Length > 72) shortError = shortError[..72] + "...";

        var title = $"[{version}] {shortError}";
        var trimmedSummary = summary.Length > MaxUrlBodyChars ? summary[..MaxUrlBodyChars] + "\n..." : summary;
        var body = $"""
            ### What happened?
            (Describe what you were doing when the error occurred)

            ### Diagnostics
            ```text
            {trimmedSummary}
            ```
            """;

        return $"{NewIssueBaseUrl}?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";
    }

    internal static void OpenIssueInBrowser(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
