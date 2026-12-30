using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Brutal.Interop;

namespace Brutal.SdlApi.Image;

public static unsafe partial class SdlImage
{
    [LibraryImport("SDL3_image",EntryPoint="IMG_Version")]
    public static partial int Version();

    [LibraryImport("SDL3_image",EntryPoint="IMG_Load")]
    private static partial SdlSurface* LoadFile([MarshalUsing(typeof(InteropStringMarshaller))] string file);

    [LibraryImport("SDL3_image",EntryPoint="IMG_SavePNG")]
    private static partial byte WritePng(SdlSurface* surface,[MarshalUsing(typeof(InteropStringMarshaller))] string file);

    public static SdlSurface* Load(string file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        var surface=LoadFile(file);
        if (surface==null) throw new SdlException(Native.GetError());
        return surface;
    }

    public static void SavePNG(SdlSurface* surface,string file)
    {
        if (surface==null) throw new ArgumentNullException(nameof(surface));
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        if (WritePng(surface,file)==0) throw new SdlException(Native.GetError());
    }
}
