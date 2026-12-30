using System.Buffers.Binary;
using OpenBrutal.Graphics;
internal static class KtxLegacyTests
{
    private static byte[] Fixture(bool little, uint format, int width, bool sized)
    {
        int channels = format == 0x190A ? 2 : 1;
        var bytes = new List<byte> { 0xAB, 0x4B, 0x54, 0x58, 0x20, 0x31, 0x31, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A };
        void Word(uint value)
        {
            byte[] word = new byte[4];
            if (little) BinaryPrimitives.WriteUInt32LittleEndian(word, value);
            else BinaryPrimitives.WriteUInt32BigEndian(word, value);
            bytes.AddRange(word);
        }
        void Level(int w, int h, int seed)
        {
            int stride = (w * channels + 3) & ~3;
            Word((uint)(stride * h));
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int value = seed + (y * w + x) * 3;
                    bytes.Add((byte)value);
                    if (channels == 2) bytes.Add((byte)(value + 1));
                }
                for (int p = w * channels; p < stride; p++) bytes.Add(0xA5);
            }
        }
        uint internalFormat = sized ? format switch { 0x1906 => 0x803C, 0x1909 => 0x8040, 0x190A => 0x8045, _ => throw new Exception() } : format;
        Word(0x04030201); Word(0x1401); Word(1); Word(format); Word(internalFormat); Word(format);
        Word((uint)width); Word(2); Word(0); Word(0); Word(1); Word(2); Word(0);
        Level(width, 2, 1); Level(Math.Max(1, width >> 1), 1, 100);
        return bytes.ToArray();
    }
    private static void Pixels(ReadOnlySpan<byte> rgba, int width, int height, uint format, int seed)
    {
        if (rgba.Length != width * height * 4) throw new Exception("Wrong legacy KTX output size.");
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int p = (y * width + x) * 4, value = seed + (y * width + x) * 3;
            int luminance = format == 0x1906 ? 0 : value;
            int alpha = format == 0x1906 ? value : format == 0x190A ? value + 1 : 255;
            if (rgba[p] != luminance || rgba[p + 1] != luminance || rgba[p + 2] != luminance || rgba[p + 3] != alpha)
                throw new Exception("Wrong legacy KTX pixel.");
        }
    }
    public static void Run()
    {
        foreach (bool little in new[] { true, false })
        foreach (uint format in new[] { 0x1906u, 0x1909u, 0x190Au })
        foreach (bool sized in new[] { false, true })
        for (int width = 1; width <= 5; width++)
        {
            var texture = KtxTexture.Read(new MemoryStream(Fixture(little, format, width, sized)));
            if (texture.Width != width || texture.Height != 2 || texture.MipCount != 2 || texture.IsSrgb)
                throw new Exception("Wrong legacy KTX texture metadata.");
            Pixels(texture.Rgba, width, 2, format, 1);
            Pixels(texture.GetMipLevel(1).Rgba, Math.Max(1, width >> 1), 1, format, 100);
        }
        foreach (var (format, correct) in new[] { (0x1906u, 0x803Cu), (0x1909u, 0x8040u), (0x190Au, 0x8045u) })
        foreach (uint internalFormat in new[] { 0x803Cu, 0x8040u, 0x8045u })
        {
            if (internalFormat == correct) continue;
            var mismatched = Fixture(true, format, 3, true);
            BinaryPrimitives.WriteUInt32LittleEndian(mismatched.AsSpan(28), internalFormat);
            Reject(mismatched);
        }
        var valid = Fixture(true, 0x1909, 3, true);
        var bad = (byte[])valid.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(28), 0x822B); Reject(bad);
        bad = (byte[])valid.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(32), 0x8227); Reject(bad);
        bad = (byte[])valid.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(64), 6); Reject(bad);
        Reject(valid[..^1]);
    }
    private static void Reject(byte[] bytes)
    {
        try { KtxTexture.Read(new MemoryStream(bytes)); }
        catch (InvalidDataException) { return; }
        throw new Exception("Malformed legacy KTX was accepted.");
    }
}
