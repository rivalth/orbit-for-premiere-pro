namespace Orbit.Beats.Dsp;

/// <summary>
/// Band-limited (windowed-sinc) sample rate conversion with a precomputed polyphase table.
/// Quality is plenty for analysis (the filter only has to stop aliasing into the onset bands).
/// </summary>
internal static class Resampler
{
    private const int HalfTaps = 12;
    private const int Phases = 512;

    public static float[] Resample(float[] input, int fromRate, int toRate)
    {
        if (fromRate == toRate) return input;
        var ratio = (double)toRate / fromRate;
        var outLength = (int)Math.Floor(input.Length * ratio);
        var output = new float[outLength];
        var cutoff = Math.Min(1.0, ratio) * 0.95; // relative to the input Nyquist
        var halfWidth = HalfTaps / cutoff;         // filter half-width in input samples
        var reach = (int)Math.Ceiling(halfWidth);
        var taps = 2 * reach + 1;

        // table[p * taps + i] = weight of input sample (floor(center) - reach + i) when frac(center) = p / Phases.
        var table = new float[(Phases + 1) * taps];
        for (var p = 0; p <= Phases; p++)
        {
            var frac = (double)p / Phases;
            double norm = 0;
            for (var i = 0; i < taps; i++)
            {
                var x = i - reach - frac;
                var w = Sinc(x * cutoff) * Blackman(x / halfWidth);
                table[p * taps + i] = (float)w;
                norm += w;
            }
            for (var i = 0; i < taps; i++) table[p * taps + i] /= (float)norm;
        }

        Parallel.For(0, (outLength + 8191) / 8192, block =>
        {
            var end = Math.Min(outLength, (block + 1) * 8192);
            for (var o = block * 8192; o < end; o++)
            {
                var center = o / ratio;
                var baseIndex = (int)Math.Floor(center);
                var phase = (int)Math.Round((center - baseIndex) * Phases);
                var row = phase * taps;
                var first = baseIndex - reach;
                float sum = 0;
                if (first >= 0 && first + taps <= input.Length)
                {
                    for (var i = 0; i < taps; i++) sum += input[first + i] * table[row + i];
                }
                else
                {
                    for (var i = 0; i < taps; i++)
                    {
                        var j = first + i;
                        if (j >= 0 && j < input.Length) sum += input[j] * table[row + i];
                    }
                }
                output[o] = sum;
            }
        });
        return output;
    }

    private static double Sinc(double x) => Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);

    // x in -1..1
    private static double Blackman(double x)
    {
        if (Math.Abs(x) >= 1) return 0;
        var t = (x + 1) / 2;
        return 0.42 - 0.5 * Math.Cos(2 * Math.PI * t) + 0.08 * Math.Cos(4 * Math.PI * t);
    }
}
