using System.Numerics;

namespace Orbit.Beats.Dsp;

/// <summary>In-place iterative radix-2 complex FFT with cached twiddles for one size.</summary>
internal sealed class Fft
{
    private readonly int _n;
    private readonly int[] _bitReverse;
    private readonly Complex[] _twiddles;

    public Fft(int n)
    {
        if (n < 2 || (n & (n - 1)) != 0) throw new ArgumentException("FFT size must be a power of two.", nameof(n));
        _n = n;
        _bitReverse = new int[n];
        var bits = BitOperations.Log2((uint)n);
        for (var i = 0; i < n; i++)
        {
            var r = 0;
            for (var b = 0; b < bits; b++) r |= ((i >> b) & 1) << (bits - 1 - b);
            _bitReverse[i] = r;
        }
        _twiddles = new Complex[n / 2];
        for (var k = 0; k < n / 2; k++) _twiddles[k] = Complex.FromPolarCoordinates(1, -2 * Math.PI * k / n);
    }

    public int Size => _n;

    public void Forward(Span<Complex> data)
    {
        if (data.Length != _n) throw new ArgumentException("Wrong FFT buffer size.", nameof(data));
        for (var i = 0; i < _n; i++)
        {
            var j = _bitReverse[i];
            if (j > i) (data[i], data[j]) = (data[j], data[i]);
        }
        for (var size = 2; size <= _n; size <<= 1)
        {
            var half = size >> 1;
            var step = _n / size;
            for (var start = 0; start < _n; start += size)
            {
                for (var k = 0; k < half; k++)
                {
                    var t = _twiddles[k * step] * data[start + k + half];
                    var u = data[start + k];
                    data[start + k] = u + t;
                    data[start + k + half] = u - t;
                }
            }
        }
    }
}
