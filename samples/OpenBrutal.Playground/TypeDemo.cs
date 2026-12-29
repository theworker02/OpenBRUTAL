using System.Buffers.Binary;
using OpenBrutal.Graphics;
using OpenBrutal.Scripting;
using OpenBrutal.Text;

internal static class TypeDemo
{
    public static void Run(string scriptPath, string fontPath, string destination, bool paragraph = false)
    {
        const string word = "OpenBRUTAL";
        const int width = 1440, height = 640, size = 164;
        const uint ink = 0x080f1bff, paper = 0xf4f7faff, accent = 0xff632bff, muted = 0x93adc2ff;
        var library = Environment.GetEnvironmentVariable("OPENBRUTAL_FREETYPE");
        if (string.IsNullOrEmpty(library))
        {
            if (!OperatingSystem.IsLinux()) throw new InvalidOperationException("Set OPENBRUTAL_FREETYPE to a trusted FreeType 2 library path.");
            library = "libfreetype.so.6";
        }
        using var file = File.OpenRead(fontPath);
        if (file.Length is < 1 or > 64 * 1024 * 1024) throw new InvalidDataException("Expected 1 byte to 64 MiB of font data.");
        var font = new byte[(int)file.Length];
        file.ReadExactly(font);
        if (paragraph)
        {
            ParagraphDemo.Run(scriptPath, library, font, destination);
            return;
        }
        var glyphs = FreeType.Rasterize(library, font, word, size);
        const string sample = "Aa Bb Cc Dd Ee Ff Gg Hh Ii Jj Kk Ll Mm";
        const string digits = "0123456789";
        var small = FreeType.Rasterize(library, font, sample + digits, 38);
        var rule = BrutalScript.Parse(File.ReadAllText(scriptPath), new HostFunction("advance", 1, values =>
        {
            double i = values[0];
            if (i < 0 || i >= word.Length || Math.Truncate(i) != i)
                throw new ArgumentOutOfRangeException(nameof(values), "Expected a valid glyph index.");
            return glyphs.Measure(word.AsSpan((int)i, 1));
        }));
        var inputs = new Dictionary<string,double>
        {
            ["index"] = 0, ["width"] = width, ["count"] = word.Length, ["tracking"] = 4
        };
        byte[] rgba = new byte[width * height * 4];
        void Rect(int x, int y, int w, int h, uint color)
        {
            for (int py = y; py < y+h; py++)
            for (int px = x; px < x+w; px++)
                BinaryPrimitives.WriteUInt32BigEndian(rgba.AsSpan((py * width + px) * 4), color);
        }
        void Label(int x, int y, string text, uint color) => PixelFont.Draw(rgba,width,height,x,y,text,color,2);
        Rect(0,0,width,height,ink);
        Rect(68,54,14,14,accent);
        Label(98,54,"OPENBRUTAL / TYPE LAB", paper);
        Label(1096,54,"GLYPH METRICS / 164 PX",muted);
        Rect(68,104,1304,1,0x314157ff);
        const int baseline = 337;
        Rect(68,baseline,1304,1,0x394a5bff);
        for (int i = 0; i < word.Length; i++)
        {
            inputs["index"] = i;
            int x = checked((int)rule.RunNamed(inputs));
            int advance = glyphs.Draw(rgba,width,height,x,baseline,word.AsSpan(i,1), i < 4 ? paper : accent);
            if (x >= 0 && (long)x+advance <= width && advance >= 6)
            {
                Rect(x,408,advance-4,2,0x49637bff);
                Rect(x,403,2,12,muted);
                Label(x,431,advance.ToString(System.Globalization.CultureInfo.InvariantCulture),muted);
            }
        }
        Rect(68,490,1304,1,0x314157ff);
        Label(68,524,"LETTER PAIRS",accent);
        Label(1096,524,"FIGURES",accent);
        small.Draw(rgba,width,height,68,595,sample,paper);
        small.Draw(rgba,width,height,1096,595,digits,paper);
        using var image = File.Open(destination, FileMode.CreateNew, FileAccess.Write);
        SceneAssetLoader.WritePng(image, new TextureData(width,height,rgba));
        Console.WriteLine($"Rendered {word.Length} script-positioned glyphs to {destination}");
    }
}
