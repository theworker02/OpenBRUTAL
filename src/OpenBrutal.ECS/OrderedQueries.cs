namespace OpenBrutal.ECS;

public sealed partial class ArchetypeWorld
{
    public delegate void OrderedVisitor<T>(Entity entity, ref T value) where T : unmanaged;
    private readonly record struct Row<T>(Entity Entity, T[] Column, int Index) where T : unmanaged;
    private bool transforming;

    // Slot order survives swap-removal and archetype migration. A reused slot
    // is visited at its original position with its current generation.
    private IEnumerable<Row<T>> OrderedRows<T>(ComponentFilter? filter) where T : unmanaged
    {
        if (!components.TryGetValue(typeof(T), out var component)) yield break;
        foreach (var slot in slots)
        {
            if (slot.Archetype is not { } a || !a.Columns.TryGetValue(component.Id, out int column)
                || !Matches(a, filter)) continue;
            var chunk = a.At(slot.Row);
            int index = a.Local(slot.Row);
            yield return new(chunk.Entities[index], ((Column<T>)chunk.Columns[column]).Values, index);
        }
    }

    /// <summary>Visit live components in ascending entity slot order. Edits take effect immediately.</summary>
    public void VisitOrdered<T>(OrderedVisitor<T> visit, ComponentFilter? filter = null) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(visit);
        EnsureMutable();
        visiting = true;
        try
        {
            foreach (var row in OrderedRows<T>(filter))
                visit(row.Entity, ref row.Column[row.Index]);
        }
        finally { visiting = false; }
    }

    /// <summary>Compute replacements against the unchanged world, then commit in slot order.
    /// Callbacks must be thread-safe. They may read components but cannot modify this world.</summary>
    public int TransformParallel<T>(Func<Entity, T, T> transform, int maxWorkers,
        ComponentFilter? filter = null, CancellationToken cancellationToken = default) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(transform);
        if (maxWorkers < 1) throw new ArgumentOutOfRangeException(nameof(maxWorkers));
        EnsureMutable();
        cancellationToken.ThrowIfCancellationRequested();
        visiting = transforming = true;
        try
        {
            var rows = OrderedRows<T>(filter).ToArray();
            var results = new T[rows.Length];
            var options = new ParallelOptions
            {
                MaxDegreeOfParallelism = maxWorkers,
                CancellationToken = cancellationToken
            };
            Parallel.For(0, rows.Length, options, i =>
            {
                var row = rows[i];
                results[i] = transform(row.Entity, row.Column[row.Index]);
            });
            cancellationToken.ThrowIfCancellationRequested();
            // Once commit starts it runs to completion, even if cancellation arrives.
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                row.Column[row.Index] = results[i];
            }
            return rows.Length;
        }
        finally { visiting = transforming = false; }
    }
}
