using System.Buffers.Binary;
using OpenBrutal.Graphics;

static class KtxRgbTests
{
    private static void Check(bool value)
    {
        if (!value) throw new Exception("RGB KTX assertion failed.");
    }
    private static byte[] Fixture(bool little, uint internalFormat, int width)
    {
        var bytes = new List<byte> { 0xAB, 0x4B, 0x54, 0x58, 0x20, 0x31, 0x31, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A };
        void Word(uint value)
        {
            Span<byte> word = stackalloc byte[4];
            if (little) BinaryPrimitives.WriteUInt32LittleEndian(word, value);
            else BinaryPrimitives.WriteUInt32BigEndian(word, value);
            bytes.AddRange(word.ToArray());
        }
        void Level(int w, int h, int seed)
        {
            int stride = (w * 3 + 3) & ~3;
            Word((uint)(stride * h));
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int value = seed + (y * w + x) * 3;
                    bytes.Add((byte)value); bytes.Add((byte)(value + 1)); bytes.Add((byte)(value + 2));
                }
                for (int p = w * 3; p < stride; p++) bytes.Add(0xA5);
            }
        }
        Word(0x04030201); Word(0x1401); Word(1); Word(0x1907); Word(internalFormat); Word(0x1907);
        Word((uint)width); Word(2); Word(0); Word(0); Word(1); Word(2); Word(0);
        Level(width, 2, 1); Level(Math.Max(1, width >> 1), 1, 100);
        return bytes.ToArray();
    }
    private static void Pixels(ReadOnlySpan<byte> rgba, int width, int height, int seed)
    {
        Check(rgba.Length == width * height * 4);
        for (int i = 0; i < width * height; i++)
        {
            int value = seed + i * 3, p = i * 4;
            Check(rgba[p] == value && rgba[p + 1] == value + 1 && rgba[p + 2] == value + 2 && rgba[p + 3] == 255);
        }
    }
    public static void Run()
    {
        foreach (bool little in new[] { true, false })
        foreach (uint format in new uint[] { 0x1907, 0x8051, 0x8C41 })
        for (int width = 1; width <= 4; width++)
        {
            var texture = KtxTexture.Read(new SlowStream(Fixture(little, format, width)));
            Check(texture.Width == width && texture.Height == 2 && texture.MipCount == 2 && texture.IsSrgb == (format == 0x8C41));
            Pixels(texture.Rgba, width, 2, 1);
            Pixels(texture.GetMipLevel(1).Rgba, Math.Max(1, width >> 1), 1, 100);
        }
        var valid = Fixture(true, 0x8051, 3);
        var bad = (byte[])valid.Clone(); bad[64] = 0; Reject(bad);
        bad = (byte[])valid.Clone(); bad[32] = 8; Reject(bad);
        bad = (byte[])valid.Clone(); bad[28] = 0x58; bad[29] = 0x80; Reject(bad);
        Reject(valid[..^1]);
    }
    private static void Reject(byte[] bytes)
    {
        try { KtxTexture.Read(new MemoryStream(bytes)); }
        catch (InvalidDataException) { return; }
        throw new Exception("Malformed RGB KTX was accepted.");
    }
    private sealed class SlowStream : MemoryStream
    {
        public SlowStream(byte[] bytes) : base(bytes) { }
        public override bool CanSeek => false;
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(1, buffer.Length)]);
    }
}
