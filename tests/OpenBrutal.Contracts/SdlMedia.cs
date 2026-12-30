using System.Runtime.InteropServices;
using Brutal.SdlApi;
using Brutal.SdlApi.Image;
using Brutal.SdlApi.Ttf;

static partial class Checks
{
    private static unsafe void SdlMedia()
    {
        Require(sizeof(SdlColor)==4 && Marshal.OffsetOf<SdlSurface>("format")==4 &&
            Marshal.OffsetOf<SdlSurface>("pitch")==16,"surface layout");
        if (Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_SDL3_MEDIA")!="1")
        {
            Console.WriteLine("SDL3 media skipped. Set OPENBRUTAL_REQUIRE_SDL3_MEDIA=1 and OPENBRUTAL_FONT.");
            return;
        }
        string fontPath=Environment.GetEnvironmentVariable("OPENBRUTAL_FONT") ?? throw new Exception("Set OPENBRUTAL_FONT.");
        var directory=Directory.CreateTempSubdirectory("openbrutal-media-");
        string png=Path.Combine(directory.FullName,"café.png"),bmp=Path.Combine(directory.FullName,"text.bmp");
        try
        {
            Require(SdlImage.Version()>=3002000 && SdlTtf.Version()>=3002000,"SDL3 add-on versions");
            Throws<SdlException>(()=>SdlImage.Load(png));
            var source=Sdl.PInvoke.CreateSurface(17,11,SdlPixelFormat.Rgba8888);
            if (source==null) throw new Exception("SDL3 surface creation failed.");
            try
            {
                Require(source->w==17 && source->h==11 && source->pitch>=68 && source->pixels!=null,"native layout");
                Require(Sdl.PInvoke.GetPixelFormatName(source->format)?.Contains("RGBA8888")==true,"pixel format");
                Require(Sdl.PInvoke.WriteSurfacePixel(source,7,9,33,65,129,87)!=0,"native pixel write");
                SdlImage.SavePNG(source,png);
            }
            finally { Sdl.PInvoke.DestroySurface(source); }

            var decoded=SdlImage.Load(png);
            try
            {
                Require(decoded->w==17 && decoded->h==11,"PNG dimensions");
                Require(Sdl.PInvoke.ReadSurfacePixel(decoded,7,9,out var r,out var g,out var b,out var a)!=0 &&
                    (r,g,b,a)==(33,65,129,87),"PNG color and alpha");
            }
            finally { Sdl.PInvoke.DestroySurface(decoded); }

            SdlTtf.Init();
            try
            {
                using var font=SdlTtf.OpenFont(fontPath,24);
                Require(!string.IsNullOrEmpty(SdlTtf.GetFontFamilyName(font)),"font family");
                _=SdlTtf.GetFontStyleName(font);
                Throws<ArgumentOutOfRangeException>(()=>SdlTtf.RenderTextBlended(font,"é",3,default));
                var text=SdlTtf.RenderTextBlended(font,"Café",0,new(){r=255,g=200,b=40,a=255});
                try
                {
                    Require(text->w>0 && text->h>0 && Sdl.PInvoke.SaveBMP(text,bmp)!=0,"font surface");
                    Require(File.ReadAllBytes(bmp).AsSpan().StartsWith("BM"u8),"BMP signature");
                }
                finally { Sdl.PInvoke.DestroySurface(text); }
                font.Dispose();
                Throws<ObjectDisposedException>(()=>SdlTtf.GetFontFamilyName(font));
            }
            finally { SdlTtf.Quit(); }
        }
        finally
        {
            File.Delete(png);
            File.Delete(bmp);
            directory.Delete();
        }
        Console.WriteLine("SDL3_image PNG and SDL3_ttf UTF-8 font contracts passed.");
    }
}
