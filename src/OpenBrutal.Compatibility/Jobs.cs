using OpenBrutal.Concurrency;

namespace Brutal.Concurrency.Jobs;

public interface IJob
{
    void Run();
}

/// <summary>Single-producer batches. Queue, execute, then wait before starting another batch.</summary>
public sealed class JobScheduler
{
    private readonly int workers;
    private readonly string name;
    private readonly List<(IJob Job,int Cost)> batch=[];
    private Task? active;
    private readonly int owner=Environment.CurrentManagedThreadId;

    public JobScheduler(int workerCount,string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workerCount);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        workers=workerCount;
        this.name=name;
    }

    private void CheckOwner()
    {
        if (owner!=Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Use the scheduler on its creating thread.");
    }

    public void Queue(IJob job,int estimatedCost)
    {
        CheckOwner();
        ArgumentNullException.ThrowIfNull(job);
        ArgumentOutOfRangeException.ThrowIfNegative(estimatedCost);
        if (active!=null) throw new InvalidOperationException("Wait for the active batch.");
        batch.Add((job,estimatedCost));
    }

    public void ExecuteJobs()
    {
        CheckOwner();
        if (active!=null) throw new InvalidOperationException("Wait for the active batch.");
        // Prioritize long jobs. Stable ordering also preserves FIFO for equal costs.
        var jobs=batch.OrderByDescending(item=>item.Cost).Select((item,index)=>
            new Job($"{name}/{index}",_=>{
                item.Job.Run();
                return ValueTask.CompletedTask;
            }));
        active=new JobGraph(jobs).RunAsync(workers);
        batch.Clear();
    }

    public void Wait()
    {
        CheckOwner();
        if (active==null) throw new InvalidOperationException("Execute the batch before waiting.");
        try { active.GetAwaiter().GetResult(); }
        finally { active=null; }
    }
}
