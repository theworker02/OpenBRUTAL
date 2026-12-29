using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Platform;
using OpenBrutal.Scripting;

internal sealed class SteeringDemo
{
    private const int Width = 960, Height = 640;
    private const uint Paper = 0xeff5ffff, Muted = 0x8fa5beff, Accent = 0xff642aff, Mint = 0x5be5ccff;
    private readonly byte[] pixels = new byte[Width * Height * 4];
    private readonly Queue<Vector2> trail = new(240);
    private readonly BrutalScript.Session session;
    private Vector2 center, velocity;
    private double speed;
    private int tick;

    public SteeringDemo(string path)
    {
        var program = BrutalScript.Parse(File.ReadAllText(path));
        if (!program.InputNames.SequenceEqual(new[] { "horizontal", "vertical", "brake" }))
            throw new ArgumentException("Expected horizontal, vertical and brake inputs.");
        session = program.CreateSession();
    }

    private void Step(double x, double y, bool brake)
    {
        speed = session.Step([x, y, brake ? 1 : 0]);
        center = new((float)session.GetState("position", 0), (float)session.GetState("position", 1));
        velocity = new((float)session.GetState("velocity", 0), (float)session.GetState("velocity", 1));
        if (center.X is < 0 or >= Width || center.Y is < 0 or >= Height || !float.IsFinite(velocity.LengthSquared()))
            throw new InvalidOperationException("Script returned invalid motion.");
        if (trail.Count == 240) trail.Dequeue();
        trail.Enqueue(center);
        tick++;
    }

    public void Preview(string destination)
    {
        for (int i = 0; i < 240; i++)
        {
            double phase = i * Math.Tau / 288;
            Step(.96 * Math.Cos(phase), -.92 * Math.Cos(phase * 2), false);
        }
        Draw(true);
        using var output = File.Open(destination, FileMode.CreateNew, FileAccess.Write);
        SceneAssetLoader.WritePng(output, new TextureData(Width, Height, pixels));
        Console.WriteLine($"Steering preview: {tick} ticks, {trail.Count} samples.");
    }

    public void Run()
    {
        string path = Environment.GetEnvironmentVariable("OPENBRUTAL_SDL2") ??
            (OperatingSystem.IsLinux() ? "libSDL2-2.0.so.0" :
                throw new InvalidOperationException("Set OPENBRUTAL_SDL2 to the path of a trusted SDL2 library."));
        using var video = new SdlVideo(path);
        using var window = video.CreateWindow("OpenBRUTAL / Steering", Width, Height);
        var held = new HashSet<int>();
        var clock = Stopwatch.StartNew();
        double last = 0, pending = 1;
        while (true)
        {
            while (video.TryPoll(out var e))
            {
                if (e.Kind == InputKind.Quit) return;
                if (e.Window != window.Id) continue;
                if (e.Kind == InputKind.Close || (e.Kind == InputKind.KeyDown && e.Code == 41)) return;
                if (e.Kind == InputKind.FocusLost) held.Clear();
                if (e.Kind == InputKind.KeyUp) held.Remove(e.Code);
                if (e.Kind == InputKind.KeyDown)
                {
                    held.Add(e.Code);
                    if (e.Code == 21 && !e.Repeat) { session.Reset(); tick = 0; trail.Clear(); pending = 1; }
                }
            }
            double now = clock.Elapsed.TotalSeconds;
            pending += Math.Min(6, (now - last) * 60);
            last = now;
            if (pending < 1) { Thread.Sleep(1); continue; }
            while (pending >= 1)
            {
                Step((held.Contains(79) ? 1 : 0) - (held.Contains(80) ? 1 : 0),
                     (held.Contains(81) ? 1 : 0) - (held.Contains(82) ? 1 : 0), held.Contains(44));
                pending--;
            }
            Draw(false);
            window.Present(pixels);
        }
    }

    private void Rect(int x, int y, int w, int h, uint color)
    {
        for (int row = Math.Max(y,0); row < Math.Min(Height,y+h); row++)
        for (int col = Math.Max(x,0); col < Math.Min(Width,x+w); col++)
            BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan((row*Width+col)*4),color);
    }

    private void Dot(Vector2 p, int r, uint color)
    {
        for (int y = -r; y <= r; y++)
        {
            int dx = (int)Math.Sqrt(r*r-y*y);
            Rect((int)Math.Round(p.X)-dx,(int)Math.Round(p.Y)+y,dx*2+1,1,color);
        }
    }

    private void Label(int x,int y,string s,uint color,int scale=2) =>
        PixelFont.Draw(pixels,Width,Height,x,y,s,color,scale);

    private void Draw(bool preview)
    {
        Rect(0,0,Width,Height,0x080f1bff);
        Rect(36,30,14,14,Accent);
        Label(63,30,"OPENBRUTAL / MOTION",Muted);
        Label(36,65,"STEERING",Paper,4);
        Label(694,32,preview ? "SCRIPTED INPUT" : "KEYBOARD INPUT",Mint);
        Label(694,72,"TICK "+tick+" / 60 HZ",Paper);
        Rect(36,114,888,386,0x101e30ff);
        for (int x=60;x<=900;x+=30) Rect(x,114,1,386,0x1a2b40ff);
        for (int y=130;y<=490;y+=30) Rect(36,y,888,1,0x1a2b40ff);
        Rect(36,310,888,1,0x31455aff);
        Rect(480,114,1,386,0x31455aff);
        int i=0;
        foreach (var point in trail)
        {
            int light=50 + 180 * (++i) / trail.Count;
            uint color=(uint)((light*2/5)<<24 | light<<16 | (light+10)<<8 | 255);
            Dot(point, i%30==0 ? 5 : 2, color);
        }
        Dot(center,15,0x080f1bff);
        Dot(center,12,Accent);
        var direction = velocity.LengthSquared() > .01f ? Vector2.Normalize(velocity) : Vector2.UnitX;
        Dot(center+direction*7,3,Paper);
        Label(36,530,"SPEED",Muted);
        Label(36,559,speed.ToString("0",CultureInfo.InvariantCulture)+" PX/S",Paper,3);
        Label(286,530,"POSITION",Muted);
        Label(286,559,FormattableString.Invariant($"{center.X:0} / {center.Y:0}"),Paper,3);
        Label(592,530,"ACCUMULATED DISTANCE",Muted);
        Label(592,559,session.GetState("distance").ToString("0",CultureInfo.InvariantCulture)+" PX",Paper,3);
        Label(36,604,preview ? "STEERING.OBR  /  4 SEC  /  ONE MARK EVERY 30 TICKS" :
            "ARROWS  MOVE     SPACE  BRAKE     R  RESET     ESC  QUIT",Muted);
    }
}
