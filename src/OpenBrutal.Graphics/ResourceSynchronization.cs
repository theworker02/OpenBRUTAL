namespace OpenBrutal.Graphics;

public enum ResourceKind { Buffer, Image }
public enum ResourceUsage
{
    TransferSource, TransferDestination, VertexInput, IndexInput,
    VertexUniform, FragmentUniform, ComputeUniform,
    FragmentSampled, ComputeSampled, ComputeStorageRead, ComputeStorageWrite,
    ColorAttachmentWrite, DepthAttachmentWrite, Present, HostRead, HostWrite
}

[Flags]
public enum PipelineStages : ulong
{
    None = 0, Transfer = 1, VertexInput = 2, VertexShader = 4,
    FragmentShader = 8, ComputeShader = 16, ColorOutput = 32,
    DepthTests = 64, Host = 128, Present = 256
}
[Flags]
public enum ResourceAccess : ulong
{
    None = 0, TransferRead = 1, TransferWrite = 2, VertexRead = 4, IndexRead = 8,
    UniformRead = 16, SampledRead = 32, StorageRead = 64, StorageWrite = 128,
    ColorWrite = 256, DepthWrite = 512, HostRead = 1024, HostWrite = 2048
}
public enum ResourceLayout
{
    NotApplicable, Undefined, General, TransferSource, TransferDestination,
    ShaderReadOnly, ColorAttachment, DepthAttachment, Present
}
[Flags]
public enum ResourceHazard { None = 0, ReadAfterWrite = 1, WriteAfterRead = 2, WriteAfterWrite = 4, LayoutTransition = 8 }

public readonly record struct UsageState(PipelineStages Stages, ResourceAccess Access, ResourceLayout Layout, bool Writes);
public sealed record ResourceDescription(string Name, ResourceKind Kind, ResourceUsage? ImportedInitialUsage = null);
public readonly record struct ResourceUse(string Resource, ResourceUsage Usage);
public sealed record SynchronizationPass(string Name, params ResourceUse[] Uses);

/// <summary>Whole-resource synchronization intent before the named pass; not a native command.</summary>
public sealed record ResourceBarrier(
    string Resource, string BeforePass, PipelineStages SourceStages, ResourceAccess SourceAccess,
    PipelineStages DestinationStages, ResourceAccess DestinationAccess,
    ResourceLayout OldLayout, ResourceLayout NewLayout, ResourceHazard Hazard);

public sealed class CompiledSynchronizationGraph
{
    public CompiledRenderGraph Graph { get; }
    public IReadOnlyList<ResourceBarrier> Barriers { get; }
    internal CompiledSynchronizationGraph(CompiledRenderGraph graph, ResourceBarrier[] barriers)
    {
        Graph = graph;
        Barriers = Array.AsReadOnly(barriers);
    }
}

/// <summary>Conservative single-queue, whole-resource planner for versioned render graphs.
/// No aliasing, subresource tracking, ownership transfers, host flushing or presentation semaphores.</summary>
public static class ResourceSynchronization
{
    private readonly record struct History(UsageState Last, PipelineStages PriorStages,
        ResourceAccess PriorAccess, bool HadRead, bool HadWrite, bool Initialized);

    public static UsageState Describe(ResourceKind kind, ResourceUsage usage)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        bool image = kind == ResourceKind.Image;
        ResourceLayout Layout(ResourceLayout layout) => image ? layout : ResourceLayout.NotApplicable;
        return usage switch
        {
            ResourceUsage.TransferSource => new(PipelineStages.Transfer, ResourceAccess.TransferRead, Layout(ResourceLayout.TransferSource), false),
            ResourceUsage.TransferDestination => new(PipelineStages.Transfer, ResourceAccess.TransferWrite, Layout(ResourceLayout.TransferDestination), true),
            ResourceUsage.VertexInput when !image => new(PipelineStages.VertexInput, ResourceAccess.VertexRead, ResourceLayout.NotApplicable, false),
            ResourceUsage.IndexInput when !image => new(PipelineStages.VertexInput, ResourceAccess.IndexRead, ResourceLayout.NotApplicable, false),
            ResourceUsage.VertexUniform when !image => new(PipelineStages.VertexShader, ResourceAccess.UniformRead, ResourceLayout.NotApplicable, false),
            ResourceUsage.FragmentUniform when !image => new(PipelineStages.FragmentShader, ResourceAccess.UniformRead, ResourceLayout.NotApplicable, false),
            ResourceUsage.ComputeUniform when !image => new(PipelineStages.ComputeShader, ResourceAccess.UniformRead, ResourceLayout.NotApplicable, false),
            ResourceUsage.FragmentSampled when image => new(PipelineStages.FragmentShader, ResourceAccess.SampledRead, ResourceLayout.ShaderReadOnly, false),
            ResourceUsage.ComputeSampled when image => new(PipelineStages.ComputeShader, ResourceAccess.SampledRead, ResourceLayout.ShaderReadOnly, false),
            ResourceUsage.ComputeStorageRead => new(PipelineStages.ComputeShader, ResourceAccess.StorageRead, Layout(ResourceLayout.General), false),
            ResourceUsage.ComputeStorageWrite => new(PipelineStages.ComputeShader, ResourceAccess.StorageWrite, Layout(ResourceLayout.General), true),
            ResourceUsage.ColorAttachmentWrite when image => new(PipelineStages.ColorOutput, ResourceAccess.ColorWrite, ResourceLayout.ColorAttachment, true),
            ResourceUsage.DepthAttachmentWrite when image => new(PipelineStages.DepthTests, ResourceAccess.DepthWrite, ResourceLayout.DepthAttachment, true),
            ResourceUsage.Present when image => new(PipelineStages.Present, ResourceAccess.None, ResourceLayout.Present, false),
            ResourceUsage.HostRead when !image => new(PipelineStages.Host, ResourceAccess.HostRead, ResourceLayout.NotApplicable, false),
            ResourceUsage.HostWrite when !image => new(PipelineStages.Host, ResourceAccess.HostWrite, ResourceLayout.NotApplicable, true),
            _ => throw new ArgumentException($"Usage {usage} is not supported for {kind}.", nameof(usage))
        };
    }

    public static CompiledSynchronizationGraph Compile(IEnumerable<ResourceDescription> resources,
        IEnumerable<SynchronizationPass> passes)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(passes);
        var descriptions = new Dictionary<string, ResourceDescription>(StringComparer.Ordinal);
        var histories = new Dictionary<string, History>(StringComparer.Ordinal);
        foreach (var resource in resources)
        {
            ArgumentNullException.ThrowIfNull(resource);
            ArgumentException.ThrowIfNullOrWhiteSpace(resource.Name);
            if (!Enum.IsDefined(resource.Kind)) throw new ArgumentException($"Invalid resource kind for '{resource.Name}'.");
            if (!descriptions.TryAdd(resource.Name, resource))
                throw new ArgumentException($"Duplicate declaration '{resource.Name}'.");
            bool imported = resource.ImportedInitialUsage.HasValue;
            var initial = imported
                ? Describe(resource.Kind, resource.ImportedInitialUsage!.Value)
                : new UsageState(PipelineStages.None, ResourceAccess.None,
                    resource.Kind == ResourceKind.Image ? ResourceLayout.Undefined : ResourceLayout.NotApplicable, false);
            histories.Add(resource.Name, new History(initial, initial.Stages, initial.Access,
                imported && !initial.Writes, imported && initial.Writes, imported));
        }

        var byName = new Dictionary<string, SynchronizationPass>(StringComparer.Ordinal);
        var logicalPasses = new List<RenderPass>();
        foreach (var pass in passes)
        {
            ArgumentNullException.ThrowIfNull(pass);
            ArgumentException.ThrowIfNullOrWhiteSpace(pass.Name);
            var snapshot = new SynchronizationPass(pass.Name, pass.Uses.ToArray());
            if (!byName.TryAdd(pass.Name, snapshot)) throw new ArgumentException($"Duplicate pass '{pass.Name}'.");
            var reads = new List<string>();
            var writes = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var use in snapshot.Uses)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(use.Resource);
                if (!descriptions.TryGetValue(use.Resource, out var resource))
                    throw new ArgumentException($"Unknown resource '{use.Resource}'.");
                if (!seen.Add(use.Resource)) throw new ArgumentException($"Pass '{pass.Name}' uses '{use.Resource}' more than once; split resource versions.");
                var state = Describe(resource.Kind, use.Usage);
                (state.Writes ? writes : reads).Add(use.Resource);
            }
            logicalPasses.Add(new RenderPass(pass.Name, reads.ToArray(), writes.ToArray()));
        }
        var graph = RenderGraph.Compile(logicalPasses,
            descriptions.Values.Where(x => x.ImportedInitialUsage.HasValue).Select(x => x.Name));

        var barriers = new List<ResourceBarrier>();
        foreach (string name in graph.Order)
        {
            foreach (var use in byName[name].Uses)
            {
                var desc = descriptions[use.Resource];
                var state = Describe(desc.Kind, use.Usage);
                var history = histories[use.Resource];
                ResourceHazard hazard = ResourceHazard.None;
                if (!history.Initialized && !state.Writes)
                    throw new InvalidOperationException($"Resource '{use.Resource}' read before initialization.");
                if (history.HadWrite && !state.Writes) hazard |= ResourceHazard.ReadAfterWrite;
                if (history.HadRead && state.Writes) hazard |= ResourceHazard.WriteAfterRead;
                if (history.HadWrite && state.Writes) hazard |= ResourceHazard.WriteAfterWrite;
                if (history.Last.Layout != state.Layout) hazard |= ResourceHazard.LayoutTransition;
                if (hazard != ResourceHazard.None)
                {
                    // Retain all earlier access scopes rather than forgetting an earlier write
                    // when a resource has multiple readers at different shader stages.
                    barriers.Add(new ResourceBarrier(use.Resource, name,
                        history.PriorStages, history.PriorAccess, state.Stages, state.Access,
                        history.Last.Layout, state.Layout, hazard));
                }
                histories[use.Resource] = new History(state,
                    history.PriorStages | state.Stages, history.PriorAccess | state.Access,
                    history.HadRead || !state.Writes, history.HadWrite || state.Writes, true);
            }
        }
        return new(graph, barriers.ToArray());
    }
}
