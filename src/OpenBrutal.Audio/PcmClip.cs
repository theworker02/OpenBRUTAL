using System.Buffers.Binary;

namespace OpenBrutal.Audio;

/// <summary>Owned stereo frames decoded from an uncompressed, little-endian RIFF/WAVE file.</summary>
public sealed class PcmClip
{
    private readonly float[] _samples;
    public int SampleRate { get; }
    public int FrameCount => _samples.Length / 2;
    public ReadOnlySpan<float> Stereo => _samples;
    private PcmClip(int rate, float[] samples) => (SampleRate, _samples) = (rate, samples);

    public float[] ToMono()
    {
        var mono = new float[FrameCount];
        for (int i = 0; i < mono.Length; i++) mono[i] = (_samples[2 * i] + _samples[2 * i + 1]) * .5f;
        return mono;
    }

    private static int U16(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt16LittleEndian(bytes);
    private static int I32(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadInt32LittleEndian(bytes);
    private static float Sample(ReadOnlySpan<byte> data, int width) => width == 1
        ? (data[0] - 128) / 128f : BinaryPrimitives.ReadInt16LittleEndian(data) / 32768f;

    public static PcmClip ReadWave(ReadOnlySpan<byte> file)
    {
        if (file.Length is < 12 or > 32 * 1024 * 1024 || !file.StartsWith("RIFF"u8) ||
            I32(file[4..]) != file.Length - 8 || !file[8..].StartsWith("WAVE"u8))
            throw new InvalidDataException("Invalid or oversized WAVE file.");
        ReadOnlySpan<byte> format = default, data = default;
        bool hasFormat = false, hasData = false;
        for (var rest = file[12..]; !rest.IsEmpty;)
        {
            if (rest.Length < 8) throw new InvalidDataException("Truncated chunk header.");
            int length = I32(rest[4..]);
            if (length < 0 || length > rest.Length - 8 - (length & 1))
                throw new InvalidDataException("Truncated or invalid chunk.");
            if (rest.StartsWith("fmt "u8))
            {
                if (hasFormat) throw new InvalidDataException("Duplicate format chunk.");
                format = rest.Slice(8, length);
                hasFormat = true;
            }
            else if (rest.StartsWith("data"u8))
            {
                if (hasData) throw new InvalidDataException("Duplicate sample chunk.");
                data = rest.Slice(8, length);
                hasData = true;
            }
            rest = rest[(8 + length + (length & 1))..];
        }

        if (!hasData || format.Length is not (16 or 18) || U16(format) != 1 ||
            (format.Length == 18 && U16(format[16..]) != 0))
            throw new InvalidDataException("Expected PCM format and sample data.");
        int channels = U16(format[2..]), rate = I32(format[4..]), bits = U16(format[14..]);
        if (channels is not (1 or 2) || rate is < 1 or > 384000 || bits is not (8 or 16))
            throw new InvalidDataException("Unsupported sample format.");
        int width = bits / 8, stride = channels * width;
        if (U16(format[12..]) != stride || I32(format[8..]) != rate * stride ||
            data.Length % stride != 0 || data.Length / stride > 8_000_000)
            throw new InvalidDataException("Invalid PCM layout or too many frames.");

        var samples = new float[data.Length / stride * 2];
        for (int i = 0; i < samples.Length; i += 2, data = data[stride..])
        {
            samples[i] = Sample(data, width);
            samples[i + 1] = channels == 1 ? samples[i] : Sample(data[width..], width);
        }
        return new PcmClip(rate, samples);
    }
}
