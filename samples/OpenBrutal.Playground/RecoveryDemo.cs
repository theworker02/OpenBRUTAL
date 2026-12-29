using System.Globalization;
using OpenBrutal.Core;
using OpenBrutal.ECS;
using OpenBrutal.Scripting;

internal static class RecoveryDemo
{
    private readonly record struct Health(double Points);
    private readonly record struct Effect(bool Poisoned);
    private readonly record struct Active;
    private readonly record struct Paused;
    private readonly record struct Recovered;

    public static void Run(string rulePath, string language, string logPath)
    {
        var rule = BrutalScript.Parse(File.ReadAllText(rulePath));
        if (!rule.InputNames.SequenceEqual(new[] { "health", "pulses", "poisoned" }))
            throw new ArgumentException("Expected inputs health, pulses, poisoned in that order.");
        var culture = CultureInfo.GetCultureInfo(language);
        using var catalog = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "recovery.json"));
        var messages = MessageCatalog.ReadJson(catalog);
        var world = new ArchetypeWorld();
        void Spawn(double hp, bool poisoned, bool paused)
        {
            var id = world.Create();
            world.Set(id, new Health(hp));
            world.Set(id, new Effect(poisoned));
            world.Set(id, new Active());
            if (paused) world.Set(id, new Paused());
        }
        Spawn(42, true, false);
        Spawn(85, false, false);
        Spawn(30, false, true);

        var updates = world.CreateCommandBuffer();
        var lines = new List<string>();
        var filter = ComponentFilter.All.With<Active>().Without<Paused>();
        world.Visit<Health, Effect>(filter, (entities, health, effects) =>
        {
            for (int i = 0; i < entities.Length; i++)
            {
                var before = health[i].Points;
                var after = rule.Run(before, 3, effects[i].Poisoned ? 1 : 0);
                updates.Set(entities[i], new Health(after));
                if (after >= 100) updates.Set(entities[i], new Recovered());
                lines.Add(messages.Format(culture, "health", entities[i].Slot, before, after));
            }
        });
        updates.Playback();
        int recovered = 0;
        world.Visit<Recovered>((ids, _) => recovered += ids.Length);
        lines.Add(messages.Format(culture, "summary", lines.Count, recovered));

        using var output = File.Open(logPath, FileMode.CreateNew, FileAccess.Write);
        var events = EventLog.JsonLines(output);
        foreach (var line in lines)
        {
            Console.WriteLine(line);
            events.Write(LogLevel.Information, "recovery", line);
        }
    }
}
