using System.Diagnostics;
using System.Runtime.Versioning;

namespace Orbit.Beats.Audio;

/// <summary>
/// Turns a media file into mono PCM. Tries, in order:
/// WAV (built in) → MP3 (NLayer, managed) → Media Foundation (Windows: m4a, aac, mp4, mov, wma...)
/// → afconvert (macOS, ships with the OS) → ffmpeg (if it is on PATH).
/// </summary>
public static class AudioDecoder
{
    public sealed record Result(PcmAudio Audio, string Decoder);

    public static Result Decode(string path, CancellationToken ct = default)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"Media file not found: {path}", path);
        var errors = new List<string>();

        if (WavFile.LooksLikeWav(path))
        {
            try { return new Result(WavFile.Read(path), "wav"); }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { errors.Add($"wav: {ex.Message}"); }
        }

        if (Path.GetExtension(path).Equals(".mp3", StringComparison.OrdinalIgnoreCase))
        {
            try { return new Result(DecodeMp3(path, ct), "mp3"); }
            catch (Exception ex) when (ex is not OperationCanceledException) { errors.Add($"mp3: {ex.Message}"); }
        }

        if (OperatingSystem.IsWindows())
        {
            try { return new Result(DecodeMediaFoundation(path, ct), "mediafoundation"); }
            catch (Exception ex) when (ex is not OperationCanceledException) { errors.Add($"mediafoundation: {ex.Message}"); }
        }

        if (OperatingSystem.IsMacOS())
        {
            try { return new Result(DecodeWithTool("afconvert", tmp => ["-f", "WAVE", "-d", "LEI16", path, tmp], ct), "afconvert"); }
            catch (Exception ex) when (ex is not OperationCanceledException) { errors.Add($"afconvert: {ex.Message}"); }
        }

        try { return new Result(DecodeWithTool("ffmpeg", tmp => ["-v", "error", "-y", "-i", path, "-vn", "-ac", "1", "-c:a", "pcm_s16le", tmp], ct), "ffmpeg"); }
        catch (Exception ex) when (ex is not OperationCanceledException) { errors.Add($"ffmpeg: {ex.Message}"); }

        throw new NotSupportedException($"Could not decode '{Path.GetFileName(path)}'. Tried: {string.Join("; ", errors)}");
    }

    private static PcmAudio DecodeMp3(string path, CancellationToken ct)
    {
        using var mpeg = new NLayer.MpegFile(path);
        var channels = mpeg.Channels;
        var rate = mpeg.SampleRate;
        var mono = new MonoBuilder(channels);
        var buffer = new float[8192 * channels];
        int read;
        while ((read = mpeg.ReadSamples(buffer, 0, buffer.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            mono.Add(buffer.AsSpan(0, read));
        }
        return mono.Build(rate);
    }

    [SupportedOSPlatform("windows")]
    private static PcmAudio DecodeMediaFoundation(string path, CancellationToken ct)
    {
        using var reader = new NAudio.Wave.MediaFoundationReader(path);
        var provider = NAudio.Wave.WaveExtensionMethods.ToSampleProvider(reader);
        var channels = provider.WaveFormat.Channels;
        var mono = new MonoBuilder(channels);
        var buffer = new float[8192 * channels];
        int read;
        while ((read = provider.Read(buffer.AsSpan())) > 0)
        {
            ct.ThrowIfCancellationRequested();
            mono.Add(buffer.AsSpan(0, read));
        }
        return mono.Build(provider.WaveFormat.SampleRate);
    }

    private static PcmAudio DecodeWithTool(string tool, Func<string, string[]> args, CancellationToken ct)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"orbit-decode-{Guid.NewGuid():N}.wav");
        try
        {
            var psi = new ProcessStartInfo(tool)
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var a in args(tmp)) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi) ?? throw new InvalidOperationException($"{tool} did not start");
            var stderr = p.StandardError.ReadToEndAsync(ct);
            _ = p.StandardOutput.ReadToEndAsync(ct);
            p.WaitForExitAsync(ct).GetAwaiter().GetResult();
            if (p.ExitCode != 0 || !File.Exists(tmp))
                throw new InvalidOperationException($"{tool} exited with {p.ExitCode}: {stderr.Result.Trim()}");
            return WavFile.Read(tmp);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException($"{tool} not found");
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* best effort */ }
        }
    }

    /// <summary>Downmixes interleaved blocks into a growing mono buffer.</summary>
    private sealed class MonoBuilder(int channels)
    {
        private float[] _data = new float[1 << 20];
        private int _count;
        private readonly float[] _carry = new float[Math.Max(1, channels)];
        private int _carryCount;

        public void Add(ReadOnlySpan<float> interleaved)
        {
            // Blocks may end mid-frame; keep the partial frame for the next call.
            var i = 0;
            if (_carryCount > 0)
            {
                while (_carryCount < channels && i < interleaved.Length) _carry[_carryCount++] = interleaved[i++];
                if (_carryCount < channels) return;
                Push(_carry);
                _carryCount = 0;
            }
            var whole = (interleaved.Length - i) / channels * channels;
            for (var end = i + whole; i < end; i += channels) Push(interleaved.Slice(i, channels));
            while (i < interleaved.Length) _carry[_carryCount++] = interleaved[i++];
        }

        private void Push(ReadOnlySpan<float> frame)
        {
            float sum = 0;
            foreach (var v in frame) sum += v;
            if (_count == _data.Length) Array.Resize(ref _data, _data.Length * 2);
            _data[_count++] = sum / channels;
        }

        public PcmAudio Build(int rate)
        {
            Array.Resize(ref _data, _count);
            return new PcmAudio(_data, rate);
        }
    }
}
