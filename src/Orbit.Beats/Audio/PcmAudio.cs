namespace Orbit.Beats.Audio;

/// <summary>Mono audio as 32-bit float samples in the range -1..1.</summary>
public sealed class PcmAudio(float[] samples, int sampleRate)
{
    public float[] Samples { get; } = samples;
    public int SampleRate { get; } = sampleRate > 0 ? sampleRate : throw new ArgumentOutOfRangeException(nameof(sampleRate));
    public double DurationSeconds => (double)Samples.Length / SampleRate;

    /// <summary>Averages interleaved channels into one.</summary>
    public static PcmAudio FromInterleaved(ReadOnlySpan<float> interleaved, int channels, int sampleRate)
    {
        if (channels < 1) throw new ArgumentOutOfRangeException(nameof(channels));
        var frames = interleaved.Length / channels;
        var mono = new float[frames];
        if (channels == 1)
        {
            interleaved[..frames].CopyTo(mono);
        }
        else
        {
            var scale = 1f / channels;
            for (var i = 0; i < frames; i++)
            {
                float sum = 0;
                var row = interleaved.Slice(i * channels, channels);
                for (var c = 0; c < channels; c++) sum += row[c];
                mono[i] = sum * scale;
            }
        }
        return new PcmAudio(mono, sampleRate);
    }
}
