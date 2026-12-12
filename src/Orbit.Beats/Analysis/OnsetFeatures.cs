using System.Numerics;
using Orbit.Beats.Audio;
using Orbit.Beats.Dsp;

namespace Orbit.Beats.Analysis;

/// <summary>
/// Frame-level features: a spectral-flux onset envelope (SuperFlux-style, log magnitudes,
/// maximum filter across frequency to ignore vibrato), a low-band flux for bar detection,
/// and coarse log-band spectra for harmonic-change detection.
/// </summary>
internal sealed class OnsetFeatures
{
    public const int AnalysisRate = 22050;
    public const int WindowSize = 1024;
    public const int Hop = 128;
    public const int BandCount = 48;
    private const int Lag = 2;
    private const double Compression = 1000;
    /// <summary>Flux band edges in Hz: kick, bass, low-mid, mid, presence, air.</summary>
    private static readonly double[] FluxBandEdges = [30, 150, 400, 1000, 2500, 6000, 11000];

    private static float[] FocusWeights(OnsetFocus focus) => focus switch
    {
        OnsetFocus.Low => [1f, 0.8f, 0.2f, 0.1f, 0.05f, 0.05f],
        OnsetFocus.High => [0.1f, 0.1f, 0.2f, 0.6f, 1f, 1f],
        _ => [1f, 1f, 1f, 1f, 1f, 1f],
    };

    public double FrameRate => (double)AnalysisRate / Hop;
    /// <summary>Onset strength per frame, focus-weighted, trend removed, rectified, unit standard deviation.</summary>
    public required float[] Envelope { get; init; }
    /// <summary>Flux below ~200 Hz (kick / bass), same normalisation.</summary>
    public required float[] LowEnvelope { get; init; }
    /// <summary>Log band energies [frame][band].</summary>
    public required float[][] Bands { get; init; }
    public required double DurationSeconds { get; init; }

    public int FrameCount => Envelope.Length;
    public double FrameToSeconds(double frame) => frame / FrameRate;

    public static OnsetFeatures Compute(PcmAudio audio, OnsetFocus focus, CancellationToken ct = default)
    {
        var x = Resampler.Resample(audio.Samples, audio.SampleRate, AnalysisRate);
        var frames = Math.Max(1, (int)Math.Ceiling((double)x.Length / Hop));
        var bins = WindowSize / 2 + 1;
        var window = new float[WindowSize];
        double windowSum = 0;
        for (var i = 0; i < WindowSize; i++)
        {
            window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / WindowSize));
            windowSum += window[i];
        }
        var magScale = (float)(2.0 / windowSum);

        // Log magnitude spectrogram, frames centred on t * Hop (zero padded at both ends).
        var spec = new float[frames][];
        Parallel.For(0, frames, () => (fft: new Fft(WindowSize), buf: new Complex[WindowSize]), (t, state, local) =>
        {
            ct.ThrowIfCancellationRequested();
            var start = t * Hop - WindowSize / 2;
            for (var i = 0; i < WindowSize; i++)
            {
                var j = start + i;
                local.buf[i] = j >= 0 && j < x.Length ? new Complex(x[j] * window[i], 0) : Complex.Zero;
            }
            local.fft.Forward(local.buf);
            var row = new float[bins];
            for (var k = 0; k < bins; k++) row[k] = (float)Math.Log(1 + Compression * magScale * local.buf[k].Magnitude);
            spec[t] = row;
            return local;
        }, _ => { });

        var binHz = (double)AnalysisRate / WindowSize;
        // Flux is measured per frequency band and each band is normalised on its own, so a
        // broadband snare does not drown out a kick that only lives in a few low bins.
        var bandOf = new int[bins];
        for (var k = 0; k < bins; k++)
        {
            var hz = k * binHz;
            bandOf[k] = -1;
            for (var b = 0; b < FluxBandEdges.Length - 1; b++)
                if (hz >= FluxBandEdges[b] && hz < FluxBandEdges[b + 1]) bandOf[k] = b;
        }
        var bandCount = FluxBandEdges.Length - 1;
        var bandFlux = new float[bandCount][];
        for (var b = 0; b < bandCount; b++) bandFlux[b] = new float[frames];

        Parallel.For(Lag, frames, t =>
        {
            var cur = spec[t];
            var prev = spec[t - Lag];
            Span<double> sums = stackalloc double[bandCount];
            for (var k = 0; k < bins; k++)
            {
                var band = bandOf[k];
                if (band < 0) continue;
                // SuperFlux: compare against the max of the neighbouring bins in the earlier frame.
                var p = prev[k];
                if (k > 0 && prev[k - 1] > p) p = prev[k - 1];
                if (k + 1 < bins && prev[k + 1] > p) p = prev[k + 1];
                var d = cur[k] - p;
                if (d > 0) sums[band] += d;
            }
            for (var b = 0; b < bandCount; b++) bandFlux[b][t] = (float)sums[b];
        });

        var fps0 = (double)AnalysisRate / Hop;
        var weights = FocusWeights(focus);
        var env = new float[frames];
        for (var b = 0; b < bandCount; b++)
        {
            var nb = Normalize(bandFlux[b], fps0);
            bandFlux[b] = nb;
            for (var t = 0; t < frames; t++) env[t] += weights[b] * nb[t];
        }
        var low = new float[frames];
        for (var t = 0; t < frames; t++) low[t] = bandFlux[0][t] + 0.5f * bandFlux[1][t];

        var fps = (double)AnalysisRate / Hop;
        return new OnsetFeatures
        {
            Envelope = Normalize(env, fps),
            LowEnvelope = Normalize(low, fps),
            Bands = LogBands(spec, binHz),
            DurationSeconds = audio.DurationSeconds,
        };
    }

    /// <summary>Removes the slow trend (1 s moving average), rectifies and scales to unit standard deviation.</summary>
    private static float[] Normalize(float[] e, double fps)
    {
        var n = e.Length;
        var half = (int)(fps * 0.5);
        var prefix = new double[n + 1];
        for (var i = 0; i < n; i++) prefix[i + 1] = prefix[i] + e[i];
        var outp = new float[n];
        for (var i = 0; i < n; i++)
        {
            var a = Math.Max(0, i - half);
            var b = Math.Min(n, i + half + 1);
            var mean = (prefix[b] - prefix[a]) / (b - a);
            outp[i] = (float)Math.Max(0, e[i] - mean);
        }
        double sq = 0;
        foreach (var v in outp) sq += v * v;
        var std = Math.Sqrt(sq / Math.Max(1, n));
        if (std > 1e-9)
            for (var i = 0; i < n; i++) outp[i] = (float)(outp[i] / std);
        return outp;
    }

    private static float[][] LogBands(float[][] spec, double binHz)
    {
        // Log-spaced bands between 60 Hz and 8 kHz.
        var edges = new int[BandCount + 1];
        for (var b = 0; b <= BandCount; b++)
        {
            var hz = 60 * Math.Pow(8000.0 / 60, (double)b / BandCount);
            edges[b] = Math.Max(1, (int)Math.Round(hz / binHz));
        }
        var result = new float[spec.Length][];
        for (var t = 0; t < spec.Length; t++)
        {
            var row = new float[BandCount];
            for (var b = 0; b < BandCount; b++)
            {
                var lo = edges[b];
                var hi = Math.Max(lo + 1, edges[b + 1]);
                float s = 0;
                for (var k = lo; k < hi && k < spec[t].Length; k++) s += spec[t][k];
                row[b] = s / (hi - lo);
            }
            result[t] = row;
        }
        return result;
    }
}
