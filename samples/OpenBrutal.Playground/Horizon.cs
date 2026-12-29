using System.Globalization;
using System.Text;
using OpenBrutal.ECS;
using OpenBrutal.Scripting;

internal static class Horizon
{
    private readonly record struct Lift(double Pixels);
    private readonly record struct Point(double X, double Y);
    private const int Columns = 161, Layers = 32;

    public static void Render(string file, string output, int workers)
    {
        if (workers is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(workers));
        var rule = BrutalScript.Parse(File.ReadAllText(file));
        if (!rule.InputNames.SequenceEqual(new[] { "u", "depth" }))
            throw new ArgumentException("Expected inputs u, depth in that order.");
        var world = new ArchetypeWorld();
        for (int i = 0; i < Columns * Layers; i++)
        {
            var entity = world.Create();
            world.Set(entity, new Lift());
            world.Set(entity, new Point());
        }

        var pipeline = new ArchetypeWorld.SystemPipeline()
            .Update<Lift>("relief", (entity, _) =>
            {
                double u = entity.Slot % Columns / (Columns - 1d);
                double depth = entity.Slot / Columns / (Layers - 1d);
                double lift = rule.Run(u, depth);
                if (Math.Abs(lift) > 420) throw new ArgumentOutOfRangeException("lift");
                return new Lift(lift);
            })
            .Update<Point>("projection", (entity, _) =>
            {
                double depth = entity.Slot / Columns / (Layers - 1d);
                return new Point(540 + 920 * (entity.Slot % Columns) / (Columns - 1d),
                    276 + depth * 240 - 27 * Math.Sin(entity.Slot % Columns * 0.07 + depth * 5));
            })
            .Update<Point, Lift>("displacement", (_, point, lift) => point with { Y = point.Y - lift.Pixels });
        pipeline.Run(world, workers);

        var paths = new StringBuilder();
        world.VisitOrdered<Point>((ArchetypeWorld.Entity entity, ref Point point) =>
        {
            int col = entity.Slot % Columns;
            if (col == 0)
            {
                int layer = entity.Slot / Columns;
                string ink = layer < 9 ? "#ff784c" : layer < 19 ? "#ffae76" : "#68dfd4";
                paths.Append($"<path stroke='{ink}' d='M");
            }
            paths.Append(CultureInfo.InvariantCulture, $"{point.X:0.#},{point.Y:0.#} ");
            if (col == Columns - 1) paths.Append("V560H540Z'/>\n");
        });
        using var template = new StreamReader(typeof(Horizon).Assembly.GetManifestResourceStream("horizon.svg")!);
        string svg = template.ReadToEnd().Replace("\r\n", "\n").Replace("<!--CONTOURS-->", paths.ToString());
        using var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
        stream.Write(Encoding.UTF8.GetBytes(svg));
        Console.WriteLine($"{Columns * Layers} vertices, {pipeline.Waves.Count} waves.");
    }
}
