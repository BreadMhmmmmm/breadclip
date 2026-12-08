using System.Runtime.InteropServices;
using System.Diagnostics;
using InstantReplay.Poc.Platform;
using Lennox.NvEncSharp;
using Vortice;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;
using static Lennox.NvEncSharp.LibNvEnc;

namespace InstantReplay.Poc.Encoding;

// Direct driver API; never instantiates the NVIDIA Media Foundation MFT.
// Zero B frames/lookahead: one registered GPU surface and one encoded buffer.
internal enum NvencProfile { LiveCapture, OfflineQuality }

internal sealed class NvencH264Session : IDisposable
{
    internal const string Description = "NVIDIA NVENC H.264 (direct)";
    private static readonly Lazy<bool> Ready = new(() =>
    {
        NativeLibrary.SetDllImportResolver(typeof(LibNvEnc).Assembly, (name, assembly, _) =>
            name == "nvEncodeAPI64.dll" ? NativeLibrary.Load(name, assembly, DllImportSearchPath.System32) : 0);
        Initialize(); return true;
    });
    private NvEncoder _encoder;
    private NvEncCreateBitstreamBuffer _bitstream;
    private NvEncoder.NvEncRegisteredResource? _registration;
    private NvEncRegisteredPtr _registered;
    private GpuVideoProcessor? _processor;
    private readonly int _width, _height, _fps;
    private readonly uint _bitrate;
    private uint _index;
    private long _segmentOffset, _nextTimestamp;
    private bool _segmentFirst = true;
    private bool _initialized, _completed, _disposed;
    internal TimeSpan LastPreprocessTime { get; private set; }
    internal string ActiveConfig { get; private set; } = "";
    internal static bool IsNvidia(CaptureDevice device) => device.AdapterVendorId == 0x10de;

    internal unsafe NvencH264Session(CaptureDevice device, int inputWidth, int inputHeight, int width, int height,
        int fps, uint bitrate, RawRect crop, bool rgbInput, NvencProfile profile = NvencProfile.LiveCapture)
    {
        _width = width; _height = height; _fps = VideoFrameRate.Validate(fps); _bitrate = bitrate;
        if (width < 2 || height < 2 || (width & 1) != 0 || (height & 1) != 0 || bitrate == 0) throw new ArgumentOutOfRangeException(nameof(width));
        _ = Ready.Value;
        try
        {
            var offline = profile == NvencProfile.OfflineQuality;
            _processor = new GpuVideoProcessor(device, inputWidth, inputHeight, width, height, fps, crop, rgbInput, highQuality: offline);
            _encoder = OpenEncoderForDirectX(device.NativeDevice.NativePointer);
            InitializeEncoderWithFallback(device.NativeDevice.NativePointer, width, height, fps, bitrate, offline);
            _initialized = true;
            _bitstream = _encoder.CreateBitstreamBuffer();
            var resource = new NvEncRegisterResource
            {
                Version = NV_ENC_REGISTER_RESOURCE_VER, ResourceType = NvEncInputResourceType.Directx,
                ResourceToRegister = _processor.Output.NativePointer, Width = (uint)width, Height = (uint)height,
                BufferFormat = NvEncBufferFormat.Nv12, BufferUsage = NvEncBufferUsage.NvEncInputImage
            };
            _registration = _encoder.RegisterResource(ref resource); _registered = resource.RegisteredResource;
        }
        catch (Exception original)
        {
            try { Dispose(); } catch (Exception cleanup) { throw new AggregateException("NVENC initialization and cleanup failed.", original, cleanup); }
            throw;
        }
    }

    private unsafe void InitializeEncoderWithFallback(nint directXDevice, int width, int height, int fps, uint bitrate, bool offline)
    {
        var pixelsPerSec = (long)width * height * fps;
        var preferredPreset = offline ? NvEncPresetGuids.P6
            : fps >= 200 ? NvEncPresetGuids.P1
            : pixelsPerSec > 1920L * 1080L * 90L ? NvEncPresetGuids.P2 : NvEncPresetGuids.P4;
        var attempts = offline
            ? new (Guid Preset, NvEncTuningInfo Tuning, NvEncParamsRcMode Rc, bool SpatialAq, bool TemporalAq, NvEncMultiPass MultiPass)[]
            {
                (NvEncPresetGuids.P6, NvEncTuningInfo.HighQuality, NvEncParamsRcMode.Vbr, true, true, NvEncMultiPass.NvEncTwoPassFullResolution),
                (NvEncPresetGuids.P6, NvEncTuningInfo.HighQuality, NvEncParamsRcMode.Vbr, true, false, NvEncMultiPass.NvEncTwoPassFullResolution),
                (NvEncPresetGuids.P6, NvEncTuningInfo.HighQuality, NvEncParamsRcMode.Vbr, true, false, NvEncMultiPass.Disabled),
                (NvEncPresetGuids.P1, NvEncTuningInfo.UltraLowLatency, NvEncParamsRcMode.Cbr, false, false, NvEncMultiPass.Disabled)
            }
            : new (Guid Preset, NvEncTuningInfo Tuning, NvEncParamsRcMode Rc, bool SpatialAq, bool TemporalAq, NvEncMultiPass MultiPass)[]
            {
                (preferredPreset, NvEncTuningInfo.LowLatency, NvEncParamsRcMode.Vbr, false, false, NvEncMultiPass.Disabled),
                (NvEncPresetGuids.P1, NvEncTuningInfo.UltraLowLatency, NvEncParamsRcMode.Cbr, false, false, NvEncMultiPass.Disabled)
            };

        for (var i = 0; i < attempts.Length; i++)
        {
            var attempt = attempts[i];
            try
            {
                var config = _encoder.GetEncodePresetConfigEx(NvEncCodecGuids.H264, attempt.Preset, attempt.Tuning).PresetCfg;
                config.ProfileGuid = NvEncProfileGuids.H264High;
                config.FrameIntervalP = 1;
                config.GopLength = (uint)(fps * 2);
                config.RcParams.EnableLookahead = false;
                config.RcParams.ZeroReorderDelay = true;
                config.RcParams.TargetQuality = 0;
                config.RcParams.TargetQualityLSB = 0;
                config.RcParams.EnableMinQP = false;
                config.RcParams.EnableMaxQP = false;
                config.RcParams.EnableInitialRCQP = false;
                config.RcParams.EnableAQ = attempt.SpatialAq;
                config.RcParams.AqStrength = attempt.SpatialAq ? 8u : 0u;
                config.RcParams.EnableTemporalAQ = attempt.TemporalAq;
                config.RcParams.RateControlMode = attempt.Rc;
                config.RcParams.MultiPass = attempt.MultiPass;
                config.RcParams.AverageBitRate = bitrate;
                if (attempt.Rc == NvEncParamsRcMode.Vbr)
                {
                    config.RcParams.MaxBitRate = (uint)Math.Min(uint.MaxValue, Math.Round(bitrate * (offline ? 1.25 : 1.35)));
                    config.RcParams.VbvBufferSize = (uint)Math.Min(uint.MaxValue, bitrate * (offline ? 2UL : 1UL));
                    config.RcParams.VbvInitialDelay = (uint)Math.Min(uint.MaxValue, config.RcParams.VbvBufferSize * 9UL / 10UL);
                }
                else
                {
                    config.RcParams.MaxBitRate = bitrate;
                }
                config.EncodeCodecConfig.H264Config.IdrPeriod = config.GopLength;
                config.EncodeCodecConfig.H264Config.RepeatSPSPPS = true;
                config.EncodeCodecConfig.H264Config.EntropyCodingMode = !offline && fps >= 200 ? NvEncH264EntropyCodingMode.Autoselect : NvEncH264EntropyCodingMode.Cabac;
                config.EncodeCodecConfig.H264Config.H264VUIParameters.VideoSignalTypePresentFlag = 1;
                config.EncodeCodecConfig.H264Config.H264VUIParameters.ColourDescriptionPresentFlag = 1;
                config.EncodeCodecConfig.H264Config.H264VUIParameters.ColourPrimaries = NvEncVuiColorPrimaries.Bt709;
                config.EncodeCodecConfig.H264Config.H264VUIParameters.TransferCharacteristics = NvEncVuiTransferCharacteristic.Bt709;
                config.EncodeCodecConfig.H264Config.H264VUIParameters.ColourMatrix = NvEncVuiMatrixCoeffs.Bt709;
                var init = new NvEncInitializeParams
                {
                    Version = NV_ENC_INITIALIZE_PARAMS_VER, EncodeGuid = NvEncCodecGuids.H264, PresetGuid = attempt.Preset,
                    EncodeWidth = (uint)width, EncodeHeight = (uint)height, MaxEncodeWidth = (uint)width, MaxEncodeHeight = (uint)height,
                    DarWidth = (uint)width, DarHeight = (uint)height, FrameRateNum = (uint)fps, FrameRateDen = 1,
                    EnablePTD = 1, EnableEncodeAsync = 0, EncodeConfig = &config, TuningInfo = attempt.Tuning
                };
                _encoder.InitializeEncoder(ref init);
                var presetName = attempt.Preset == NvEncPresetGuids.P6 ? "P6" : attempt.Preset == NvEncPresetGuids.P4 ? "P4" : attempt.Preset == NvEncPresetGuids.P3 ? "P3" : attempt.Preset == NvEncPresetGuids.P2 ? "P2" : "P1";
                ActiveConfig = $"attempt={i} preset={presetName} tuning={attempt.Tuning} rc={attempt.Rc} aq={attempt.SpatialAq} taq={attempt.TemporalAq} mp={attempt.MultiPass}";
                return;
            }
            catch (Exception) when (i + 1 < attempts.Length)
            {
                _encoder.DestroyEncoder();
                _encoder = OpenEncoderForDirectX(directXDevice);
            }
        }
    }
    internal unsafe IMFMediaType CreateMediaType()
    {
        var header = stackalloc byte[4096]; uint length = 0;
        var sequence = new NvEncSequenceParamPayload
        { Version = NV_ENC_SEQUENCE_PARAM_PAYLOAD_VER, InBufferSize = 4096, SpsppsBuffer = (nint)header, OutSPSPPSPayloadSize = &length };
        _encoder.GetSequenceParams(ref sequence);
        if (length is 0 or > 4096) throw new InvalidDataException("NVENC returned an invalid H.264 sequence header.");
        var type = MediaFactory.MFCreateMediaType();
        try
        {
            type.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video).CheckError();
            type.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.H264).CheckError();
            type.Set(MediaTypeAttributeKeys.AvgBitrate, _bitrate).CheckError();
            type.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive).CheckError();
            MediaFactory.MFSetAttributeSize(type, MediaTypeAttributeKeys.FrameSize, (uint)_width, (uint)_height).CheckError();
            MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.FrameRate, (uint)_fps, 1).CheckError();
            MediaFactory.MFSetAttributeRatio(type, MediaTypeAttributeKeys.PixelAspectRatio, 1, 1).CheckError();
            type.SetBlob(MediaTypeAttributeKeys.MpegSequenceHeader, new ReadOnlySpan<byte>(header, (int)length).ToArray()).CheckError();
            return type;
        }
        catch { type.Dispose(); throw; }
    }
    // Zero-delay encoding consumes every output before a lease is returned.
    // Each MP4 starts with an IDR/SPS/PPS; hardware time stays monotonic while
    // the MP4 samples remain local to their own segment.
    internal void BeginSegment()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed) throw new InvalidOperationException("Cannot reuse a completed NVENC session.");
        _segmentOffset = _nextTimestamp;
        _segmentFirst = true;
    }

    internal void SetCrop(RawRect crop) => _processor!.SetCrop(crop);
    internal unsafe IMFSample Encode(ID3D11Texture2D texture, uint subresource, long time, long duration, Action<ID3D11Texture2D>? finish = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed || time < 0 || duration <= 0) throw new InvalidOperationException("NVENC requires an active session and positive frame duration.");
        var hardwareTime = checked(_segmentOffset + time);
        var hardwareEnd = checked(hardwareTime + duration);
        if (hardwareTime < _nextTimestamp) throw new InvalidOperationException("NVENC frame timestamps must not overlap.");
        var preprocess = Stopwatch.GetTimestamp();
        _processor!.Process(texture, subresource);
        finish?.Invoke(_processor.Output);
        LastPreprocessTime = Stopwatch.GetElapsedTime(preprocess);
        var mapped = new NvEncMapInputResource { Version = NV_ENC_MAP_INPUT_RESOURCE_VER, RegisteredResource = _registered };
        _encoder.MapInputResource(ref mapped);
        try
        {
            var pic = new NvEncPicParams
            {
                Version = NV_ENC_PIC_PARAMS_VER, InputBuffer = mapped.MappedResource, BufferFmt = mapped.MappedBufferFmt,
                InputWidth = (uint)_width, InputHeight = (uint)_height, OutputBitstream = _bitstream.BitstreamBuffer,
                PictureStruct = NvEncPicStruct.Frame, InputTimeStamp = (ulong)hardwareTime, InputDuration = (ulong)duration, FrameIdx = _index++,
                EncodePicFlags = _segmentFirst ? (uint)(NvEncPicFlags.FlagForceidr | NvEncPicFlags.FlagOutputSpspps) : 0
            };
            _encoder.EncodePicture(ref pic);
            var encoded = _encoder.LockBitstream(ref _bitstream);
            try
            {
                if (encoded.OutputTimeStamp != (ulong)hardwareTime || encoded.BitstreamSizeInBytes is 0 or > 64_000_000)
                    throw new InvalidDataException("NVENC returned an invalid or reordered frame.");
                _nextTimestamp = hardwareEnd;
                _segmentFirst = false;
                using var buffer = MediaFactory.MFCreateMemoryBuffer((int)encoded.BitstreamSizeInBytes);
                buffer.Lock(out var output, out _, out _);
                try { System.Buffer.MemoryCopy((void*)encoded.BitstreamBufferPtr, (void*)output, encoded.BitstreamSizeInBytes, encoded.BitstreamSizeInBytes); }
                finally { buffer.Unlock(); }
                buffer.CurrentLength = (int)encoded.BitstreamSizeInBytes;
                var sample = MediaFactory.MFCreateSample();
                try
                {
                    sample.AddBuffer(buffer); sample.SampleTime = time; sample.SampleDuration = duration;
                    sample.Set(SampleAttributeKeys.CleanPoint, encoded.PictureType == NvEncPicType.Idr ? 1u : 0u).CheckError();
                    return sample;
                }
                catch { sample.Dispose(); throw; }
            }
            finally { _encoder.UnlockBitstream(_bitstream.BitstreamBuffer); }
        }
        finally { _encoder.UnmapInputResource(mapped.MappedResource); }
    }
    internal void Complete()
    {
        if (!_initialized || _completed || _encoder.Handle == 0) return;
        var eos = new NvEncPicParams { Version = NV_ENC_PIC_PARAMS_VER, EncodePicFlags = (uint)NvEncPicFlags.FlagEos };
        _encoder.EncodePicture(ref eos); _completed = true;
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        List<Exception>? errors = null;
        void Release(Action action) { try { action(); } catch (Exception error) { (errors ??= []).Add(error); } }
        if (_encoder.Handle != 0)
        {
            Release(Complete);
            Release(() => _registration?.Dispose()); _registration = null;
            if (_bitstream.BitstreamBuffer.Handle != 0) Release(() => _encoder.DestroyBitstreamBuffer(_bitstream.BitstreamBuffer));
            Release(() => _encoder.DestroyEncoder()); _encoder = default;
        }
        Release(() => _processor?.Dispose()); _processor = null;
        if (errors is not null) throw new AggregateException("NVENC cleanup failed.", errors);
    }
}
