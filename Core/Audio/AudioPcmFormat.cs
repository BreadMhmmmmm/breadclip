namespace InstantReplay.Poc.Audio;

internal sealed record AudioPcmFormat(int SampleRate, int Channels)
{
    public const int BitsPerSample = 16;
    public int BlockAlign => Channels * (BitsPerSample / 8);
    public int AverageBytesPerSecond => SampleRate * BlockAlign;
}

internal sealed record AudioPacket(TimeSpan Start, byte[] Pcm16);

internal sealed record AudioSegment(string Path, TimeSpan Start, TimeSpan End, long ByteCount);

internal sealed record AudioInput(IReadOnlyList<AudioSegment> Segments, AudioPcmFormat Format, double Gain = 1, string? Name = null);
