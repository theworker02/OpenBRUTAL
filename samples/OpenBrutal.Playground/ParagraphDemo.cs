using System.Buffers.Binary;
using OpenBrutal.Graphics;
using OpenBrutal.Scripting;
using OpenBrutal.Text;

internal static class ParagraphDemo
{
    public static void Run(string scriptPath, string library, byte[] font, string output)
    {
        const string copy = "A single line can change the rhythm of a whole paragraph.";
        const int width = 1440, height = 840, leading = 92;
        const uint ink = 0x0b1421ff, paper = 0xfff6e6ff, accent = 0xff733eff, muted = 0x9cb2c7ff;
        int[] columns = [680, 920, 1200];
        var glyphs = FreeType.Rasterize(library, font, copy, 74, kerning: true);
        var variants = columns.Select(w => glyphs.Layout(copy, w, leading, TextAlignment.Center)).ToArray();
        var costs = variants.Select((layout, i) =>
            layout.Lines.Average(line => Math.Pow(1 - (double)line.Width / columns[i], 2))).ToArray();
        double choice = BrutalScript.Parse(File.ReadAllText(scriptPath)).Run(costs);
        if (choice < 0 || choice >= variants.Length || choice != Math.Truncate(choice))
            throw new InvalidOperationException("Expected a column index from 0 to 2.");
        int selected = (int)choice;
        var block = variants[selected];
        if (block.Height > 510 || block.Lines.Any(line => line.Width > columns[selected]))
            throw new InvalidOperationException("The selected font does not fit the specimen.");
        byte[] rgba = new byte[width * height * 4];
        void Rect(int x, int y, int w, int h, uint color)
        {
            for (int row = y; row < y + h; row++)
            for (int col = x; col < x + w; col++)
                BinaryPrimitives.WriteUInt32BigEndian(rgba.AsSpan((row * width + col) * 4), color);
        }
        void Label(int x, int y, string text, uint color, int scale = 2) =>
            PixelFont.Draw(rgba, width, height, x, y, text, color, scale);
        Rect(0, 0, width, height, ink);
        Label(72, 54, "OPENBRUTAL / TYPE LAB", accent, 3);
        Label(1130, 58, "02 / LINE BREAKS", muted);
        Rect(72, 110, 1296, 1, 0x314157ff);
        int margin = (width - columns[selected]) / 2;
        foreach (int x in new[] { margin, width - margin })
        {
            Rect(x, 144, 1, 476, 0x243344ff);
            Rect(x - 4, 144, 9, 3, accent);
            Rect(x - 4, 617, 9, 3, accent);
        }
        block.Draw(rgba, width, height, margin, 382 - block.Height / 2 + 70, paper);
        for (int i = 0; i < columns.Length; i++)
        {
            int x = 72 + i * 440;
            uint color = i == selected ? accent : muted;
            Rect(x, 670, 416, 3, i == selected ? accent : 0x314157ff);
            Label(x, 701, $"{columns[i]} PX", color, 3);
            if (i == selected) Label(x + 292, 706, "SELECTED", accent);
            Label(x, 755, FormattableString.Invariant($"{variants[i].Lines.Count} LINES / COST {costs[i]:F4}"), muted);
        }
        using var file = File.Open(output, FileMode.CreateNew, FileAccess.Write);
        SceneAssetLoader.WritePng(file, new TextureData(width, height, rgba));
        Console.WriteLine($"Selected {columns[selected]} px with {block.Lines.Count} lines.");
    }
}
