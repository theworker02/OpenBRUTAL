namespace OpenBrutal.ECS;

public sealed partial class ArchetypeWorld
{
    /// <summary>Build a schedule in registration order. Each system updates one component
    /// and can also consume a second component on the same entity.</summary>
    public sealed class SystemPipeline
    {
        private sealed record Stage(string Name, Func<ArchetypeWorld, CancellationToken, Action> Prepare);
        private readonly List<List<Stage>> _waves = [];
        private readonly HashSet<string> _names = new(StringComparer.Ordinal);
        private readonly Dictionary<Type, int> _lastWriter = [], _lastUse = [];
        private bool _running;

        public IReadOnlyList<IReadOnlyList<string>> Waves =>
            _waves.Select(w => (IReadOnlyList<string>)w.Select(s => s.Name).ToArray()).ToArray();

        public SystemPipeline Update<T>(string name, Func<Entity, T, T> update, ComponentFilter? filter = null)
            where T : unmanaged
        {
            ArgumentNullException.ThrowIfNull(update);
            return Add<T>(name, null, filter, (_, entity, value) => update(entity, value));
        }

        public SystemPipeline Update<T, TRead>(string name, Func<Entity, T, TRead, T> update,
            ComponentFilter? filter = null) where T : unmanaged where TRead : unmanaged
        {
            ArgumentNullException.ThrowIfNull(update);
            return Add<T>(name, typeof(TRead), (filter ?? ComponentFilter.All).With<TRead>(),
                (world, entity, value) =>
                {
                    if (!world.TryGet<TRead>(entity, out var input))
                        throw new InvalidOperationException("Missing required component.");
                    return update(entity, value, input);
                });
        }

        private SystemPipeline Add<T>(string name, Type? read, ComponentFilter? filter,
            Func<ArchetypeWorld, Entity, T, T> evaluate) where T : unmanaged
        {
            if (_running) throw new InvalidOperationException("Cannot edit a running pipeline.");
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            if (!_names.Add(name)) throw new ArgumentException("Duplicate system name.", nameof(name));

            // A writer follows all uses of its target. A reader follows only the last writer.
            int wave = _lastUse.GetValueOrDefault(typeof(T), -1) + 1;
            if (read != null)
            {
                wave = Math.Max(wave, _lastWriter.GetValueOrDefault(read, -1) + 1);
                _lastUse[read] = Math.Max(wave, _lastUse.GetValueOrDefault(read, -1));
            }
            _lastWriter[typeof(T)] = _lastUse[typeof(T)] = wave;
            if (wave == _waves.Count) _waves.Add([]);
            _waves[wave].Add(new Stage(name, (world, token) =>
            {
                var rows = world.OrderedRows<T>(filter).ToArray();
                var buffer = new T[rows.Length];
                for (int i = 0; i < rows.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var row = rows[i];
                    buffer[i] = evaluate(world, row.Entity, row.Column[row.Index]);
                }
                // The first swap commits and retains the old values. Repeating it undoes the write.
                return () =>
                {
                    for (int i = 0; i < rows.Length; i++)
                    {
                        var row = rows[i];
                        ref T current = ref row.Column[row.Index];
                        (current, buffer[i]) = (buffer[i], current);
                    }
                };
            }));
            return this;
        }

        /// <summary>Single-owner execution. Only component changes participate in rollback.
        /// Callbacks must use their arguments for all component reads and avoid external side effects.</summary>
        public void Run(ArchetypeWorld world, int maxWorkers, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(world);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWorkers);
            if (_running) throw new InvalidOperationException("Pipeline already running.");
            world.EnsureMutable();
            cancellationToken.ThrowIfCancellationRequested();
            var undo = new Stack<Action>(_names.Count);
            var options = new ParallelOptions { MaxDegreeOfParallelism = maxWorkers, CancellationToken = cancellationToken };
            _running = world.visiting = world.transforming = true;
            try
            {
                foreach (var wave in _waves)
                {
                    var swaps = new Action[wave.Count];
                    Parallel.For(0, wave.Count, options, i =>
                        swaps[i] = wave[i].Prepare(world, cancellationToken));
                    cancellationToken.ThrowIfCancellationRequested();
                    foreach (var swap in swaps)
                    {
                        swap();
                        undo.Push(swap);
                    }
                }
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch
            {
                while (undo.TryPop(out var restore)) restore();
                throw;
            }
            finally { _running = world.visiting = world.transforming = false; }
        }
    }
}
