namespace OpenBrutal.Graphics;

public sealed record RenderPass(string Name, string[] Reads, string[] Writes);
public sealed record ResourceLifetime(string Resource, int FirstPass, int LastPass, bool Imported);

/// <summary>Backend-independent graph compiler. Each resource version has one producer or is imported.
/// Produces execution order and lifetime ranges, but not Vulkan barriers or GPU allocations.</summary>
public sealed class CompiledRenderGraph
{
    public IReadOnlyList<string> Order { get; }
    public IReadOnlyList<ResourceLifetime> Lifetimes { get; }
    internal CompiledRenderGraph(string[] order, ResourceLifetime[] lifetimes)
    {
        Order = Array.AsReadOnly(order);
        Lifetimes = Array.AsReadOnly(lifetimes);
    }
}

public static class RenderGraph
{
    public static CompiledRenderGraph Compile(IEnumerable<RenderPass> passes, IEnumerable<string>? imported = null)
    {
        ArgumentNullException.ThrowIfNull(passes);
        var external = new HashSet<string>(imported ?? [], StringComparer.Ordinal);
        foreach (string resource in external) ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        RenderPass[] list = passes.Select(p => new RenderPass(p.Name, p.Reads.ToArray(), p.Writes.ToArray())).ToArray();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var producers = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < list.Length; i++)
        {
            var p = list[i];
            ArgumentException.ThrowIfNullOrWhiteSpace(p.Name);
            if (!names.Add(p.Name)) throw new ArgumentException($"Duplicate pass '{p.Name}'.");
            foreach (string resource in p.Writes)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(resource);
                if (external.Contains(resource) || !producers.TryAdd(resource, i))
                    throw new ArgumentException($"Resource '{resource}' has multiple producers. Use a new version name.");
            }
        }
        List<int>[] next = Enumerable.Range(0, list.Length).Select(_ => new List<int>()).ToArray();
        int[] incoming = new int[list.Length];
        for (int i = 0; i < list.Length; i++)
        {
            var dependencies = new HashSet<int>();
            foreach (string resource in list[i].Reads)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(resource);
                if (external.Contains(resource)) continue;
                if (!producers.TryGetValue(resource, out int producer))
                    throw new ArgumentException($"Unproduced resource '{resource}'.");
                if (producer == i) throw new ArgumentException("Read/write feedback requires separate resource versions.");
                if (dependencies.Add(producer)) { next[producer].Add(i); incoming[i]++; }
            }
        }
        var ready = new PriorityQueue<int, int>();
        for (int i = 0; i < incoming.Length; i++) if (incoming[i] == 0) ready.Enqueue(i, i);
        var order = new List<int>();
        while (ready.TryDequeue(out int i, out _))
        {
            order.Add(i);
            foreach (int child in next[i]) if (--incoming[child] == 0) ready.Enqueue(child, child);
        }
        if (order.Count != list.Length) throw new ArgumentException("Render graph contains a resource cycle.");
        var ranges = new Dictionary<string, (int First, int Last)>(StringComparer.Ordinal);
        for (int position = 0; position < order.Count; position++)
        {
            RenderPass p = list[order[position]];
            foreach (string resource in p.Reads.Concat(p.Writes))
                ranges[resource] = ranges.TryGetValue(resource, out var range) ? (range.First, position) : (position, position);
        }
        return new(order.Select(i => list[i].Name).ToArray(),
            ranges.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new ResourceLifetime(pair.Key, pair.Value.First, pair.Value.Last, external.Contains(pair.Key))).ToArray());
    }
}
