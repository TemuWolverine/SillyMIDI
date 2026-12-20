namespace SillyMIDI.Linux.Playback;

public static class DynamicResamplerFactory
{
    public static IDynamicResampler Create(int sampleRate, int channels = 1, ResamplerQuality quality = ResamplerQuality.Default)
    {
        if (LinuxSpeexResampler.IsAvailable)
        {
            try
            {
                return new LinuxSpeexResampler(sampleRate, channels, quality);
            }
            catch
            {
                // Fall back to linear interpolation resampler.
            }
        }

        return new LinearInterpolationResampler(channels);
    }
}
