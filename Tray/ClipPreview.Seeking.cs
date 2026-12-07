using System.Diagnostics;

namespace InstantReplay.Tray;

internal sealed partial class ClipPreview
{
    private UiFrameClock? _seekFrames;
    private TimeSpan? _pendingDecoderSeek;
    private long _lastDecoderSeek;
    // Keep the requested paused position authoritative. Decode only the latest
    // pointer/wheel request, rather than queueing a backlog of obsolete frames.
    private void QueueDecoderSeek(TimeSpan position)
    {
        _pendingDecoderSeek=position;
        if(_lastDecoderSeek==0||Stopwatch.GetElapsedTime(_lastDecoderSeek).TotalMilliseconds>=32)FlushDecoderSeek();
        else if(_seekFrames is null){_seekFrames=UiFrameClock.Current;_seekFrames.Subscribe(DecodeSeekFrame);}
    }
    private void DecodeSeekFrame()
    {
        if(!_ready||_disposed){CancelDecoderSeek();return;}
        if(Stopwatch.GetElapsedTime(_lastDecoderSeek).TotalMilliseconds>=32)FlushDecoderSeek();
    }
    private void FlushDecoderSeek()
    {
        var target=_pendingDecoderSeek;CancelDecoderSeek();
        if(target is{} position&&_ready&&_media is not null){_media.Position=position;_lastDecoderSeek=Stopwatch.GetTimestamp();}
    }
    private void CancelDecoderSeek()
    {var frames=_seekFrames;_seekFrames=null;frames?.Unsubscribe(DecodeSeekFrame);_pendingDecoderSeek=null;}
}
