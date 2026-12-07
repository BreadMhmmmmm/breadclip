using InstantReplay.Poc.Platform;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace InstantReplay.Poc.Encoding;

// Export only. Hides areas of the recorded picture and adds words to the finished one.
// Just the touched part of a frame leaves the graphics card; every other frame is left alone.
internal sealed class Nv12Overlay(CaptureDevice device, VideoEdit edit, int pictureWidth, int pictureHeight) : IDisposable
{
    private unsafe delegate void Painter(byte* luma, byte* chroma, int pitch);
    private readonly List<(Box Area, Painter Paint)> _changes = [];
    private ID3D11Texture2D? _own, _blurStaging, _textStaging;
    private readonly Dictionary<TextSection, TextPicture?> _words = [];
    private float[] _cells = [];

    private ID3D11Texture2D Staging(ref ID3D11Texture2D? held, ID3D11Texture2D like)
    {
        var description = like.Description;
        if (held is not null && held.Description.Width == description.Width && held.Description.Height == description.Height) return held;
        held?.Dispose(); description.ArraySize = description.MipLevels = 1; description.Usage = ResourceUsage.Staging; description.BindFlags = BindFlags.None;
        description.CPUAccessFlags = CpuAccessFlags.Read | CpuAccessFlags.Write; description.MiscFlags = ResourceOptionFlags.None;
        return held = device.NativeDevice.CreateTexture2D(description);
    }
    // Waiting for the graphics card is the slow part, so all changes to a frame share one wait.
    private unsafe void Change(ID3D11Texture2D texture, ID3D11Texture2D staging)
    {
        if (_changes.Count == 0) return;
        foreach (var (box, _) in _changes) device.Context.CopySubresourceRegion(staging, 0, (uint)box.Left, (uint)box.Top, 0, texture, 0, box);
        var mapped = device.Context.Map(staging, 0, MapMode.ReadWrite, Vortice.Direct3D11.MapFlags.None);
        try { foreach (var (_, paint) in _changes) paint((byte*)mapped.DataPointer, (byte*)mapped.DataPointer + (long)mapped.RowPitch * staging.Description.Height, checked((int)mapped.RowPitch)); }
        finally { device.Context.Unmap(staging, 0); }
        foreach (var (box, _) in _changes) device.Context.CopySubresourceRegion(texture, 0, (uint)box.Left, (uint)box.Top, 0, staging, 0, box);
    }

    // The decoder may still need its own frame, so hide things in a copy. `owned` frames are already a copy.
    internal unsafe (ID3D11Texture2D Texture, uint Subresource) Hide(ID3D11Texture2D source, uint subresource, double time, bool owned)
    {
        if (edit.Blurs is not { Count: > 0 } blurs || !blurs.Any(blur => blur.Covers(time))) return (source, subresource);
        var description = source.Description; if (description.Format != Format.NV12) throw new InvalidDataException("Blur requires NV12 video.");
        var target = source;
        if (!owned || subresource != 0)
        {
            if (_own is null || _own.Description.Width != description.Width || _own.Description.Height != description.Height)
            {
                _own?.Dispose(); description.ArraySize = description.MipLevels = 1; description.Usage = ResourceUsage.Default; description.CPUAccessFlags = CpuAccessFlags.None;
                description.BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget; description.MiscFlags = ResourceOptionFlags.None; _own = device.NativeDevice.CreateTexture2D(description);
            }
            device.Context.CopySubresourceRegion(_own, 0, 0, 0, 0, source, subresource); target = _own;
        }
        _changes.Clear();
        foreach (var blur in blurs)
        {
            if (!blur.Covers(time)) continue; var (left, top, right, bottom) = Pixels(blur.Area, pictureWidth, pictureHeight);
            _changes.Add((new(left, top, 0, right, bottom, 1), (luma, chroma, pitch) => Cover(luma, chroma, pitch, left, top, right, bottom, pictureHeight, blur.Look, ref _cells)));
        }
        Change(target, Staging(ref _blurStaging, target));
        return (target, 0);
    }
    // Whole chroma samples, always outwards.
    internal static (int Left, int Top, int Right, int Bottom) Pixels(VideoCrop area, int width, int height)
    {
        int left = (int)Math.Floor(area.Left * width + 1e-6) & ~1, top = (int)Math.Floor(area.Top * height + 1e-6) & ~1;
        int right = Math.Min(width & ~1, (int)Math.Ceiling(area.Right * width - 1e-6) + 1 & ~1), bottom = Math.Min(height & ~1, (int)Math.Ceiling(area.Bottom * height - 1e-6) + 1 & ~1);
        left = Math.Clamp(left, 0, (width & ~1) - 2); top = Math.Clamp(top, 0, (height & ~1) - 2); return (left, top, Math.Max(left + 2, right), Math.Max(top + 2, bottom));
    }
    internal static unsafe void Cover(byte* luma, byte* chroma, int pitch, int left, int top, int right, int bottom, int pictureHeight, BlurLook look, ref float[] cells)
    {
        int width = right - left, height = bottom - top; var (across, down) = BlurSection.Cells(width, height, pictureHeight);
        if (look == BlurLook.Solid)
        {
            for (var y = top; y < bottom; y++) new Span<byte>(luma + (long)y * pitch + left, width).Fill(20);
            for (var y = top / 2; y < bottom / 2; y++) new Span<byte>(chroma + (long)y * pitch + left, width).Fill(128);
            return;
        }
        Plane(luma + (long)top * pitch + left, pitch, 1, width, height, ref cells);
        for (var part = 0; part < 2; part++) Plane(chroma + (long)(top / 2) * pitch + left + part, pitch, 2, width / 2, height / 2, ref cells);

        void Plane(byte* pixels, int stride, int step, int w, int h, ref float[] values)
        {
            int nx = Math.Min(across, w), ny = Math.Min(down, h); if (values.Length < nx * ny) values = new float[nx * ny];
            var found = values; // Rows do not depend on each other.
            Parallel.For(0, ny, cy =>
            {
                for (var cx = 0; cx < nx; cx++)
                {
                    int x0 = cx * w / nx, x1 = (cx + 1) * w / nx, y0 = cy * h / ny, y1 = (cy + 1) * h / ny; long sum = 0;
                    for (var y = y0; y < y1; y++) { var row = pixels + (long)y * stride; for (var x = x0; x < x1; x++) sum += row[x * step]; }
                    found[cy * nx + cx] = sum / (float)((x1 - x0) * (y1 - y0));
                }
            });
            var columns = new (int A, int B, float Part)[w];
            for (var x = 0; x < w; x++)
            {
                if (look == BlurLook.Pixels) { columns[x].A = Math.Min(nx - 1, (int)((x + .5f) * nx / w)); continue; }
                var u = (x + .5f) * nx / w - .5f; var whole = MathF.Floor(u); columns[x] = (Math.Clamp((int)whole, 0, nx - 1), Math.Min(nx - 1, (int)whole + 1), Ease(u - whole));
            }
            Parallel.For(0, h, y =>
            {
                var row = pixels + (long)y * stride; var v = (y + .5f) * ny / h;
                if (look == BlurLook.Pixels) { var line = Math.Min(ny - 1, (int)v) * nx; for (var x = 0; x < w; x++) row[x * step] = (byte)(found[line + columns[x].A] + .5f); return; }
                v -= .5f; var above = Math.Clamp((int)MathF.Floor(v), 0, ny - 1); var below = Math.Min(ny - 1, (int)MathF.Floor(v) + 1); var fy = Ease(v - MathF.Floor(v));
                for (var x = 0; x < w; x++)
                {
                    var (a, b, fx) = columns[x];
                    float over = found[above * nx + a] + (found[above * nx + b] - found[above * nx + a]) * fx, under = found[below * nx + a] + (found[below * nx + b] - found[below * nx + a]) * fx;
                    row[x * step] = (byte)(over + (under - over) * fy + .5f);
                }
            });
            static float Ease(float t) => t * t * (3 - 2 * t);
        }
    }

    internal unsafe void Write(ID3D11Texture2D finished, double time)
    {
        if (edit.Texts is not { Count: > 0 } texts) return; _changes.Clear();
        foreach (var text in texts)
        {
            var opacity = text.OpacityAt(time); if (opacity <= .002) continue;
            var size = finished.Description; int width = (int)size.Width, height = (int)size.Height;
            if (!_words.TryGetValue(text, out var words)) _words[text] = words = edit.DrawText!(text, width, height);
            if (words is null) continue;
            int left = Math.Max(0, words.X & ~1), top = Math.Max(0, words.Y & ~1), right = Math.Min(width, words.X + words.Width + 1 & ~1), bottom = Math.Min(height, words.Y + words.Height + 1 & ~1);
            if (right <= left || bottom <= top) continue;
            _changes.Add((new(left, top, 0, right, bottom, 1), (luma, chroma, pitch) => Blend(luma, chroma, pitch, left, top, right, bottom, words, opacity)));
        }
        if (_changes.Count > 0) Change(finished, Staging(ref _textStaging, finished));
    }
    internal static unsafe void Blend(byte* luma, byte* chroma, int pitch, int left, int top, int right, int bottom, TextPicture words, double opacity)
    {
        var strength = (float)opacity / 255f;
        fixed (byte* held = words.Bgra)
        {
            var picture = held;
            Parallel.For(top / 2, bottom / 2, row =>
            {
                var y = row * 2;
                for (var x = left; x < right; x += 2)
                {
                    float red = 0, green = 0, blue = 0, alpha = 0;
                    for (var part = 0; part < 4; part++)
                    {
                        int px = x + (part & 1), py = y + (part >> 1), wx = px - words.X, wy = py - words.Y; if (wx < 0 || wy < 0 || wx >= words.Width || wy >= words.Height) continue;
                        var at = picture + ((long)wy * words.Width + wx) * 4; if (at[3] == 0) continue;
                        float b = at[0] * strength, g = at[1] * strength, r = at[2] * strength, a = at[3] * strength; blue += b; green += g; red += r; alpha += a;
                        var line = luma + (long)py * pitch + px; *line = Byte(*line * (1 - a) + 16 * a + 219 * (.2126f * r + .7152f * g + .0722f * b));
                    }
                    if (alpha == 0) continue; red /= 4; green /= 4; blue /= 4; alpha /= 4; var light = .2126f * red + .7152f * green + .0722f * blue; var colour = chroma + (long)(y / 2) * pitch + x;
                    colour[0] = Byte(colour[0] * (1 - alpha) + 128 * alpha + 224 * (blue - light) / 1.8556f); colour[1] = Byte(colour[1] * (1 - alpha) + 128 * alpha + 224 * (red - light) / 1.5748f);
                }
            });
        }
        static byte Byte(float value) => (byte)Math.Clamp(value + .5f, 0, 255);
    }
    public void Dispose() { _own?.Dispose(); _blurStaging?.Dispose(); _textStaging?.Dispose(); _own = _blurStaging = _textStaging = null; }
}
