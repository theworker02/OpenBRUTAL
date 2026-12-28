namespace OpenBrutal.Concurrency;

/// <summary>Immutable snapshot of jobs. Dependency IDs are ordinal and unique.</summary>
public sealed record Job(string Id, Func<CancellationToken, ValueTask> Execute, params string[] DependsOn);

public sealed class JobGraph
{
    private readonly Job[] _jobs;
    private readonly int[][] _levels;
    public int Count => _jobs.Length;

    public JobGraph(IEnumerable<Job> jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        _jobs = jobs.Select(j => new Job(j.Id, j.Execute, j.DependsOn.ToArray())).ToArray();
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < _jobs.Length; i++)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(_jobs[i].Id);
            ArgumentNullException.ThrowIfNull(_jobs[i].Execute);
            if (!indices.TryAdd(_jobs[i].Id, i)) throw new ArgumentException($"Duplicate job '{_jobs[i].Id}'.");
        }
        var successors = Enumerable.Range(0, Count).Select(_ => new List<int>()).ToArray();
        int[] indegree = new int[Count];
        for (int i = 0; i < Count; i++)
        {
            foreach (string dependency in _jobs[i].DependsOn.Distinct(StringComparer.Ordinal))
            {
                if (!indices.TryGetValue(dependency, out int predecessor))
                    throw new ArgumentException($"Unknown dependency '{dependency}' for '{_jobs[i].Id}'.");
                successors[predecessor].Add(i);
                indegree[i]++;
            }
        }
        var levels = new List<int[]>();
        var ready = Enumerable.Range(0, Count).Where(i => indegree[i] == 0).ToArray();
        int visited = 0;
        while (ready.Length > 0)
        {
            levels.Add(ready);
            visited += ready.Length;
            var next = new List<int>();
            foreach (int i in ready)
                foreach (int child in successors[i])
                    if (--indegree[child] == 0) next.Add(child);
            ready = next.Order().ToArray();
        }
        if (visited != Count)
            throw new ArgumentException("Job graph contains a dependency cycle.");
        _levels = levels.ToArray();
    }

    public IReadOnlyList<IReadOnlyList<string>> Levels =>
        _levels.Select(level => (IReadOnlyList<string>)level.Select(i => _jobs[i].Id).ToArray()).ToArray();

    /// <summary>Bounded parallel execution in topological waves. Failure/cancellation prevents later waves.
    /// Jobs in the current wave may already have started; no rollback is performed.</summary>
    public async Task RunAsync(int maxConcurrency, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency);
        cancellationToken.ThrowIfCancellationRequested();
        foreach (int[] level in _levels)
        {
            await Parallel.ForEachAsync(level, new ParallelOptions
            {
                MaxDegreeOfParallelism = maxConcurrency,
                CancellationToken = cancellationToken
            }, (index, token) => _jobs[index].Execute(token)).ConfigureAwait(false);
        }
    }
}
