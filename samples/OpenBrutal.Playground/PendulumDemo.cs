using System.Numerics;
using System.Text;
using OpenBrutal.Graphics;
using OpenBrutal.Physics;
using OpenBrutal.Scripting;

internal static class PendulumDemo
{
    public static void Run(string scriptPath, string csvPath, string imagePath)
    {
        if (File.Exists(csvPath) || File.Exists(imagePath) ||
            string.Equals(Path.GetFullPath(csvPath), Path.GetFullPath(imagePath),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new IOException("Choose two distinct, unused output paths.");
        var session = BrutalScript.Parse(File.ReadAllText(scriptPath)).CreateSession();
        var world = new RigidWorld2D();
        int pivot = world.AddCircle(default, .05f, mass: 0);
        int bob = world.AddCircle(new Motion2D(new(0, -2)), .15f);
        int rod = world.AddDistanceJoint(pivot, bob, 2);
        var positions = new float[720];
        var data = new StringBuilder("tick,kick,x,y,length_error\n");
        float peak = 0;
        for (int tick = 0; tick < positions.Length; tick++)
        {
            float kick = (float)session.Step([tick]);
            world.ApplyImpulse(bob, new Vector2(kick, 0));
            world.Step(1f / 120, new(0, -9.81f));
            float error = world.GetDistanceJoint(rod).Error;
            if (!(MathF.Abs(error) < .0001f)) throw new ArithmeticException($"Joint drift at tick {tick}.");
            peak = MathF.Max(peak, MathF.Abs(error));
            var p = world[bob].Position;
            positions[tick] = p.X;
            data.Append(FormattableString.Invariant($"{tick},{kick:R},{p.X:R},{p.Y:R},{error:R}\n"));
        }

        var plot = TracePlot.Render(positions, "PENDULUM X");
        using var image = new FileStream(imagePath, FileMode.CreateNew);
        using var csv = new StreamWriter(new FileStream(csvPath, FileMode.CreateNew));
        SceneAssetLoader.WritePng(image, plot);
        csv.Write(data);
        Console.WriteLine(FormattableString.Invariant($"720 ticks at 120 Hz. Maximum length error {peak:R} m."));
    }
}
