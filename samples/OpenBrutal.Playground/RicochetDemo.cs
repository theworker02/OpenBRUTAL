using System.Buffers.Binary;
using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Physics;
using OpenBrutal.Scripting;

internal static class RicochetDemo
{
    public static void Run(string scriptPath, string output)
    {
        var rule = BrutalScript.Parse(File.ReadAllText(scriptPath));
        var velocity = new Vector2((float)rule.Run(0), (float)rule.Run(1));
        var world = new RigidWorld2D();
        const float radius = .15f;
        var bumper = new Vector2(10, 4);
        int target = world.AddCircle(new(bumper), 1, 0, 0, 1);
        foreach (float x in new[] { -.025f, 18.025f })
            world.AddBox(new(new(x, 4)), new(.05f, 9), 0, 0, 1);
        foreach (float y in new[] { -.025f, 8.025f })
            world.AddBox(new(new(9, y)), new(19, .05f), 0, 0, 1);
        var start = new Vector2(1, 1);
        int disk = world.AddCircle(new(start, velocity), radius, 1, 0, 1);
        world.SetContinuous(disk);
        List<Vector2> path = [start];
        List<Vector2> hits = [];
        for (int tick = 0; tick < 8; tick++)
        {
            world.Step(.05f, default);
            if (world.SweepLimitReached) throw new InvalidOperationException("Too many impacts in one step.");
            foreach (var hit in world.Impacts)
            {
                var center = hit.Point + radius * hit.Normal;
                hits.Add(center);
                path.Add(center);
                string kind = hit.Obstacle == target ? "bumper" : "wall";
                Console.WriteLine(FormattableString.Invariant($"{tick * .05f + hit.Time:F6} s  {kind}  impulse {hit.NormalImpulse:F3}"));
            }
            var p = world[disk].Position;
            if (p.X < .149f || p.X > 17.851f || p.Y < .149f || p.Y > 7.851f)
                throw new InvalidOperationException("Disk escaped the arena.");
            path.Add(p);
        }
        using var file = new FileStream(output, FileMode.CreateNew);
        SceneAssetLoader.WritePng(file, Render(path, hits, bumper));
    }

    private static TextureData Render(List<Vector2> path, List<Vector2> hits, Vector2 bumper)
    {
        const int width = 1200, height = 720;
        const uint navy = 0x080f1bff, mint = 0x63e4d2ff, white = 0xf4f7faff, orange = 0xff622cff;
        var pixels = new byte[width * height * 4];
        void Pixel(int x, int y, uint color) =>
            BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan((y * width + x) * 4), color);
        void Label(int x, int y, string text, uint color, int scale = 2) =>
            PixelFont.Draw(pixels, width, height, x, y, text, color, scale);
        void Dot(Vector2 p, int r, uint color)
        {
            int x = 60 + (int)MathF.Round(p.X * 60), y = 624 - (int)MathF.Round(p.Y * 60);
            for (int i = -r; i <= r; i++)
            for (int j = -r; j <= r; j++)
                if (i*i + j*j <= r*r) Pixel(x+i, y+j, color);
        }

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            bool field = x >= 60 && x <= 1140 && y >= 144 && y <= 624;
            bool edge = x == 60 || x == 1140 || y == 144 || y == 624;
            bool grid = x % 60 == 0 || (y - 144) % 60 == 0;
            Pixel(x, y, !field ? navy : edge ? 0x829bb5ff : grid ? 0x263849ffu : 0x101d2bffu);
        }
        Label(60, 32, "OPENBRUTAL / PHYSICS", orange);
        Label(60, 71, "RICOCHET", white, 5);
        Label(900, 86, $"{hits.Count} IMPACTS / 400 MS", white);
        Dot(bumper, 60, orange);
        Dot(bumper, 56, 0x43252aff);
        for (int i = 1; i < path.Count; i++)
        {
            int n = (int)MathF.Ceiling(Vector2.Distance(path[i-1], path[i]) * 60);
            for (int k = 0; k < n; k++) Dot(Vector2.Lerp(path[i-1], path[i], (float)k/n), 2, mint);
        }
        foreach (var hit in hits) Dot(hit, 7, orange);
        Dot(path[0], 10, white);
        Dot(path[0], 6, navy);
        Dot(path[^1], 9, mint);
        Label(60, 664, "START / OPEN RING", white);
        Label(504, 664, "IMPACT / ORANGE", orange);
        Label(972, 664, "END / SOLID", mint);
        return new(width, height, pixels);
    }
}
