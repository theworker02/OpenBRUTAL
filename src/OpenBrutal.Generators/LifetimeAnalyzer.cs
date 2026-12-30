using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace OpenBrutal.Generators;

/// <summary>Forward must analysis for explicit releases of local OpenBRUTAL allocations.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LifetimeAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Expired = new("OBL001", "Use after release",
        "'{0}' was released on every tracked path", "Lifetime", DiagnosticSeverity.Warning, true);
    private static readonly DiagnosticDescriptor Duplicate = new("OBL002", "Repeated release",
        "'{0}' has already been released", "Lifetime", DiagnosticSeverity.Warning, true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Expired, Duplicate];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            var mem = start.Compilation.GetTypeByMetadataName("Brutal.Memory.Mem");
            var owner = start.Compilation.GetTypeByMetadataName("Brutal.Memory.PtrOwner`1");
            if (mem == null || owner == null) return;
            start.RegisterOperationBlockAction(new Rules(mem, owner).Analyze);
        });
    }

    private readonly record struct Binding(IOperation Origin, bool Released = false, bool Slice = false);

    private sealed class State : Dictionary<ILocalSymbol, Binding>
    {
        public State() : base(SymbolEqualityComparer.Default) { }
        public State(State other) : base(other, SymbolEqualityComparer.Default) { }

        public bool Intersect(State incoming)
        {
            int before = Count;
            foreach (var entry in this.ToArray())
                if (!incoming.TryGetValue(entry.Key, out var value) || entry.Value != value)
                    Remove(entry.Key);
            return Count != before;
        }
    }

    private sealed class Rules(INamedTypeSymbol mem, INamedTypeSymbol owner)
    {
        private static bool Same(ISymbol? a, ISymbol b) => SymbolEqualityComparer.Default.Equals(a, b);

        public void Analyze(OperationBlockAnalysisContext context)
        {
            foreach (var body in context.OperationBlocks.OfType<IBlockOperation>())
            {
                if (!body.Descendants().OfType<IInvocationOperation>().Any(i =>
                    i.TargetMethod.Name is "Free" or "Dispose")) continue;
                var graph = context.GetControlFlowGraph(body);
                var inputs = new State?[graph.Blocks.Length];
                var pending = new Queue<BasicBlock>();
                inputs[0] = new State();
                pending.Enqueue(graph.Blocks[0]);
                while (pending.TryDequeue(out var block))
                {
                    context.CancellationToken.ThrowIfCancellationRequested();
                    var output = new State(inputs[block.Ordinal]!);
                    Transfer(block, output, null);
                    Propagate(block.FallThroughSuccessor);
                    Propagate(block.ConditionalSuccessor);

                    void Propagate(ControlFlowBranch? branch)
                    {
                        if (branch?.Destination is not { IsReachable: true } next) return;
                        // Finally bodies can reassign or release locals on this edge.
                        var state = branch.FinallyRegions.IsEmpty ? output : new State();
                        if (inputs[next.Ordinal] is { } input)
                        {
                            if (!input.Intersect(state)) return;
                        }
                        else inputs[next.Ordinal] = new State(state);
                        pending.Enqueue(next);
                    }
                }
                // Report only after loop and join states have stabilized.
                foreach (var block in graph.Blocks)
                    if (inputs[block.Ordinal] is { } input)
                        Transfer(block, new State(input), context.ReportDiagnostic);
            }
        }

        private void Transfer(BasicBlock block, State state, Action<Diagnostic>? report)
        {
            foreach (var operation in block.Operations) Visit(operation);
            if (block.BranchValue != null) Visit(block.BranchValue);

            void Visit(IOperation operation)
            {
                if (operation is ISimpleAssignmentOperation { Target: ILocalReferenceOperation target } assignment)
                {
                    Visit(assignment.Value);
                    var value = assignment.Value;
                    if (value is IConversionOperation { OperatorMethod: null } conversion) value = conversion.Operand;
                    if (value is IObjectCreationOperation creation && Same(creation.Type?.OriginalDefinition, owner)
                        || value is IInvocationOperation allocation && allocation.TargetMethod.Name == "AllocZeroed"
                            && Same(allocation.TargetMethod.ContainingType, mem)
                            && allocation.Arguments[0].Value is not (IDefaultValueOperation or
                                IObjectCreationOperation { Arguments: [] or [{ Value.ConstantValue.Value: 0 }] }))
                    {
                        // A loop may revisit this allocation site with different live aliases.
                        foreach (var pair in state.ToArray())
                            if (pair.Value.Origin == value && !pair.Value.Released) state.Remove(pair.Key);
                        state[target.Local] = new Binding(value);
                    }
                    else if (value is ILocalReferenceOperation source && state.TryGetValue(source.Local, out var binding))
                        state[target.Local] = binding;
                    else if (value is IInvocationOperation { TargetMethod.Name: "Slice",
                        Instance: ILocalReferenceOperation receiver } &&
                        state.TryGetValue(receiver.Local, out var parent))
                        state[target.Local] = parent with { Slice = true };
                    else state.Remove(target.Local);
                    return;
                }
                if (operation is IInvocationOperation call)
                {
                    var method = call.TargetMethod;
                    if (method.Name == "Free" && Same(method.ContainingType, mem) &&
                        call.Arguments is [{ Value: ILocalReferenceOperation span }])
                    {
                        Release(span);
                        return;
                    }
                    if (method.Name == "Dispose" && Same(method.ContainingType.OriginalDefinition, owner)
                        && call.Instance is ILocalReferenceOperation instance)
                    {
                        Release(instance);
                        return;
                    }
                }
                if (operation is IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out,
                    Value: ILocalReferenceOperation output })
                {
                    state.Remove(output.Local);
                    return;
                }
                if (operation is ILocalReferenceOperation local && !operation.IsImplicit &&
                    state.TryGetValue(local.Local, out var tracked) && tracked.Released)
                    report?.Invoke(Diagnostic.Create(Expired, local.Syntax.GetLocation(), local.Local.Name));
                foreach (var child in operation.ChildOperations) Visit(child);
            }

            void Release(ILocalReferenceOperation local)
            {
                if (!state.TryGetValue(local.Local, out var tracked)) return;
                if (tracked.Released)
                {
                    report?.Invoke(Diagnostic.Create(Duplicate, local.Syntax.GetLocation(), local.Local.Name));
                    return;
                }
                if (tracked.Slice) return;
                foreach (var pair in state.ToArray())
                    if (pair.Value.Origin == tracked.Origin) state[pair.Key] = pair.Value with { Released = true };
            }
        }
    }
}
