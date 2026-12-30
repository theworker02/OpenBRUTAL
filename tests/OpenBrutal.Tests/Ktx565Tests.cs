using System.Buffers.Binary;
using OpenBrutal.Graphics;

internal static class Ktx565Tests
{
    private static readonly ushort[] Samples = [0xF800, 0x07E0, 0x001F, 0xFFFF, 0x8410, 0x0000, 0x1234];
    private static readonly byte[] Expected = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255, 132, 130, 132, 255, 0, 0, 0, 255, 16, 69, 165, 255];

    private static byte[] Fixture(bool little, int width, uint internalFormat, uint type = 0x8363, uint format = 0x1907)
    {
        var bytes = new List<byte> { 0xAB, 0x4B, 0x54, 0x58, 0x20, 0x31, 0x31, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A };
        void Word(uint value)
        {
            byte[] word = new byte[4];
            if (little) BinaryPrimitives.WriteUInt32LittleEndian(word, value);
            else BinaryPrimitives.WriteUInt32BigEndian(word, value);
            bytes.AddRange(word);
        }
        Word(0x04030201); Word(type); Word(2); Word(format); Word(internalFormat); Word(format);
        Word((uint)width); Word(2); Word(0); Word(0); Word(1); Word(2); Word(0);
        void Level(int w, int h, int seed)
        {
            int stride = (w * 2 + 3) & ~3;
            Word((uint)(stride * h));
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    ushort value = Samples[(seed + y * w + x) % Samples.Length];
                    if (little) { bytes.Add((byte)value); bytes.Add((byte)(value >> 8)); }
                    else { bytes.Add((byte)(value >> 8)); bytes.Add((byte)value); }
                }
                for (int p = w * 2; p < stride; p++) bytes.Add(0xA5);
            }
        }
        Level(width, 2, 0);
        Level(Math.Max(1, width >> 1), 1, 3);
        return bytes.ToArray();
    }
    private static void Pixels(ReadOnlySpan<byte> rgba, int width, int height, int seed, byte[]? expected = null)
    {
        expected ??= Expected;
        if (rgba.Length != width * height * 4) throw new Exception("Wrong packed output size.");
        for (int i = 0; i < width * height; i++)
            if (!rgba.Slice(i * 4, 4).SequenceEqual(expected.AsSpan(((seed + i) % Samples.Length) * 4, 4)))
                throw new Exception("Wrong packed pixel.");
    }
    public static void Run()
    {
        PackedRgba();
        foreach (bool little in new[] { true, false })
        foreach (uint internalFormat in new uint[] { 0x1907, 0x8051, 0x8D62, 0x8C41 })
        for (int width = 1; width <= 5; width++)
        {
            using var input = new TinyReadStream(Fixture(little, width, internalFormat));
            var texture = KtxTexture.Read(input);
            if (texture.Width != width || texture.Height != 2 || texture.MipCount != 2 || texture.IsSrgb != (internalFormat == 0x8C41))
                throw new Exception("Wrong packed texture metadata.");
            Pixels(texture.Rgba, width, 2, 0);
            Pixels(texture.GetMipLevel(1).Rgba, Math.Max(1, width >> 1), 1, 3);
        }
        var valid = Fixture(true, 3, 0x8D62);
        Reject(Mutate(valid, 16, 0x1401));
        Reject(Mutate(valid, 20, 1));
        Reject(Mutate(valid, 24, 0x1908));
        Reject(Mutate(valid, 28, 0x8058));
        Reject(Mutate(valid, 32, 0x1908));
        Reject(Mutate(valid, 64, 0));
        Reject(valid[..^1]);
    }
    private static void PackedRgba()
    {
        byte[] rgba4 = [255, 136, 0, 0, 0, 119, 238, 0, 0, 0, 17, 255, 255, 255, 255, 255, 136, 68, 17, 0, 0, 0, 0, 0, 17, 34, 51, 68];
        byte[] rgb5a1 = [255, 0, 0, 0, 0, 255, 132, 0, 0, 0, 123, 255, 255, 255, 255, 255, 132, 132, 66, 0, 0, 0, 0, 0, 16, 66, 214, 0];
        foreach (bool little in new[] { true, false })
        foreach (uint type in new uint[] { 0x8033, 0x8034 })
        foreach (uint internalFormat in new uint[] { 0x1908, type == 0x8033 ? 0x8056u : 0x8057u })
        for (int width = 1; width <= 5; width++)
        {
            var expected = type == 0x8033 ? rgba4 : rgb5a1;
            using var input = new TinyReadStream(Fixture(little, width, internalFormat, type, 0x1908));
            var texture = KtxTexture.Read(input);
            if (texture.Width != width || texture.Height != 2 || texture.MipCount != 2 || texture.IsSrgb)
                throw new Exception("Wrong packed RGBA texture metadata.");
            Pixels(texture.Rgba, width, 2, 0, expected);
            Pixels(texture.GetMipLevel(1).Rgba, Math.Max(1, width >> 1), 1, 3, expected);
        }
        var valid = Fixture(true, 3, 0x8056, 0x8033, 0x1908);
        Reject(Mutate(valid, 16, 0x1401));
        Reject(Mutate(valid, 20, 1));
        Reject(Mutate(valid, 24, 0x1907));
        Reject(Mutate(valid, 28, 0x8057));
        Reject(Mutate(valid, 32, 0x1907));
        Reject(Mutate(valid, 64, 0));
        Reject(valid[..^1]);
        var valid5551 = Fixture(true, 3, 0x8057, 0x8034, 0x1908);
        Reject(Mutate(valid5551, 28, 0x8056));
    }
    private static byte[] Mutate(byte[] source, int offset, uint value)
    {
        var copy = (byte[])source.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(offset), value);
        return copy;
    }
    private static void Reject(byte[] bytes)
    {
        try { KtxTexture.Read(new MemoryStream(bytes)); }
        catch (InvalidDataException) { return; }
        throw new Exception("Malformed packed KTX was accepted.");
    }
    private sealed class TinyReadStream : MemoryStream
    {
        public TinyReadStream(byte[] data) : base(data) { }
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 1)]);
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));
    }
}
