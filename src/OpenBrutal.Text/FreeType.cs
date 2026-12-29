using System.Runtime.InteropServices;
using System.Text;
using OpenBrutal.Interop;

namespace OpenBrutal.Text;

/// <summary>Optional FreeType 2 bridge. Supply a trusted font and native library.</summary>
public static class FreeType
{
    // Public record prefixes through the last field used. C long differs between Win64 and Linux x64.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Face
    {
        public CLong FaceCount, Index, Flags, StyleFlags, GlyphCount;
        public nint Family, Style;
        public int FixedCount;
        public nint Sizes;
        public int MapCount;
        public nint Maps, Data, Finalizer;
        public CLong MinX, MinY, MaxX, MaxY;
        public ushort Units;
        public short Ascender, Descender, Height, MaxWidth, MaxHeight, Underline, Thickness;
        public nint Glyph;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Bitmap
    {
        public uint Rows, Width;
        public int Pitch;
        public nint Buffer;
        public ushort Grays;
        public byte Mode, PaletteMode;
        public nint Palette;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Slot
    {
        public nint Library, Face, Next;
        public uint Index;
        public nint Data, Finalizer;
        public CLong Width, Height, Hx, Hy, Ha, Vx, Vy, Va;
        public CLong LinearX, LinearY, AdvanceX, AdvanceY;
        public uint Format;
        public Bitmap Image;
        public int Left, Top;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Init(out nint library);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Open(nint library, nint data, CLong size, CLong index, out nint face);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Close(nint handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Size(nint face, uint width, uint height);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Load(nint face, CULong character, int flags);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Vector { public CLong X, Y; }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kern(nint face, uint left, uint right, uint mode, out Vector delta);

    public static GlyphSet Rasterize(string libraryPath, ReadOnlySpan<byte> font, string characters, int pixels) =>
        Rasterize(libraryPath, font, characters, pixels, false);

    /// <summary>Optionally cache horizontal kerning for adjacent pairs in the supplied text.</summary>
    public static GlyphSet Rasterize(string libraryPath, ReadOnlySpan<byte> font, string characters, int pixels, bool kerning)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 ||
            !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
            throw new PlatformNotSupportedException("FreeType bindings target Windows and Linux x64.");
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryPath);
        ArgumentException.ThrowIfNullOrEmpty(characters);
        if (font.Length is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(font));
        if (pixels is < 1 or > 512) throw new ArgumentOutOfRangeException(nameof(pixels));
        if (characters.Length > 8192) throw new ArgumentOutOfRangeException(nameof(characters));
        using var module = NativeModule.Load(libraryPath);
        foreach (string export in new[]{"FT_Done_Face","FT_Done_FreeType"})
            if (!module.HasExport(export)) throw new EntryPointNotFoundException(export);
        byte[] storage = font.ToArray();
        var pin = GCHandle.Alloc(storage, GCHandleType.Pinned);
        try
        {
            nint library = 0;
            Check(module.Invoke<Init,int>("FT_Init_FreeType", f => f(out library)), "initialization");
            try
            {
                nint face = 0;
                Check(module.Invoke<Open,int>("FT_New_Memory_Face", f =>
                    f(library, pin.AddrOfPinnedObject(), new CLong(storage.Length), default, out face)), "font load");
                try
                {
                    Check(module.Invoke<Size,int>("FT_Set_Pixel_Sizes", f => f(face, 0, (uint)pixels)), "pixel size");
                    return module.Invoke<Load,GlyphSet>("FT_Load_Char", load => kerning
                        ? module.Invoke<Kern,GlyphSet>("FT_Get_Kerning", kern => ReadGlyphs(face, load, characters, pixels, kern))
                        : ReadGlyphs(face, load, characters, pixels, null));
                }
                finally { module.Invoke<Close,int>("FT_Done_Face", f => f(face)); }
            }
            finally { module.Invoke<Close,int>("FT_Done_FreeType", f => f(library)); }
        }
        finally { pin.Free(); }
    }

    private static void Check(int error, string operation)
    {
        if (error != 0) throw new InvalidDataException($"FreeType {operation} failed (0x{error:X}).");
    }

    private static GlyphSet ReadGlyphs(nint face, Load load, string characters, int pixels, Kern? kern)
    {
        var glyphs = new Dictionary<Rune, GlyphSet.Glyph>();
        var indices = kern is null ? null : new Dictionary<Rune, uint>();
        int remaining = 32 * 1024 * 1024;
        nint slot = Marshal.PtrToStructure<Face>(face).Glyph;
        if (slot == 0) throw new InvalidDataException("Missing glyph slot.");
        foreach (var rune in characters.EnumerateRunes())
        {
            if (glyphs.ContainsKey(rune)) continue;
            const int renderOutline = 4 | 8; // FT_LOAD_RENDER | FT_LOAD_NO_BITMAP
            Check(load(face, new CULong((uint)rune.Value), renderOutline), "glyph load");
            var record = Marshal.PtrToStructure<Slot>(slot);
            if (indices != null) indices.Add(rune, record.Index);
            var image = record.Image;
            if (image.Width > 2048 || image.Rows > 2048) throw new InvalidDataException("Glyph too large.");
            int width = (int)image.Width, rows = (int)image.Rows;
            remaining -= width * rows;
            if (remaining < 0) throw new InvalidDataException("Glyph coverage budget exceeded.");
            var coverage = new byte[width * rows];
            if (coverage.Length != 0)
            {
                if (image.Mode != 2 || image.Grays != 256 || image.Buffer == 0 ||
                    Math.Abs((long)image.Pitch) < width || Math.Abs((long)image.Pitch) > 65536)
                    throw new InvalidDataException("Expected an 8-bit grayscale glyph.");
                // The next load reuses the slot. Copy all rows before continuing.
                for (int row = 0; row < rows; row++)
                    Marshal.Copy(image.Buffer + row * image.Pitch, coverage, row * width, width);
            }
            int advance = checked((int)(record.AdvanceX.Value / 64));
            glyphs.Add(rune, new(width, rows, record.Left, record.Top, advance, coverage));
        }
        if (kern is null) return new GlyphSet(glyphs, pixels);
        var pairs = new Dictionary<(Rune, Rune), int>();
        Rune? previous = null;
        foreach (var rune in characters.EnumerateRunes())
        {
            if (rune.Value is '\r' or '\n') { previous = null; continue; }
            if (previous is Rune left && !pairs.ContainsKey((left, rune)))
            {
                Check(kern(face, indices![left], indices[rune], 0, out var delta), "pair kerning");
                pairs.Add((left, rune), checked((int)(delta.X.Value / 64)));
            }
            previous = rune;
        }
        return new GlyphSet(glyphs, pixels, pairs);
    }
}
