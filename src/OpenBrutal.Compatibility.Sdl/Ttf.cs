using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using Brutal.Interop;

namespace Brutal.SdlApi.Ttf;

[InteropHandle]
public readonly record struct TtfFont(nint Pointer) : IInteropHandle<nint,TtfFont>,IDisposable
{
    internal long Lease { get; init; }
    public bool IsNull() => Pointer==0;
    public void Dispose() => SdlTtf.CloseFont(this);
}

public static unsafe partial class SdlTtf
{
    private static readonly HashSet<TtfFont> Fonts=[];
    private static int owner;
    private static long nextLease;

    [LibraryImport("SDL3_ttf",EntryPoint="TTF_Version")]
    public static partial int Version();

    [LibraryImport("SDL3_ttf",EntryPoint="TTF_Init")]
    private static partial byte Initialize();

    [LibraryImport("SDL3_ttf",EntryPoint="TTF_Quit")]
    private static partial void Shutdown();

    [LibraryImport("SDL3_ttf",EntryPoint="TTF_OpenFont")]
    [return: MarshalUsing(typeof(InteropHandleMarshaller<TtfFont,nint>))]
    private static partial TtfFont Open([MarshalUsing(typeof(InteropStringMarshaller))] string file,float ptsize);

    [LibraryImport("SDL3_ttf",EntryPoint="TTF_CloseFont")]
    private static partial void Close([MarshalUsing(typeof(InteropHandleMarshaller<TtfFont,nint>))] TtfFont font);

    [LibraryImport("SDL3_ttf",EntryPoint="TTF_GetFontFamilyName")]
    [return: MarshalUsing(typeof(InteropNullableStringMarshaller))]
    private static partial string? Family([MarshalUsing(typeof(InteropHandleMarshaller<TtfFont,nint>))] TtfFont font);

    [LibraryImport("SDL3_ttf",EntryPoint="TTF_GetFontStyleName")]
    [return: MarshalUsing(typeof(InteropNullableStringMarshaller))]
    private static partial string? Style([MarshalUsing(typeof(InteropHandleMarshaller<TtfFont,nint>))] TtfFont font);

    [LibraryImport("SDL3_ttf",EntryPoint="TTF_RenderText_Blended")]
    private static partial SdlSurface* Blended([MarshalUsing(typeof(InteropHandleMarshaller<TtfFont,nint>))] TtfFont font,
        [MarshalUsing(typeof(InteropStringMarshaller))] string text,nuint length,SdlColor fg);

    public static void Init()
    {
        if (Interlocked.CompareExchange(ref owner,Environment.CurrentManagedThreadId,0)!=0)
            throw new InvalidOperationException("SDL_ttf is already initialized.");
        try
        {
            if (Initialize()==0) throw new SdlException(Native.GetError());
        }
        catch { Volatile.Write(ref owner,0); throw; }
    }

    private static void CheckThread()
    {
        if (Volatile.Read(ref owner)!=Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Initialize SDL_ttf on the calling thread first.");
    }

    private static TtfFont Live(TtfFont font)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(!Fonts.Contains(font),typeof(TtfFont));
        return font;
    }

    public static TtfFont OpenFont(string file,float ptsize)
    {
        CheckThread();
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        if (!float.IsFinite(ptsize) || ptsize<=0) throw new ArgumentOutOfRangeException(nameof(ptsize));
        var font=Open(file,ptsize);
        if (font.IsNull()) throw new SdlException(Native.GetError());
        font=font with { Lease=++nextLease };
        Fonts.Add(font);
        return font;
    }

    public static string? GetFontFamilyName(TtfFont font) => Family(Live(font));
    public static string? GetFontStyleName(TtfFont font) => Style(Live(font));

    public static SdlSurface* RenderTextBlended(TtfFont font,string text,nuint length,SdlColor fg)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (length>(nuint)Encoding.UTF8.GetByteCount(text))
            throw new ArgumentOutOfRangeException(nameof(length),"Expected a UTF-8 byte count within the input.");
        var surface=Blended(Live(font),text,length,fg);
        if (surface==null) throw new SdlException(Native.GetError());
        return surface;
    }

    public static void CloseFont(TtfFont font)
    {
        if (font.IsNull() || Volatile.Read(ref owner)==0) return;
        CheckThread();
        if (Fonts.Remove(font)) Close(font);
    }

    public static void Quit()
    {
        if (Volatile.Read(ref owner)==0) return;
        CheckThread();
        foreach (var font in Fonts.ToArray()) CloseFont(font);
        Shutdown();
        Volatile.Write(ref owner,0);
    }
}
