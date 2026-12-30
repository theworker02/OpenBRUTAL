using System.Buffers.Binary;
using OpenBrutal.Graphics;
internal static class KtxBgrTests
{
    private static byte[] Fixture(bool little, int channels, int width, uint internalFormat)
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
                    int value = seed + (y * w + x) * 4;
                    bytes.Add((byte)(value + 1));
                    bytes.Add((byte)(value + 2));
                    bytes.Add((byte)(value + 3));
                    if (channels == 4) bytes.Add((byte)(value + 4));
                }
                for (int p = w * channels; p < stride; p++) bytes.Add(0xA5);
            }
        }
        uint format = channels == 3 ? 0x80E0u : 0x80E1u;
        Word(0x04030201); Word(0x1401); Word(1); Word(format); Word(internalFormat); Word(format);
        Word((uint)width); Word(2); Word(0); Word(0); Word(1); Word(2); Word(0);
        Level(width, 2, 1); Level(Math.Max(1, width >> 1), 1, 100);
        return bytes.ToArray();
    }
    private static void Pixels(ReadOnlySpan<byte> rgba, int width, int height, int channels, int seed)
    {
        if (rgba.Length != width * height * 4) throw new Exception("Wrong BGR KTX output size.");
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int p = (y * width + x) * 4, value = seed + p;
            if (rgba[p] != value + 3 || rgba[p + 1] != value + 2 || rgba[p + 2] != value + 1 ||
                rgba[p + 3] != (channels == 4 ? value + 4 : 255))
                throw new Exception("Wrong BGR KTX pixel.");
        }
    }
    public static void Run()
    {
        foreach (bool little in new[] { true, false })
        foreach (int channels in new[] { 3, 4 })
        foreach (uint internalFormat in channels == 3
            ? new uint[] { 0x1907, 0x8051, 0x8C41, 0x80E0 }
            : new uint[] { 0x1908, 0x8058, 0x8C43, 0x80E1 })
        for (int width = 1; width <= 5; width++)
        {
            var texture = KtxTexture.Read(new SlowStream(Fixture(little, channels, width, internalFormat)));
            if (texture.Width != width || texture.Height != 2 || texture.MipCount != 2 ||
                texture.IsSrgb != (internalFormat is 0x8C41 or 0x8C43))
                throw new Exception("Wrong BGR KTX metadata.");
            Pixels(texture.Rgba, width, 2, channels, 1);
            Pixels(texture.GetMipLevel(1).Rgba, Math.Max(1, width >> 1), 1, channels, 100);
        }
        var valid = Fixture(true, 4, 3, 0x8058);
        var bad = (byte[])valid.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(32), 0x1908); Reject(bad);
        bad = (byte[])valid.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(28), 0x822B); Reject(bad);
        bad = (byte[])valid.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(64), 0); Reject(bad);
        Reject(valid[..^1]);
    }
    private static void Reject(byte[] bytes)
    {
        try { KtxTexture.Read(new MemoryStream(bytes)); }
        catch (InvalidDataException) { return; }
        throw new Exception("Malformed BGR KTX was accepted.");
    }
    private sealed class SlowStream : MemoryStream
    {
        public SlowStream(byte[] bytes) : base(bytes) { }
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(1, buffer.Length)]);
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(1, count));
    }
}
