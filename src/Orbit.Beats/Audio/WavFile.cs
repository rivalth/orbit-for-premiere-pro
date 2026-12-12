using System.Buffers.Binary;
using System.Text;

namespace Orbit.Beats.Audio;

/// <summary>Reads and writes RIFF/WAVE files (PCM 8/16/24/32-bit, IEEE float 32/64, extensible).</summary>
public static class WavFile
{
    private const ushort FormatPcm = 1;
    private const ushort FormatFloat = 3;
    private const ushort FormatExtensible = 0xFFFE;

    public static bool LooksLikeWav(string path)
    {
        Span<byte> head = stackalloc byte[12];
        using var fs = File.OpenRead(path);
        if (fs.ReadAtLeast(head, 12, throwOnEndOfStream: false) < 12) return false;
        var riff = Encoding.ASCII.GetString(head[..4]);
        return riff is "RIFF" or "RF64" && Encoding.ASCII.GetString(head[8..12]) == "WAVE";
    }

    public static PcmAudio Read(string path)
    {
        using var fs = File.OpenRead(path);
        return Read(fs);
    }

    public static PcmAudio Read(Stream stream)
    {
        using var br = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        var riff = new string(br.ReadChars(4));
        br.ReadUInt32();
        if (riff is not ("RIFF" or "RF64") || new string(br.ReadChars(4)) != "WAVE")
            throw new InvalidDataException("Not a WAVE file.");

        ushort format = 0, channels = 0, bits = 0;
        var rate = 0;
        long dataSize64 = -1;
        while (stream.Position + 8 <= stream.Length)
        {
            var id = new string(br.ReadChars(4));
            long size = br.ReadUInt32();
            var next = stream.Position + size + (size & 1);
            switch (id)
            {
                case "ds64":
                    br.ReadUInt64(); // riff size
                    dataSize64 = (long)br.ReadUInt64();
                    break;
                case "fmt ":
                    format = br.ReadUInt16();
                    channels = br.ReadUInt16();
                    rate = br.ReadInt32();
                    br.ReadInt32(); // byte rate
                    br.ReadUInt16(); // block align
                    bits = br.ReadUInt16();
                    if (format == FormatExtensible && size >= 40)
                    {
                        br.ReadUInt16(); // cbSize
                        br.ReadUInt16(); // valid bits
                        br.ReadUInt32(); // channel mask
                        format = br.ReadUInt16(); // first two bytes of the sub-format GUID
                    }
                    break;
                case "data":
                    if (channels == 0) throw new InvalidDataException("WAVE 'data' chunk before 'fmt '.");
                    if (size == 0xFFFFFFFF && dataSize64 >= 0) size = dataSize64;
                    size = Math.Min(size, stream.Length - stream.Position);
                    return Decode(br, size, format, channels, bits, rate);
            }
            if (next > stream.Length) break;
            stream.Position = next;
        }
        throw new InvalidDataException("WAVE file has no audio data.");
    }

    private static PcmAudio Decode(BinaryReader br, long size, ushort format, int channels, int bits, int rate)
    {
        var bytesPer = bits / 8;
        if (bytesPer == 0) throw new InvalidDataException($"Unsupported WAVE bit depth {bits}.");
        var frames = size / (bytesPer * channels);
        if (frames * channels > Array.MaxLength) throw new InvalidDataException("WAVE file is too long.");
        var raw = br.ReadBytes((int)(frames * bytesPer * channels));
        var count = raw.Length / bytesPer;
        var data = new float[count];
        ReadOnlySpan<byte> s = raw;
        switch (format, bits)
        {
            case (FormatPcm, 8):
                for (var i = 0; i < count; i++) data[i] = (s[i] - 128) / 128f;
                break;
            case (FormatPcm, 16):
                for (var i = 0; i < count; i++) data[i] = BinaryPrimitives.ReadInt16LittleEndian(s[(i * 2)..]) / 32768f;
                break;
            case (FormatPcm, 24):
                for (var i = 0; i < count; i++)
                {
                    var o = i * 3;
                    var v = s[o] | (s[o + 1] << 8) | ((sbyte)s[o + 2] << 16);
                    data[i] = v / 8388608f;
                }
                break;
            case (FormatPcm, 32):
                for (var i = 0; i < count; i++) data[i] = BinaryPrimitives.ReadInt32LittleEndian(s[(i * 4)..]) / 2147483648f;
                break;
            case (FormatFloat, 32):
                for (var i = 0; i < count; i++) data[i] = BinaryPrimitives.ReadSingleLittleEndian(s[(i * 4)..]);
                break;
            case (FormatFloat, 64):
                for (var i = 0; i < count; i++) data[i] = (float)BinaryPrimitives.ReadDoubleLittleEndian(s[(i * 8)..]);
                break;
            default:
                throw new InvalidDataException($"Unsupported WAVE format {format} / {bits}-bit.");
        }
        return PcmAudio.FromInterleaved(data, channels, rate);
    }

    /// <summary>Writes 16-bit PCM. <paramref name="channels"/> holds one array per channel, all the same length.</summary>
    public static void Write16(string path, int sampleRate, params float[][] channels)
    {
        var n = channels.Length;
        var frames = channels[0].Length;
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);
        var dataBytes = frames * n * 2;
        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write(FormatPcm);
        bw.Write((ushort)n);
        bw.Write(sampleRate);
        bw.Write(sampleRate * n * 2);
        bw.Write((ushort)(n * 2));
        bw.Write((ushort)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);
        var buffer = new byte[frames * n * 2];
        for (var i = 0; i < frames; i++)
            for (var c = 0; c < n; c++)
            {
                var v = (short)Math.Clamp(MathF.Round(channels[c][i] * 32767f), -32768, 32767);
                BinaryPrimitives.WriteInt16LittleEndian(buffer.AsSpan((i * n + c) * 2), v);
            }
        bw.Write(buffer);
    }
}
