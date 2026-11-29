using InstantReplay.Poc.Diagnostics;
using Windows.Foundation.Metadata;
using Windows.Graphics.Capture;
using Windows.Security.Authorization.AppCapabilityAccess;

namespace InstantReplay.Tray;

internal static class CaptureBorderAccess
{
    internal static async Task<bool> RequestAsync(JsonLog log)
    {
        if (!ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsBorderRequired"))
            return false;
        try
        {
            var access = await GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless);
            log.Info("capture_border_access", new { status = access.ToString() });
            return access == AppCapabilityAccessStatus.Allowed;
        }
        catch (Exception error)
        {
            log.Error("capture_border_access_failed", error);
            return false;
        }
    }
}
