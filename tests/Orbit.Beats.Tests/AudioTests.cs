using Orbit.Beats.Audio;
using Orbit.Beats.Dsp;
using Xunit;

namespace Orbit.Beats.Tests;

public class AudioTests
{
    [Fact]
    public void Wav_round_trip_and_stereo_downmix()
    {
        var path = Path.Combine(Path.GetTempPath(), $"orbit-test-{Guid.NewGuid():N}.wav");
        try
        {
            var left = Enumerable.Range(0, 1000).Select(i => (float)Math.Sin(i * 0.05) * 0.5f).ToArray();
            var right = left.Select(v => -v * 0.5f).ToArray();
            WavFile.Write16(path, 48000, left, right);
            Assert.True(WavFile.LooksLikeWav(path));
            var audio = WavFile.Read(path);
            Assert.Equal(48000, audio.SampleRate);
            Assert.Equal(1000, audio.Samples.Length);
            for (var i = 0; i < 1000; i++) Assert.True(Math.Abs((left[i] + right[i]) / 2 - audio.Samples[i]) < 1e-4);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Reads_24_bit_and_float_wav()
    {
        foreach (var (format, bits) in new[] { (1, 24), (3, 32) })
        {
            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
            {
                var bytesPer = bits / 8;
                bw.Write("RIFF"u8); bw.Write(0); bw.Write("WAVE"u8);
                bw.Write("LIST"u8); bw.Write(3); bw.Write(new byte[] { 1, 2, 3, 0 }); // odd chunk + pad byte
                bw.Write("fmt "u8); bw.Write(16); bw.Write((ushort)format); bw.Write((ushort)1); bw.Write(8000);
                bw.Write(8000 * bytesPer); bw.Write((ushort)bytesPer); bw.Write((ushort)bits);
                bw.Write("data"u8); bw.Write(2 * bytesPer);
                if (format == 1) { bw.Write(new byte[] { 0, 0, 0x40 }); bw.Write(new byte[] { 0, 0, 0xC0 }); }
                else { bw.Write(0.25f); bw.Write(-0.75f); }
            }
            ms.Position = 0;
            var audio = WavFile.Read(ms);
            var expected = format == 1 ? new[] { 0.5f, -0.5f } : new[] { 0.25f, -0.75f };
            Assert.Equal(expected[0], audio.Samples[0], 4);
            Assert.Equal(expected[1], audio.Samples[1], 4);
        }
    }

    [Fact]
    public void Resampler_keeps_frequency_and_level()
    {
        const int from = 44100, to = 22050;
        var x = Enumerable.Range(0, from).Select(i => (float)Math.Sin(2 * Math.PI * 440 * i / from)).ToArray();
        var y = Resampler.Resample(x, from, to);
        Assert.Equal(to, y.Length);
        double err = 0;
        for (var i = 200; i < y.Length - 200; i++) err = Math.Max(err, Math.Abs(y[i] - Math.Sin(2 * Math.PI * 440 * i / to)));
        Assert.True(err < 0.02, $"max error {err}");
    }

    [Fact]
    public void Resampler_removes_content_above_the_new_nyquist()
    {
        const int from = 48000, to = 22050;
        var x = Enumerable.Range(0, from).Select(i => (float)Math.Sin(2 * Math.PI * 15000 * i / from)).ToArray();
        var y = Resampler.Resample(x, from, to);
        var rms = Math.Sqrt(y.Skip(200).Take(y.Length - 400).Average(v => v * v));
        Assert.True(rms < 0.02, $"rms {rms}");
    }

    [Fact]
    public void Decoder_reports_missing_file_and_unknown_format()
    {
        Assert.Throws<FileNotFoundException>(() => AudioDecoder.Decode("/definitely/not/here.wav"));
        var path = Path.Combine(Path.GetTempPath(), $"orbit-test-{Guid.NewGuid():N}.xyz");
        File.WriteAllBytes(path, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13]);
        try { Assert.ThrowsAny<Exception>(() => AudioDecoder.Decode(path)); }
        finally { File.Delete(path); }
    }
}
