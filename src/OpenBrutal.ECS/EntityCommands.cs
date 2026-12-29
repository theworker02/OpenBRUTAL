namespace OpenBrutal.ECS;

/// <summary>Immutable component constraints, reusable across worlds.</summary>
public sealed class ComponentFilter
{
    internal readonly Type[] Required;
    internal readonly Type[] Excluded;
    public static ComponentFilter All { get; } = new([], []);

    private ComponentFilter(Type[] required, Type[] excluded)
    {
        Required = required;
        Excluded = excluded;
    }

    public ComponentFilter With<T>() where T : unmanaged
    {
        if (Excluded.Contains(typeof(T))) throw new ArgumentException("Component already excluded.");
        return Required.Contains(typeof(T)) ? this : new([.. Required, typeof(T)], Excluded);
    }

    public ComponentFilter Without<T>() where T : unmanaged
    {
        if (Required.Contains(typeof(T))) throw new ArgumentException("Component already required.");
        return Excluded.Contains(typeof(T)) ? this : new(Required, [.. Excluded, typeof(T)]);
    }
}

public sealed partial class ArchetypeWorld
{
    private bool Matches(Archetype archetype, ComponentFilter? filter)
    {
        if (filter is null) return true;
        foreach (var type in filter.Required)
            if (!components.TryGetValue(type, out var c) || !archetype.Columns.ContainsKey(c.Id)) return false;
        foreach (var type in filter.Excluded)
            if (components.TryGetValue(type, out var c) && archetype.Columns.ContainsKey(c.Id)) return false;
        return true;
    }

    public CommandBuffer CreateCommandBuffer() => new(this);

    /// <summary>Record during a visit, then play back in order after the visit ends.</summary>
    public sealed class CommandBuffer
    {
        private readonly ArchetypeWorld _world;
        private readonly List<(Entity Target, Action Apply)> _pending = [];
        private readonly HashSet<Entity> _destroyed = [];

        internal CommandBuffer(ArchetypeWorld world) => _world = world;
        public int Count => _pending.Count;

        private void Check(Entity target)
        {
            if (!_world.IsAlive(target) || _destroyed.Contains(target))
                throw new InvalidOperationException("Invalid entity or scheduled for destruction.");
        }

        public void Set<T>(Entity target, T value) where T : unmanaged
        {
            Check(target);
            _pending.Add((target, () => _world.Set(target, value)));
        }

        public void Remove<T>(Entity target) where T : unmanaged
        {
            Check(target);
            _pending.Add((target, () => _world.Remove<T>(target)));
        }

        public void Destroy(Entity target)
        {
            Check(target);
            _pending.Add((target, () => _world.Destroy(target)));
            _destroyed.Add(target);
        }

        public void Clear()
        {
            _pending.Clear();
            _destroyed.Clear();
        }

        public void Playback()
        {
            _world.EnsureMutable();
            // Reject stale targets before applying any command, including recycled slots.
            foreach (var entry in _pending)
                if (!_world.IsAlive(entry.Target)) throw new InvalidOperationException("Stale command target.");
            try
            {
                foreach (var entry in _pending) entry.Apply();
            }
            finally { Clear(); }
        }
    }
}
