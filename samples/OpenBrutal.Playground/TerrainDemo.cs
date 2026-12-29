using System.Buffers.Binary;
using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Scripting;

internal static class TerrainDemo
{
    public static void Run(string scriptPath, string output, int? level, bool color)
    {
        const int size = 512;
        if (level is < 0 or > 9) throw new ArgumentOutOfRangeException(nameof(level), "Expected mip level 0 through 9.");
        var program = BrutalScript.Parse(File.ReadAllText(scriptPath));
        var pixels = new byte[size * size * 4];
        double[] inputs = new double[2];
        Vector3[] palette = [new(8,20,40), new(12,69,91), new(18,141,151),
            new(127,215,192), new(255,224,150), new(255,100,53)];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            inputs[0] = (x + .5) / size;
            inputs[1] = (y + .5) / size;
            double value = program.Run(inputs);
            int offset = (y * size + x) * 4;
            if (color)
            {
                if (value < 0 || value > uint.MaxValue || value != Math.Truncate(value))
                    throw new ArgumentException($"Expected a packed RGBA32 integer at ({x}, {y}).");
                BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan(offset), (uint)value);
                continue;
            }
            if (value is < 0 or > 1) throw new ArgumentException($"Expected 0 to 1 at ({x}, {y}).");
            float t = (float)value * (palette.Length - 1);
            int band = Math.Min((int)t, palette.Length - 2);
            var rgb = Vector3.Lerp(palette[band], palette[band+1], t-band);
            pixels[offset] = (byte)MathF.Round(rgb.X);
            pixels[offset+1] = (byte)MathF.Round(rgb.Y);
            pixels[offset+2] = (byte)MathF.Round(rgb.Z);
            pixels[offset+3] = 255;
        }
        var texture = new TextureData(size, size, pixels, srgb: color).WithMipmaps();
        var result = level.HasValue ? texture.GetMipLevel(level.Value) : color ? texture : Preview(texture);
        using var file = File.Open(output, FileMode.CreateNew, FileAccess.Write);
        SceneAssetLoader.WritePng(file, result);
        Console.WriteLine($"{texture.MipCount} levels, {texture.ByteLength} bytes.");
    }

    private static TextureData Preview(TextureData source)
    {
        const int width = 1200, height = 768;
        const uint ink = 0x081321ff, paper = 0xf0f6faff, accent = 0xff793eff, muted = 0x9cb5caff;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i += 4)
            BinaryPrimitives.WriteUInt32BigEndian(rgba.AsSpan(i), ink);
        void Label(int x, int y, string text, uint color, int scale = 2) =>
            PixelFont.Draw(rgba, width, height, x, y, text, color, scale);
        void Panel(int x, int y, int size, int level)
        {
            var mip = source.GetMipLevel(level);
            Label(x, y - 26, $"L{level} / {mip.Width} X {mip.Height}", muted);
            for (int row = 0; row < size; row++)
            for (int col = 0; col < size; col++)
            {
                int sample = (row * mip.Height / size) * mip.Width + col * mip.Width / size;
                mip.Rgba.Slice(sample * 4, 4).CopyTo(rgba.AsSpan(((row+y)*width+x+col)*4));
            }
        }
        Label(64, 36, "OPENBRUTAL / TEXTURE LAB", accent);
        Label(64, 72, "TERRAIN", paper, 4);
        Label(830, 80, "PROCEDURAL MAP / RGBA8", muted);
        Panel(64, 166, 512, 0);
        Panel(624, 166, 232, 2);
        Panel(904, 166, 232, 3);
        Panel(624, 446, 232, 4);
        Panel(904, 446, 232, 6);
        Label(64, 716, "TERRAIN.OBR", accent);
        Label(624, 716, "MIP LEVELS / ENLARGED FOR COMPARISON", paper);
        return new(width, height, rgba);
    }
}
