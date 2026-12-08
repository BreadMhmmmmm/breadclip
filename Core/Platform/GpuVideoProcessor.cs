using Vortice;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace InstantReplay.Poc.Platform;

// One owned NV12 surface. Scaling/cropping/colour conversion stay on D3D11.
internal sealed class GpuVideoProcessor : IDisposable
{
    private ID3D11VideoDevice? _videoDevice;
    private ID3D11VideoContext? _context;
    private ID3D11VideoProcessorEnumerator? _enumerator;
    private ID3D11VideoProcessor? _processor;
    private ID3D11VideoProcessorOutputView? _view;
    private ID3D11Texture2D? _output;
    // Capture pools reuse a few textures. Retain their views, not whole frames;
    // bound the cache for source readers which supply changing textures.
    private readonly List<(nint Texture, uint Subresource, ID3D11VideoProcessorInputView View)> _inputs = new(4);
    private readonly VideoProcessorStream[] _stream = new VideoProcessorStream[1];
    internal int InputViewCreations { get; private set; }
    // Recording only: a display can change size, and the clip keeps its first size.
    private readonly bool _fitInput;
    private readonly int _width, _height;
    private (uint Width, uint Height) _inputSize;
    internal ID3D11Texture2D Output => _output ?? throw new ObjectDisposedException(nameof(GpuVideoProcessor));

    internal GpuVideoProcessor(CaptureDevice device, int inputWidth, int inputHeight, int width, int height, int fps, RawRect crop, bool rgbInput, bool highQuality = false)
    {
        _fitInput = rgbInput; _width = width; _height = height; _inputSize = ((uint)inputWidth, (uint)inputHeight);
        try
        {
            _videoDevice = device.NativeDevice.QueryInterface<ID3D11VideoDevice>();
            _context = device.Context.QueryInterface<ID3D11VideoContext>();
            _enumerator = _videoDevice.CreateVideoProcessorEnumerator(new VideoProcessorContentDescription
            {
                InputFrameFormat = VideoFrameFormat.Progressive, InputWidth = (uint)inputWidth, InputHeight = (uint)inputHeight,
                OutputWidth = (uint)width, OutputHeight = (uint)height, InputFrameRate = new Rational((uint)fps, 1),
                OutputFrameRate = new Rational((uint)fps, 1), Usage = highQuality ? VideoUsage.OptimalQuality : VideoUsage.OptimalSpeed
            });
            _processor = _videoDevice.CreateVideoProcessor(_enumerator, 0);
            _output = device.NativeDevice.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)width, Height = (uint)height, Format = Format.NV12, MipLevels = 1, ArraySize = 1,
                SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default,
                BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource
            });
            _view = _videoDevice.CreateVideoProcessorOutputView(_output, _enumerator,
                new VideoProcessorOutputViewDescription { ViewDimension = VideoProcessorOutputViewDimension.Texture2D });
            _context.VideoProcessorSetStreamFrameFormat(_processor, 0, VideoFrameFormat.Progressive);
            _context.VideoProcessorSetStreamSourceRect(_processor, 0, true, crop);
            _context.VideoProcessorSetStreamDestRect(_processor, 0, true, new RawRect(0, 0, width, height));
            _context.VideoProcessorSetOutputTargetRect(_processor, true, new RawRect(0, 0, width, height));
            _context.VideoProcessorSetStreamColorSpace(_processor, 0, new VideoProcessorColorSpace { YCbCr_Matrix = 1, Nominal_Range = rgbInput ? 2u : 1u });
            _context.VideoProcessorSetOutputColorSpace(_processor, new VideoProcessorColorSpace { YCbCr_Matrix = 1, Nominal_Range = 1 });
            _context.VideoProcessorSetOutputBackgroundColor(_processor, false, new VideoColor());
        }
        catch { Dispose(); throw; }
    }
    internal void Process(ID3D11Texture2D texture, uint subresource)
    {
        ObjectDisposedException.ThrowIf(_videoDevice is null, this);
        ID3D11VideoProcessorInputView? input = null;
        foreach (var cached in _inputs)
            if (cached.Texture == texture.NativePointer && cached.Subresource == subresource) { input = cached.View; break; }
        if (input is null)
        {
            var description = texture.Description;
            input = _videoDevice!.CreateVideoProcessorInputView(texture, _enumerator!, new VideoProcessorInputViewDescription
            {
                ViewDimension = VideoProcessorInputViewDimension.Texture2D,
                Texture2D = new Texture2DVideoProcessorInputView { ArraySlice = subresource / description.MipLevels, MipSlice = subresource % description.MipLevels }
            });
            InputViewCreations++;
            if (_inputs.Count == 4) { _inputs[0].View.Dispose(); _inputs.RemoveAt(0); }
            _inputs.Add((texture.NativePointer, subresource, input));
            if (_fitInput && _inputSize != (description.Width, description.Height)) Fit(description.Width, description.Height);
        }
        _stream[0] = new VideoProcessorStream { Enable = true, InputSurface = input };
        _context!.VideoProcessorBlt(_processor!, _view!, 0, 1, _stream).CheckError();
    }
    private void Fit(uint inputWidth, uint inputHeight)
    {
        var scale = Math.Min(_width / (double)inputWidth, _height / (double)inputHeight);
        int width = Math.Max(2, (int)(inputWidth * scale) & ~1), height = Math.Max(2, (int)(inputHeight * scale) & ~1);
        int left = (_width - width) / 2 & ~1, top = (_height - height) / 2 & ~1;
        SetCrop(new(0, 0, (int)inputWidth, (int)inputHeight));
        SetDestination(new(left, top, left + width, top + height));
        _inputSize = (inputWidth, inputHeight);
        foreach (var other in _inputs.Take(_inputs.Count - 1)) other.View.Dispose();
        _inputs.RemoveRange(0, _inputs.Count - 1);
    }
    internal void SetCrop(RawRect crop) => _context!.VideoProcessorSetStreamSourceRect(_processor!, 0, true, crop);
    internal void SetDestination(RawRect rectangle) => _context!.VideoProcessorSetStreamDestRect(_processor!, 0, true, rectangle);
    public void Dispose()
    {
        List<Exception>? errors = null;
        foreach (var input in _inputs)
            try { input.View.Dispose(); } catch (Exception error) { (errors ??= []).Add(error); }
        _inputs.Clear(); _stream[0] = default;
        foreach (var resource in new IDisposable?[] { _view, _output, _processor, _enumerator, _context, _videoDevice })
            try { resource?.Dispose(); } catch (Exception error) { (errors ??= []).Add(error); }
        _view = null; _output = null; _processor = null; _enumerator = null; _context = null; _videoDevice = null;
        if (errors is not null) throw new AggregateException("GPU video processor cleanup failed.", errors);
    }
}
