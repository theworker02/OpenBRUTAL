using System.Runtime.ExceptionServices;
using System.Threading.Channels;

namespace OpenBrutal.Concurrency;

/// <summary>Immutable snapshot of jobs. Dependency IDs are ordinal and unique.</summary>
public sealed record Job(string Id, Func<CancellationToken, ValueTask> Execute, params string[] DependsOn);

public sealed class JobGraph
{
    private readonly Job[] _jobs;
    private readonly int[][] _levels;
    private readonly int[][] _successors;
    private readonly int[] _prerequisites;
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
        _successors = successors.Select(x => x.ToArray()).ToArray();
        _prerequisites = (int[])indegree.Clone();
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

    /// <summary>Execute each job as soon as all its prerequisites succeed. At most maxConcurrency
    /// jobs are active. On failure/cancellation, no dependent of a failed job executes, queued
    /// work is abandoned, and already-running jobs are awaited (cooperative cancellation).
    /// With one worker, dispatch order is reproducible. Parallel execution order is unspecified.</summary>
    public async Task RunAsync(int maxConcurrency, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency);
        cancellationToken.ThrowIfCancellationRequested();
        if (Count == 0) return;

        // Counters are per execution: the immutable graph can be reused concurrently.
        int[] remainingDependencies = (int[])_prerequisites.Clone();
        int remainingJobs = Count;
        ExceptionDispatchInfo? firstFailure = null;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = stop.Token;
        var ready = Channel.CreateUnbounded<int>(new UnboundedChannelOptions
        {
            SingleReader = maxConcurrency == 1,
            SingleWriter = maxConcurrency == 1,
            AllowSynchronousContinuations = false
        });
        foreach (int job in _levels[0]) ready.Writer.TryWrite(job);

        async Task Worker()
        {
            try
            {
                await foreach (int job in ready.Reader.ReadAllAsync(token).ConfigureAwait(false))
                {
                    token.ThrowIfCancellationRequested();
                    await _jobs[job].Execute(token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();

                    foreach (int successor in _successors[job])
                    {
                        if (Interlocked.Decrement(ref remainingDependencies[successor]) == 0)
                            ready.Writer.TryWrite(successor);
                    }
                    if (Interlocked.Decrement(ref remainingJobs) == 0)
                        ready.Writer.TryComplete();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // External cancellation or cancellation requested by another failing worker.
            }
            catch (Exception error)
            {
                Interlocked.CompareExchange(ref firstFailure, ExceptionDispatchInfo.Capture(error), null);
                ready.Writer.TryComplete();
                // Cancellation callbacks are user code and may throw. Preserve the original job failure.
                try { stop.Cancel(); }
                catch (AggregateException) { }
            }
        }

        var workers = new Task[Math.Min(maxConcurrency, Count)];
        for (int i = 0; i < workers.Length; i++)
            workers[i] = Task.Run(Worker, CancellationToken.None);
        await Task.WhenAll(workers).ConfigureAwait(false);

        firstFailure?.Throw();
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Original topological-wave executor, retained as a correctness and benchmark baseline.</summary>
    public async Task RunWavesAsync(int maxConcurrency, CancellationToken cancellationToken = default)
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
