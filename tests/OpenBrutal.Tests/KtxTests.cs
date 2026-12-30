using System.Buffers.Binary;
using OpenBrutal.Graphics;
static class KtxTests
{
    private static readonly byte[] BasePixels = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];
    private static readonly byte[] MipPixels = [17, 18, 19, 20];
    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("KTX assertion failed.");
    }
    private static byte[] Fixture(bool little, bool srgb, uint levels)
    {
        var bytes = new List<byte> { 0xAB, 0x4B, 0x54, 0x58, 0x20, 0x31, 0x31, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A };
        void Word(uint value)
        {
            Span<byte> word = stackalloc byte[4];
            if (little) BinaryPrimitives.WriteUInt32LittleEndian(word, value);
            else BinaryPrimitives.WriteUInt32BigEndian(word, value);
            bytes.AddRange(word.ToArray());
        }
        Word(0x04030201); Word(0x1401); Word(1); Word(0x1908);
        Word(srgb ? 0x8C43u : 0x8058u); Word(0x1908); Word(2); Word(2);
        Word(0); Word(0); Word(1); Word(levels); Word(8);
        Word(3); bytes.AddRange([0x6B, 0, 0x76, 0]);
        Word(16); bytes.AddRange(BasePixels);
        if (levels == 2) { Word(4); bytes.AddRange(MipPixels); }
        return bytes.ToArray();
    }
    public static void Run()
    {
        KtxRgbTests.Run();
        KtxRgTests.Run();
        KtxBgrTests.Run();
        KtxLegacyTests.Run();
        Ktx565Tests.Run();

        foreach (bool little in new[] { true, false })
        foreach (bool srgb in new[] { true, false })
        {
            var texture = KtxTexture.Read(new SlowStream(Fixture(little, srgb, 2)));
            Check(texture.Width == 2 && texture.Height == 2 && texture.MipCount == 2 && texture.IsSrgb == srgb);
            Check(texture.Rgba.SequenceEqual(BasePixels));
            Check(texture.GetMipLevel(1).Rgba.SequenceEqual(MipPixels));
        }
        var generated = KtxTexture.Read(new MemoryStream(Fixture(true, false, 0)));
        var expected = new TextureData(2, 2, BasePixels).WithMipmaps();
        Check(generated.MipCount == 2 && generated.GetMipLevel(1).Rgba.SequenceEqual(expected.GetMipLevel(1).Rgba));
        Check(KtxTexture.Read(new MemoryStream(Fixture(true, true, 1))).MipCount == 1);
        var valid = Fixture(true, false, 2);
        foreach (var (offset, value) in new (int, byte)[] { (0, 0), (12, 0), (16, 0), (36, 0), (40, 0), (44, 1), (48, 1), (52, 6), (56, 3), (60, 9), (64, 255), (69, 1), (71, 1), (72, 15), (92, 3) })
        {
            var bad = (byte[])valid.Clone(); bad[offset] = value; Reject(bad);
        }
        Reject(valid[..^1]);
        Reject(valid[..63]);
    }
    private static void Reject(byte[] bytes)
    {
        try { KtxTexture.Read(new MemoryStream(bytes)); }
        catch (InvalidDataException) { return; }
        throw new Exception("Malformed KTX was accepted.");
    }
    private sealed class SlowStream : MemoryStream
    {
        public SlowStream(byte[] bytes) : base(bytes) { }
        public override bool CanSeek => false;
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(1, buffer.Length)]);
    }
}
