using System.Text;

namespace OpenBrutal.Text;

public enum TextAlignment { Left, Center, Right }

/// <summary>Offsets are relative to the left edge and first baseline of the paragraph.</summary>
public readonly record struct TextLine(string Text, int Width, int X, int Baseline);

public sealed class TextLayout
{
    private readonly GlyphSet _font;
    public IReadOnlyList<TextLine> Lines { get; }
    public int Height { get; }

    internal TextLayout(GlyphSet font, List<TextLine> lines, int lineHeight)
    {
        _font = font;
        Lines = lines.AsReadOnly();
        Height = checked(lines.Count * lineHeight);
    }

    public void Draw(Span<byte> rgba, int width, int height, int x, int baseline, uint color)
    {
        foreach (var line in Lines)
            _font.Draw(rgba, width, height, checked(x + line.X), checked(baseline + line.Baseline), line.Text, color);
    }
}

public sealed partial class GlyphSet
{
    /// <summary>Wrap on ASCII spaces, splitting oversized words at Unicode scalar boundaries.</summary>
    public TextLayout Layout(string text, int width, int lineHeight, TextAlignment alignment = TextAlignment.Left)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 8192) throw new ArgumentOutOfRangeException(nameof(text));
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (lineHeight <= 0) throw new ArgumentOutOfRangeException(nameof(lineHeight));
        if (!Enum.IsDefined(alignment)) throw new ArgumentOutOfRangeException(nameof(alignment));
        var lines = new List<TextLine>();
        var buffer = new StringBuilder();
        int used = 0;
        Rune? previous = null;
        var space = new Rune(' ');

        void Emit()
        {
            int slack = Math.Max(0, width - used);
            int offset = alignment switch
            {
                TextAlignment.Center => slack / 2,
                TextAlignment.Right => slack,
                _ => 0
            };
            lines.Add(new(buffer.ToString(), used, offset, checked(lines.Count * lineHeight)));
            buffer.Clear();
            used = 0;
            previous = null;
        }

        foreach (string paragraph in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (previous is Rune last)
                {
                    var first = Rune.TryGetRuneAt(word, 0, out var scalar) ? scalar : Rune.ReplacementChar;
                    int gap = checked(Kerning(last, space) + Lookup(space).Advance);
                    if ((long)used + gap + Kerning(space, first) + Measure(word) > width) Emit();
                    else
                    {
                        buffer.Append(' ');
                        used = checked(used + gap);
                        previous = space;
                    }
                }
                foreach (var rune in word.EnumerateRunes())
                {
                    int advance = Lookup(rune).Advance;
                    int offset = previous is Rune left ? Kerning(left, rune) : 0;
                    if (previous.HasValue && (long)used + offset + advance > width)
                    {
                        Emit();
                        offset = 0;
                    }
                    buffer.Append(rune.ToString());
                    used = checked(used + offset + advance);
                    previous = rune;
                }
            }
            Emit();
        }
        return new TextLayout(this, lines, lineHeight);
    }
}
