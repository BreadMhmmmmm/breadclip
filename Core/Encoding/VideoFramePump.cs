using System.Threading.Channels;
using InstantReplay.Poc.Capture;

namespace InstantReplay.Poc.Encoding;

// Both backends share frame lifetime and exact segment-end duration handling.
internal static class VideoFramePump
{
    internal static async Task RunAsync(IFrameSource source, Func<CapturedFrame, TimeSpan, bool, ValueTask> write)
    {
        CapturedFrame? pending = null;
        try
        {
            while (true)
            {
                pending ??= await source.Frames.ReadAsync();
                CapturedFrame? next = null;
                try { next = await source.Frames.ReadAsync(); }
                catch (ChannelClosedException error) when (error.InnerException is null) { }
                var duration = (next?.Timestamp ?? source.EndTimestamp) - pending.Timestamp;
                var current = pending; pending = next;
                try
                {
                    if (duration > TimeSpan.Zero)
                        await write(current, duration, next is null || source.EndTimestamp > current.Timestamp && next.Timestamp == source.EndTimestamp);
                    else if (next is not null && duration < TimeSpan.Zero)
                        throw new InvalidDataException("Capture frame timestamps moved backwards.");
                }
                finally { current.Dispose(); }
                if (next is null) break;
            }
        }
        finally { pending?.Dispose(); }
    }
}
