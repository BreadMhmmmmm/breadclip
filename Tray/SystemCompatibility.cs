using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Platform;
using Vortice;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;
using Windows.Graphics.Capture;

namespace InstantReplay.Tray;

internal sealed record CompatibilityItem(string Name, bool Passed, string Detail);
internal sealed record CompatibilityReport(bool CanRecord, string Gpu, string Encoder, IReadOnlyList<CompatibilityItem> Checks)
{
    internal static string? PlatformError => !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)
        ? "Bread Clip requires Windows 11 22H2 or later."
        : RuntimeInformation.OSArchitecture != Architecture.X64 || RuntimeInformation.ProcessArchitecture != Architecture.X64
            ? "This build requires an x64 Windows PC. ARM64 and 32-bit Windows builds are not available yet." : null;
}

internal static class SystemCompatibility
{
    // Invoked in an owned child process: a broken native codec cannot crash/hang
    // the setup window. The probe uses generated colour frames, never capture/audio.
    internal static CompatibilityReport Probe()
    {
        var checks = new List<CompatibilityItem>(); var gpu = "Unavailable"; var encoder = "Unavailable";
        if (CompatibilityReport.PlatformError is { } platform)
            return new(false, gpu, encoder, [new("Windows", false, platform)]);
        checks.Add(new("Windows", true, $"Windows {Environment.OSVersion.Version.Build} · x64 · .NET {Environment.Version}"));
        try
        {
            if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException();
            checks.Add(new("Screen capture", true, "Windows Graphics Capture is available."));
        }
        catch { checks.Add(new("Screen capture", false, "Windows screen capture is unavailable or blocked by system policy.")); }
        try
        {
            using var runtime = new MediaFoundationRuntime();
            checks.Add(new("Media components", true, "Windows Media Foundation is available."));
            using var device = new CaptureDevice(); gpu = device.AdapterName;
            var folder = Path.Combine(Path.GetTempPath(), "BreadClip.Compatibility", $"{Environment.ProcessId}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(folder); var path = Path.Combine(folder, "probe.mp4");
            try { encoder = Encode(device, path); _ = ClipMediaAnalysis.Thumbnail(path, CancellationToken.None);
                checks.Add(new("Hardware video", true, $"{encoder} encoded and decoded generated 720p frames.")); }
            catch (Exception error)
            {
                checks.Add(new("Hardware video", false, "GPU H.264 encoding could not be verified. Update the graphics driver and retry. " +
                    (NvencH264Session.IsNvidia(device) ? "NVIDIA requires NVENC support and driver API 12.2 or later. " : "A hardware Media Foundation encoder is required. ") + $"Code 0x{error.HResult:X8}."));
            }
            finally { if (File.Exists(path)) File.Delete(path); Directory.Delete(folder); }
        }
        catch (Exception error)
        { checks.Add(new("Media / graphics", false, $"Windows media or Direct3D initialization failed (0x{error.HResult:X8}). On Windows N, install Media Feature Pack, then restart Windows.")); }
        return new(checks.All(item => item.Passed), gpu, encoder, checks);
    }

    private static string Encode(CaptureDevice device, string path)
    {
        const int width = 1280, height = 720, fps = 30;
        using var texture = device.NativeDevice.CreateTexture2D(new Texture2DDescription
        { Width = width, Height = height, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource });
        using var view = device.NativeDevice.CreateRenderTargetView(texture);
        using var manager = MediaFactory.MFCreateDXGIDeviceManager(); manager.ResetDevice(device.NativeDevice).CheckError();
        using var attributes = MediaFactory.MFCreateAttributes(3);
        attributes.Set(SinkWriterAttributeKeys.D3DManager, manager).CheckError();
        attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u).CheckError();
        attributes.Set(SinkWriterAttributeKeys.DisableThrottling, 1u).CheckError();
        using var direct = NvencH264Session.IsNvidia(device) ? new NvencH264Session(device, width, height, width, height, fps, 4_000_000,
            new RawRect(0, 0, width, height), rgbInput: true) : null;
        using var output = direct?.CreateMediaType() ?? VideoType(VideoFormatGuids.H264);
        output.Set(MediaTypeAttributeKeys.AvgBitrate, 4_000_000u).CheckError();
        using var input = direct is null ? VideoType(VideoFormatGuids.Argb32) : null;
        using var pool = input is null ? null : new GpuVideoSamplePool(manager, input);
        using var writer = MediaFactory.MFCreateSinkWriterFromURL(path, null, attributes);
        var stream = writer.AddStream(output); writer.SetInputMediaType(stream, input ?? output, null); writer.BeginWriting();
        var description = direct is null ? MediaFoundationSinkWriterEncoder.DescribeEncoder(writer, stream) : NvencH264Session.Description;
        if (direct is null) MediaFoundationSinkWriterEncoder.RequireHardwareWhenAvailable(description);
        for (var index = 0; index < 12; index++)
        {
            device.Context.ClearRenderTargetView(view, new Vortice.Mathematics.Color4(index / 12f, .25f, .5f, 1));
            var time = index * TimeSpan.TicksPerSecond / fps; var duration = (index + 1) * TimeSpan.TicksPerSecond / fps - time;
            if (direct is not null) { using var sample = direct.Encode(texture, 0, time, duration); writer.WriteSample(stream, sample); }
            else
            {
                var clock = Stopwatch.StartNew(); var allocated = pool!.TryAllocate();
                while (allocated is null && clock.Elapsed < TimeSpan.FromSeconds(2)) { Thread.Sleep(5); allocated = pool.TryAllocate(); }
                using var sample = allocated ?? throw new IOException("Hardware sample pool is busy.");
                using var buffer = sample.GetBufferByIndex(0); using var dxgi = buffer.QueryInterface<IMFDXGIBuffer>();
                using var surface = new ID3D11Texture2D(dxgi.GetResource(typeof(ID3D11Texture2D).GUID));
                device.CopyTexture(texture, surface); buffer.CurrentLength = width * height * 4;
                sample.SampleTime = time; sample.SampleDuration = duration; writer.WriteSample(stream, sample);
            }
        }
        direct?.Complete(); writer.Finalize(); return description;
        static IMFMediaType VideoType(Guid subtype)
        {
            var type = MediaFactory.MFCreateMediaType(); type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
            type.Set(MediaTypeAttributeKeys.Subtype, subtype).CheckError(); type.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive).CheckError();
            MediaFactory.MFSetAttributeSize(type, MediaTypeAttributeKeys.FrameSize, width, height).CheckError();
            MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.FrameRate, fps, 1).CheckError(); return type;
        }
    }

    internal static async Task<CompatibilityReport> CheckAsync(CancellationToken token, string? executable = null)
    {
        token.ThrowIfCancellationRequested();
        using var child = new Process { StartInfo = new ProcessStartInfo(executable ?? Environment.ProcessPath!)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        child.StartInfo.ArgumentList.Add("--check-system");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            if (!child.Start()) throw new IOException("System check could not start.");
            using var stop = timeout.Token.Register(() =>
            { try { if (!child.HasExited) child.Kill(entireProcessTree: true); } catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { } });
            // Read a bounded pipe, rather than retaining arbitrary native stdout.
            async Task<string> Read(StreamReader reader)
            {
                var buffer = new char[2048]; var output = new System.Text.StringBuilder(); int count;
                while ((count = await reader.ReadAsync(buffer.AsMemory(), timeout.Token)) > 0)
                { if (output.Length + count > 64_000) throw new InvalidDataException("System check output exceeded its limit."); output.Append(buffer, 0, count); }
                return output.ToString();
            }
            var stdout = Read(child.StandardOutput); var stderr = Read(child.StandardError);
            await Task.WhenAll(child.WaitForExitAsync(timeout.Token), stdout, stderr);
            if (child.ExitCode != 0) throw new IOException("The graphics-driver check exited unexpectedly.");
            var report = JsonSerializer.Deserialize<CompatibilityReport>(await stdout);
            if (report is null || report.Checks is null || report.Checks.Count == 0 ||
                report.CanRecord != report.Checks.All(item => item is { Passed: true }))
                throw new InvalidDataException("Invalid system check result.");
            return report;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { return new(false, "Unavailable", "Unavailable", [new("System check", false, "The graphics-driver check timed out. Recording stays off; update your driver or retry.")]); }
        catch (Exception error) when (error is not OperationCanceledException)
        { return new(false, "Unavailable", "Unavailable", [new("System check", false, $"The isolated check could not finish (0x{error.HResult:X8}). Recording stays off. Try again after updating your driver.")]); }
        finally
        { try { if (child.Id != 0 && !child.HasExited) { child.Kill(entireProcessTree: true); await child.WaitForExitAsync(); } }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
    }
}
