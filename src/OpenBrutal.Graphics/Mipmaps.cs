using OpenBrutal.Shared;

namespace OpenBrutal.Graphics;

public sealed partial class TextureData
{
    private readonly TextureData? _next;
    public int MipCount { get; } = 1;
    public int ByteLength { get; }

    private TextureData(int width, int height, byte[] owned, TextureData? next, bool srgb, byte intent)
    {
        Width = width;
        Height = height;
        IsSrgb = srgb;
        RenderingIntent = intent;
        pixels = owned;
        _next = next;
        MipCount = 1 + (next?.MipCount ?? 0);
        ByteLength = checked(owned.Length + (next?.ByteLength ?? 0));
    }

    internal static TextureData FromArchive(int width, int height, byte[][] levels, bool srgb, byte intent)
    {
        TextureData? next = null;
        for (int i = levels.Length - 1; i >= 0; i--)
            next = new TextureData(Math.Max(1, width >> i), Math.Max(1, height >> i), levels[i], next, srgb, intent);
        return next!;
    }

    /// <summary>Return the selected level with its remaining smaller levels. Zero is the original image.</summary>
    public TextureData GetMipLevel(int level)
    {
        if ((uint)level >= (uint)MipCount) throw new ArgumentOutOfRangeException(nameof(level));
        var image = this;
        for (int i = 0; i < level; i++) image = image._next!;
        return image;
    }

    /// <summary>Convert a linear RGBA8 image to sRGB for display, preserving alpha and the mip chain.</summary>
    public TextureData ToSrgb()
    {
        if (IsSrgb) return this;
        var output = (byte[])pixels.Clone();
        Span<byte> lut = stackalloc byte[256];
        for (int i=0; i<lut.Length; i++) lut[i] = Srgb.Encode(i/255d);
        for (int i=0; i<output.Length; i+=4)
        {
            output[i] = lut[output[i]];
            output[i+1] = lut[output[i+1]];
            output[i+2] = lut[output[i+2]];
        }
        return new(Width,Height,output,_next?.ToSrgb(),true,0);
    }

    /// <summary>Build all levels to 1x1. Filter straight-alpha RGBA8 in linear light.</summary>
    public TextureData WithMipmaps() => _next != null || (Width == 1 && Height == 1)
        ? this : Build(Width, Height, pixels);

    private TextureData Build(int w, int h, byte[] source)
    {
        if (w == 1 && h == 1) return new(w, h, source, null, IsSrgb, RenderingIntent);
        int width = Math.Max(1, w / 2), height = Math.Max(1, h / 2);
        var result = new byte[width * height * 4];
        // Measure overlap in integer units. Odd dimensions split edge texels
        // between neighboring footprints instead of dropping a row or column.
        long area = (long)w * h;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int left = x*w, right = left+w, top = y*h, bottom = top+h;
            double r = 0, g = 0, b = 0;
            long alpha = 0;
            for (int sy = top / height; sy * height < bottom; sy++)
            {
                int dy = Math.Min(bottom, (sy+1)*height) - Math.Max(top, sy*height);
                for (int sx = left / width; sx * width < right; sx++)
                {
                    int dx = Math.Min(right, (sx+1)*width) - Math.Max(left, sx*width);
                    int i = (sy*w + sx)*4;
                    long weight = (long)dx * dy * source[i+3];
                    alpha += weight;
                    r += weight * Decode(source[i]);
                    g += weight * Decode(source[i+1]);
                    b += weight * Decode(source[i+2]);
                }
            }
            int j = (y*width+x)*4;
            result[j+3] = (byte)((alpha + area/2) / area);
            if (result[j+3] == 0) continue;
            result[j] = Encode(r / alpha);
            result[j+1] = Encode(g / alpha);
            result[j+2] = Encode(b / alpha);
        }
        return new(w, h, source, Build(width, height, result), IsSrgb, RenderingIntent);

        double Decode(byte value) => IsSrgb ? Srgb.Decode(value) : value;
        byte Encode(double value) => IsSrgb ? Srgb.Encode(value) : (byte)Math.Floor(value + .5);
    }
}
