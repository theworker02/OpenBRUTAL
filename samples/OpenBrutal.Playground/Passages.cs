using OpenBrutal.Collections;
using OpenBrutal.Scripting;

internal static class Passages
{
    private const int Width = 39, Height = 13, Size = Width * Height;
    private const int Start = 6 * Width, Goal = Start + Width - 1;

    public static void Run(string file, int risk)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(risk);
        var script = BrutalScript.Parse(File.ReadAllText(file));
        if (!script.InputNames.SequenceEqual(new[] { "x", "y", "risk" }))
            throw new ArgumentException("Expected inputs x, y, risk in that order.");
        var cost = new int[Size];
        var map = new char[Size];
        for (int i = 0; i < Size; i++)
        {
            double value = script.Run(i % Width, i / Width, risk);
            if (value < 0 || value > int.MaxValue || value != Math.Truncate(value))
                throw new ArgumentException($"Invalid entry cost at cell {i}.");
            cost[i] = (int)value;
            map[i] = cost[i] switch { 0 => '#', 1 => '.', _ => '~' };
        }
        if (cost[Start] == 0 || cost[Goal] == 0) throw new ArgumentException("Blocked endpoint.");
        using var frontier = new NativePriorityQueue<int>(Size);
        var parent = new int[Size];
        Array.Fill(parent, -1);
        parent[Start] = Start;
        frontier.TryEnqueue(Start, 0);
        while (frontier.TryDequeue(out int cell, out long distance))
        {
            if (cell == Goal)
            {
                int steps = 0;
                for (int i = Goal; i != Start; i = parent[i]) { map[i] = '*'; steps++; }
                map[Start] = 'S';
                map[Goal] = 'G';
                for (int row = 0; row < Height; row++) Console.WriteLine(map, row * Width, Width);
                Console.WriteLine($"Cost {distance}, {steps} moves.");
                return;
            }

            // Every incoming edge has the same cost for a given destination.
            // The first popped neighbor therefore gives its cheapest path.
            void Visit(int next)
            {
                if (cost[next] == 0 || parent[next] >= 0) return;
                parent[next] = cell;
                if (!frontier.TryEnqueue(next, distance + cost[next]))
                    throw new InvalidOperationException("Frontier capacity exceeded.");
            }
            if (cell % Width != Width - 1) Visit(cell + 1);
            if (cell >= Width) Visit(cell - Width);
            if (cell < Size - Width) Visit(cell + Width);
            if (cell % Width != 0) Visit(cell - 1);
        }
        throw new InvalidOperationException("No route to the goal.");
    }
}
