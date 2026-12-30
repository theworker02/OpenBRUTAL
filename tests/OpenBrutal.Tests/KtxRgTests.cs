using System.Buffers.Binary;
using OpenBrutal.Graphics;
internal static class KtxRgTests
{
    private static byte[] Fixture(bool little, int channels, int width, bool sized)
    {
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
        uint format = channels == 1 ? 0x1903u : 0x8227u;
        uint internalFormat = sized ? (channels == 1 ? 0x8229u : 0x822Bu) : format;
        Word(0x04030201); Word(0x1401); Word(1); Word(format); Word(internalFormat); Word(format);
        Word((uint)width); Word(2); Word(0); Word(0); Word(1); Word(2); Word(0);
        Level(width, 2, 1); Level(Math.Max(1, width >> 1), 1, 100);
        return bytes.ToArray();
    }
    private static void Pixels(ReadOnlySpan<byte> rgba, int width, int height, int channels, int seed)
    {
        if (rgba.Length != width * height * 4) throw new Exception("Wrong RG KTX output size.");
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int p = (y * width + x) * 4, value = seed + (y * width + x) * 3;
            if (rgba[p] != value || rgba[p + 1] != (channels == 2 ? value + 1 : 0) ||
                rgba[p + 2] != 0 || rgba[p + 3] != 255)
                throw new Exception("Wrong RG KTX pixel.");
        }
    }
    public static void Run()
    {
        foreach (bool little in new[] { true, false })
        foreach (int channels in new[] { 1, 2 })
        foreach (bool sized in new[] { false, true })
        for (int width = 1; width <= 5; width++)
        {
            var texture = KtxTexture.Read(new MemoryStream(Fixture(little, channels, width, sized)));
            if (texture.Width != width || texture.Height != 2 || texture.MipCount != 2 || texture.IsSrgb)
                throw new Exception("Wrong RG KTX texture metadata.");
            Pixels(texture.Rgba, width, 2, channels, 1);
            Pixels(texture.GetMipLevel(1).Rgba, Math.Max(1, width >> 1), 1, channels, 100);
        }
        var valid = Fixture(true, 1, 3, true);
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
        throw new Exception("Malformed RG KTX was accepted.");
    }
}
