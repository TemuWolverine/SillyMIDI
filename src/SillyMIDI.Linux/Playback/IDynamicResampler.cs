namespace SillyMIDI.Linux.Playback;

public interface IDynamicResampler : IDisposable
{
    double Ratio { get; set; }
    int Process(ReadOnlySpan<float> input, Span<float> output);
    void Reset();
}

public enum ResamplerQuality
{
    Fastest = 0,
    Level1 = 1,
    Level2 = 2,
    Level3 = 3,
    Level4 = 4,
    Default = 5,
    Level6 = 6,
    Level7 = 7,
    Level8 = 8,
    Level9 = 9,
    Best = 10
}
