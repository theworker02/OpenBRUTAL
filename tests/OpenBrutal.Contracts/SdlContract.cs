using System.Runtime.InteropServices;
using Brutal.SdlApi;

static partial class Checks
{
    private static unsafe void SdlContract()
    {
        Require(sizeof(SdlEvent)==128 && sizeof(SdlFRect)==16 &&
            Marshal.OffsetOf<SdlKeyboardEvent>("scancode")==24,"SDL3 event layout");
        Throws<InvalidOperationException>(()=>Sdl.Events.PollEvent(out _));
        if (Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_SDL3")!="1")
        {
            Console.WriteLine("SDL3 native test skipped. Set OPENBRUTAL_REQUIRE_SDL3=1 to require it.");
            return;
        }
        for (int i=0;i<2;i++)
        {
            Sdl.Init.Initialize(SdlInitFlags.Video);
            try
            {
                using var window=Sdl.Video.CreateWindow("OpenBRUTAL · Δ",64,48,SdlWindowFlags.Hidden);
                Require(window.GetSize(out int w,out int h) && w==64 && h==48,"window size");
                Require(window.GetTitle()=="OpenBRUTAL · Δ","UTF-8 title");
                Require(window.SetTitle("音符") && window.GetTitle()=="音符","title roundtrip");
                using var renderer=window.CreateRenderer(i==0 ? "software" : null);
                Require(Sdl.Render.SetRenderDrawColor(renderer,0,0,0,255) && Sdl.Render.RenderClear(renderer),"clear");
                SdlFRect rect=new(){ x=4,y=4,w=12,h=12 };
                Require(Sdl.Render.SetRenderDrawColor(renderer,42,70,201,255) &&
                    Sdl.Render.RenderFillRect(renderer,&rect),"fill");
                Require(Sdl.Render.RenderDebugText(renderer,2,22,"SDL3"),"debug text");
                Require(Sdl.Render.ReadPixel(renderer,7,6)==(42,70,201,255),"rectangle color");
                Require(Sdl.Render.ReadPixel(renderer,1,1)==(0,0,0,255),"background color");
                Require(Sdl.Render.RenderPresent(renderer),"present");
                while (Sdl.Events.PollEvent(out _)) { }
                SdlEvent key=new(){key=new(){type=SdlEventType.KeyDown,scancode=SdlScancode.Escape,down=1}};
                Require(Sdl.Events.PushEvent(&key),"event push");
                bool escape=false;
                while (Sdl.Events.PollEvent(out var ev))
                    escape|=ev.type==SdlEventType.KeyDown && ev.key.scancode==SdlScancode.Escape;
                Require(escape,"keyboard event");
                Throws<InvalidOperationException>(()=>Task.Run(()=>Sdl.Render.RenderClear(renderer)).GetAwaiter().GetResult());
                window.Dispose();
                Throws<ObjectDisposedException>(()=>Sdl.Render.RenderPresent(renderer));
                using var another=Sdl.Video.CreateWindow("reuse",32,32,SdlWindowFlags.Hidden);
                window.Dispose();
                using var live=Sdl.Render.CreateRenderer(another,"software");
                Require(Sdl.Render.RenderClear(live),"stale window disposal");
            }
            finally { Sdl.Init.Quit(); }
        }
        Console.WriteLine("SDL3 native rendering, pixel readback, event and lifetime contracts passed.");
    }
}
