using System.Numerics;
using System.Text.Json;
using OpenBrutal.Physics;

internal static class RigidDemo
{
    public static void Export(string path)
    {
        const int rate = 120;
        var world = new RigidWorld2D();
        world.AddBox(new(new(0, -.5f)), new(20, 1), mass: 0, friction: .65f, restitution: .25f);
        world.AddBox(new(new(-9.5f, 4)), new(1, 10), mass: 0, restitution: .5f);
        world.AddBox(new(new(9.5f, 4)), new(1, 10), mass: 0, restitution: .5f);
        int ball = world.AddCircle(new(new(-7, 2.15f), new(13, 1.3f)), .56f, mass: 4, friction: .35f, restitution: .42f);
        for (int row = 0; row < 4; row++)
            for (int col = 0; col < 3; col++)
                world.AddBox(new(new(1 + col * 1.08f, .51f + row * 1.01f)), Vector2.One,
                    mass: 1, friction: .58f, restitution: .18f);

        var frames = new List<object>();
        int firstHit = -1;
        for (int tick = 0; tick <= rate * 4; tick++)
        {
            if (tick > 0) world.Step(1f / rate, new(0, -9.81f), 24);
            var poses = new List<float[]>();
            for (int i = ball; i < world.Count; i++)
            {
                var body = world[i];
                poses.Add([body.Position.X, body.Position.Y, body.Angle]);
            }
            var hits = world.Contacts.Where(c => c.NormalImpulse > .35f).ToArray();
            if (firstHit < 0 && hits.Any(c => c.First == ball && c.Second > ball)) firstHit = tick;
            frames.Add(new
            {
                poses,
                points = hits.Select(c => new[] { c.Point.X, c.Point.Y, c.NormalImpulse }).ToArray(),
                pairs = world.CandidatePairs,
                speed = world[ball].Velocity.Length()
            });
        }
        if (firstHit < 0) throw new InvalidOperationException("The launch missed the stack.");
        using var template = typeof(RigidDemo).Assembly.GetManifestResourceStream("rigid.html")
            ?? throw new InvalidOperationException("Missing replay template.");
        using var reader = new StreamReader(template);
        string html = reader.ReadToEnd().Replace("__REPLAY__", JsonSerializer.Serialize(new { rate, firstHit, frames }));
        using var output = new StreamWriter(File.Open(path, FileMode.CreateNew, FileAccess.Write));
        output.Write(html);
        Console.WriteLine($"Rigid replay: {frames.Count} frames, first impact at tick {firstHit}. Open {path} in a browser.");
    }
}
