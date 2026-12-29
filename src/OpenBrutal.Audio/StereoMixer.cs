namespace OpenBrutal.Audio;

/// <summary>Single-threaded PCM mixer. All source clips share the output sample rate.</summary>
public sealed class StereoMixer
{
    private sealed class Voice(float[] clip, float left, float right, bool loop)
    {
        public readonly float[] Clip = clip;
        public readonly float Left = left, Right = right;
        public readonly bool Loop = loop;
        public int Position;
    }

    private readonly Dictionary<long, Voice> _voices = [];
    private readonly List<long> _ended = [];
    private long _next;
    public int ActiveVoices => _voices.Count;

    public long Play(ReadOnlySpan<float> mono, float gain = 1, float pan = 0, bool loop = false)
    {
        if (mono.IsEmpty) throw new ArgumentException("Empty clip.", nameof(mono));
        if (!(gain >= 0 && gain <= 1)) throw new ArgumentOutOfRangeException(nameof(gain));
        if (!(pan >= -1 && pan <= 1)) throw new ArgumentOutOfRangeException(nameof(pan));
        foreach (float sample in mono)
            if (!(sample >= -1 && sample <= 1)) throw new ArgumentException("Invalid PCM sample.", nameof(mono));

        long id = checked(++_next);
        _voices.Add(id, new Voice(mono.ToArray(), gain * MathF.Min(1, 1 - pan),
            gain * MathF.Min(1, 1 + pan), loop));
        return id;
    }

    public bool Stop(long id) => _voices.Remove(id);

    /// <summary>Overwrites the output with interleaved left/right frames, clipping after summation.</summary>
    public void Mix(Span<float> stereo)
    {
        if (stereo.Length % 2 != 0) throw new ArgumentException("Incomplete stereo frame.", nameof(stereo));
        stereo.Clear();
        _ended.Clear();
        foreach (var (id, voice) in _voices)
        {
            for (int i = 0; i < stereo.Length; i += 2)
            {
                float sample = voice.Clip[voice.Position++];
                stereo[i] += sample * voice.Left;
                stereo[i + 1] += sample * voice.Right;
                if (voice.Position != voice.Clip.Length) continue;
                if (!voice.Loop) { _ended.Add(id); break; }
                voice.Position = 0;
            }
        }
        foreach (long id in _ended) _voices.Remove(id);
        for (int i = 0; i < stereo.Length; i++) stereo[i] = Math.Clamp(stereo[i], -1, 1);
    }

    public static void WriteWave(Stream output, ReadOnlySpan<float> stereo, int sampleRate)
    {
        if (sampleRate is < 1 or > 384000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (stereo.Length % 2 != 0) throw new ArgumentException("Incomplete stereo frame.", nameof(stereo));
        int bytes = checked(stereo.Length * sizeof(short));
        foreach (float sample in stereo)
            if (!float.IsFinite(sample)) throw new ArgumentException("Invalid PCM sample.", nameof(stereo));
        using var writer = new BinaryWriter(output, System.Text.Encoding.ASCII, leaveOpen: true);
        writer.Write("RIFF"u8);
        writer.Write(checked(36 + bytes));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 4);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);
        foreach (float sample in stereo)
            writer.Write((short)Math.Clamp(MathF.Round(sample * 32768), short.MinValue, short.MaxValue));
    }
}
