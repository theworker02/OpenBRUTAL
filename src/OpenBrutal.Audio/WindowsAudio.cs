using System.Runtime.InteropServices;

namespace OpenBrutal.Audio;

/// <summary>Optional synchronous playback for short clips through the Windows multimedia API.</summary>
public static class WindowsAudio
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint SamplesPerSecond, BytesPerSecond;
        public ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    [DllImport("winmm.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint waveOutOpen(nint handle, uint device, in WaveFormat format,
        nuint callback, nuint instance, uint flags);

    [DllImport("winmm.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySoundW([In] byte[] bytes, nint module, uint flags);

    /// <summary>Query stereo PCM16 support without opening a device or starting playback.</summary>
    public static bool Supports(int sampleRate)
    {
        if (sampleRate is < 1 or > 384000) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (!OperatingSystem.IsWindows()) return false;
        const uint mapper = uint.MaxValue, query = 1;
        var format = new WaveFormat
        {
            Tag = 1, Channels = 2, SamplesPerSecond = (uint)sampleRate,
            BytesPerSecond = (uint)sampleRate * 4, BlockAlign = 4, BitsPerSample = 16
        };
        try { return waveOutOpen(0, mapper, in format, 0, 0, query) == 0; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    /// <summary>Play on the calling thread. No device volume or mute settings are changed.</summary>
    public static bool TryPlay(ReadOnlySpan<float> stereo, int sampleRate)
    {
        if (stereo.Length is 0 or > 16_000_000 || stereo.Length % 2 != 0)
            throw new ArgumentException("Expected 1 to 8,000,000 complete frames.", nameof(stereo));
        if (!Supports(sampleRate)) return false;
        using var memory = new MemoryStream();
        StereoMixer.WriteWave(memory, stereo, sampleRate);
        // Re-encode to a known layout. Synchronous playback keeps the marshalled array alive until return.
        const uint memorySource = 4, noDefault = 2, noStop = 16;
        try { return PlaySoundW(memory.GetBuffer(), 0, memorySource | noDefault | noStop); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }
}
