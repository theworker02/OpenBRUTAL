using System.Buffers.Binary;
using System.Numerics;
using OpenBrutal.ECS;
using OpenBrutal.Graphics;
using OpenBrutal.Scripting;

internal static class CurrentDemo
{
    private readonly record struct Particle(Vector2 Position, Vector2 Previous);
    private readonly record struct Warm;

    public static void Run(string script, string output, int workers)
    {
        const int width = 1200, height = 750, count = 3000, steps = 96;
        var rule = BrutalScript.Parse(File.ReadAllText(script));
        var world = new ArchetypeWorld();
        var random = new Random(4901);
        for (int i = 0; i < count; i++)
        {
            var entity = world.Create();
            var p = new Vector2(random.NextSingle() * width, random.NextSingle() * height);
            world.Set(entity, new Particle(p, p));
            if (i % 5 == 0) world.Set(entity, new Warm());
        }
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
            BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan(i), 0x071526ff);

        // The worker pass reads positions. Only the ordered pass composites overlapping strokes.
        for (int tick = 0; tick < steps; tick++)
        {
            world.TransformParallel<Particle>((_, particle) =>
            {
                var p = particle.Position;
                double angle = rule.Run(p.X / width, p.Y / height, tick);
                var (sin, cos) = Math.SinCos(angle);
                return new Particle(p + 2.25f * new Vector2((float)cos, (float)sin), p);
            }, workers);

            int opacity = 7 + tick * tick * 116 / (steps * steps);
            world.VisitOrdered<Particle>((ArchetypeWorld.Entity entity, ref Particle particle) =>
            {
                bool warm = world.TryGet<Warm>(entity, out _);
                for (int i = 1; i <= 3; i++)
                {
                    var p = Vector2.Lerp(particle.Previous, particle.Position, i / 3f);
                    int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y);
                    float u = p.X - x, v = p.Y - y;
                    Plot(x, y, warm, opacity * (1-u) * (1-v));
                    Plot(x+1, y, warm, opacity * u * (1-v));
                    Plot(x, y+1, warm, opacity * (1-u) * v);
                    Plot(x+1, y+1, warm, opacity * u * v);
                }
            });
        }
        void Plot(int x, int y, bool warm, float weight)
        {
            if (x < 0 || x >= width || y < 0 || y >= height) return;
            int offset = (y * width + x) * 4;
            int alpha = (int)MathF.Round(weight);
            Blend(offset, warm ? 255 : 98, alpha);
            Blend(offset+1, warm ? 151 : 232, alpha);
            Blend(offset+2, warm ? 73 : 224, alpha);
        }
        void Blend(int index, int channel, int opacity) =>
            pixels[index] = (byte)((pixels[index] * (255-opacity) + channel * opacity + 127) / 255);

        using var stream = File.Open(output, FileMode.CreateNew, FileAccess.Write);
        SceneAssetLoader.WritePng(stream, new TextureData(width, height, pixels, srgb: true));
        Console.WriteLine($"{count} particles, {steps} steps, worker limit {workers}.");
    }
}
