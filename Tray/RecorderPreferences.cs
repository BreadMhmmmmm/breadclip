using System.Text.Json;
using InstantReplay.Poc;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

internal static class RecorderPreferences
{
    internal static int LoadReplaySeconds(string path, JsonLog log)
    {
        try
        {
            if (!File.Exists(path)) return 60;
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Recording settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("replaySeconds", out var value) ? ReplayDuration.Validate(value.GetInt32()) : 60;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException or FormatException)
        { log.Error("duration_preference_load_failed", error); return 60; }
    }
    internal static string[] LoadDisplayNames(string path, JsonLog log)
    {
        try
        {
            if (!File.Exists(path)) return [];
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Recording settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (!document.RootElement.TryGetProperty("displayNames", out var values) || values.ValueKind == JsonValueKind.Null) return LoadDisplayName(path, log) is { } name ? [name] : [];
            var names = values.EnumerateArray().Select(value => value.GetString()!).ToArray(); ValidateDisplayNames(names); return names;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException)
        { log.Error("displays_preference_load_failed", error); return []; }
    }
    private static void ValidateDisplayNames(string[] names)
    {
        if (names.Length is < 1 or > 16 || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length || names.Any(string.IsNullOrEmpty)) throw new ArgumentException("Select 1 to 16 distinct displays.");
        foreach (var name in names) ValidateDisplayName(name);
    }
    internal static string? LoadDisplayName(string path, JsonLog log)
    {
        if (!File.Exists(path)) return null;
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Recording settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var name = document.RootElement.TryGetProperty("displayName", out var value) ? value.GetString() : null;
            ValidateDisplayName(name); return name;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        { log.Error("display_preference_load_failed", error); return null; }
    }
    private static void ValidateDisplayName(string? name)
    { if (name is not null && (name.Length is < 1 or > 128 || name.Any(char.IsControl))) throw new ArgumentException("Invalid display name."); }
    public static string? LoadClipsDirectory(string path, JsonLog log)
    {
        if (!File.Exists(path)) return null;
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Recording settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (!document.RootElement.TryGetProperty("clipsDirectory", out var value) || value.ValueKind == JsonValueKind.Null) return null;
            return ClipStorage.Normalize(value.GetString()!);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException or NotSupportedException)
        { log.Error("clips_directory_preference_load_failed", error); return null; }
    }
    public static int LoadFrameRate(string path, JsonLog log)
    {
        if (!File.Exists(path)) return 60;
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Frame rate settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return VideoFrameRate.Validate(document.RootElement.GetProperty("frameRate").GetInt32());
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
                                      KeyNotFoundException or InvalidOperationException or ArgumentException or FormatException)
        {
            log.Error("frame_rate_preference_load_failed", error);
            return 60;
        }
    }

    public static bool LoadMicrophone(string path, JsonLog log)
    {
        if (!File.Exists(path)) return true;
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Recording settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return !document.RootElement.TryGetProperty("captureMicrophone", out var value) || value.GetBoolean();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            log.Error("microphone_preference_load_failed", error);
            return false;
        }
    }

    public static AudioMixSettings LoadAudioMix(string path, JsonLog log)
    {
        if (!File.Exists(path)) return new AudioMixSettings();
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Recording settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (!document.RootElement.TryGetProperty("audioMix", out var mix)) return new AudioMixSettings();
            return new AudioMixSettings(mix.GetProperty("gameplay").GetDouble(), mix.GetProperty("microphone").GetDouble(),
                mix.GetProperty("discord").GetDouble()).Validate();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
            InvalidOperationException or KeyNotFoundException or ArgumentException or FormatException)
        {
            log.Error("audio_mix_preference_load_failed", error);
            return new AudioMixSettings();
        }
    }

    public static RecordingQuality LoadQuality(string path, JsonLog log)
    {
        if (!File.Exists(path)) return RecordingQuality.Balanced;
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Recording settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (!document.RootElement.TryGetProperty("quality", out var value)) return RecordingQuality.Balanced;
            if (!Enum.TryParse<RecordingQuality>(value.GetString(), out var quality)) throw new InvalidDataException("Unknown quality preset.");
            _ = quality.Profile(); return quality;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        { log.Error("quality_preference_load_failed", error); return RecordingQuality.Balanced; }
    }

    public static string? LoadMicrophoneDevice(string path, JsonLog log)
    {
        if (!File.Exists(path)) return null;
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Recording settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var id = document.RootElement.TryGetProperty("microphoneDeviceId", out var value) ? value.GetString() : null;
            AudioDevices.ValidateId(id); return id;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        { log.Error("microphone_device_preference_load_failed", error); return null; }
    }

    public static ReplayShortcut LoadShortcut(string path, JsonLog log)
    {
        if (!File.Exists(path)) return ReplayShortcut.Default;
        try
        {
            if (new FileInfo(path).Length > 4096) throw new InvalidDataException("Recording settings are too large.");
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("shortcut", out var value)
                ? new ReplayShortcut(value.GetProperty("key").GetUInt32(), value.GetProperty("modifiers").GetUInt32()).Validate()
                : ReplayShortcut.Default;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or ArgumentException or FormatException)
        { log.Error("shortcut_preference_load_failed", error); return ReplayShortcut.Default; }
    }

    public static void Save(string path, int frameRate, bool? captureMicrophone = null, AudioMixSettings? audioMix = null,
        RecordingQuality? quality = null, string? microphoneDeviceId = null, bool updateMicrophoneDevice = false, ReplayShortcut? shortcut = null,
        string? clipsDirectory = null, string? displayName = null, string[]? displayNames = null, int? replaySeconds = null)
    {
        VideoFrameRate.Validate(frameRate);
        audioMix?.Validate();
        if (updateMicrophoneDevice) AudioDevices.ValidateId(microphoneDeviceId);
        if (quality is { } selected) _ = selected.Profile();
        shortcut?.Validate();
        if (clipsDirectory is not null) clipsDirectory = ClipStorage.Normalize(clipsDirectory);
        ValidateDisplayName(displayName);
        if (displayNames is not null) ValidateDisplayNames(displayNames);
        if (replaySeconds is { } duration) ReplayDuration.Validate(duration);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + $".{Guid.NewGuid():N}.partial";
        try
        {
            var microphone = captureMicrophone ?? LoadMicrophone(path, new JsonLog(TextWriter.Null));
            var mix = audioMix ?? LoadAudioMix(path, new JsonLog(TextWriter.Null));
            var input = updateMicrophoneDevice ? microphoneDeviceId : LoadMicrophoneDevice(path, new JsonLog(TextWriter.Null));
            var preset = quality ?? LoadQuality(path, new JsonLog(TextWriter.Null));
            var key = shortcut ?? LoadShortcut(path, new JsonLog(TextWriter.Null));
            var clips = clipsDirectory ?? LoadClipsDirectory(path, new JsonLog(TextWriter.Null));
            var display = displayName ?? LoadDisplayName(path, new JsonLog(TextWriter.Null));
            var screens = displayNames ?? (displayName is not null ? [displayName] : LoadDisplayNames(path, new JsonLog(TextWriter.Null)));
            var seconds = replaySeconds ?? LoadReplaySeconds(path, new JsonLog(TextWriter.Null));
            preset.ValidateFrameRate(frameRate);
            var json = JsonSerializer.Serialize(new { frameRate, captureMicrophone = microphone, audioMix = mix, quality = preset.ToString(), microphoneDeviceId = input, shortcut = key, clipsDirectory = clips, displayName = display, displayNames = screens.Length > 0 ? screens : null, replaySeconds = seconds },
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            if (System.Text.Encoding.UTF8.GetByteCount(json) > 4096) throw new InvalidDataException("Recording settings are too large.");
            File.WriteAllText(temporary, json);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception original)
        {
            try { File.Delete(temporary); }
            catch (Exception cleanup) { throw new AggregateException("Saving frame rate and removing its temporary file both failed.", original, cleanup); }
            throw;
        }
    }
}
