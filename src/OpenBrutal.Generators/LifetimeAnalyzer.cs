using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp.Syntax;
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
            start.RegisterOperationBlockAction(new Rules(mem, owner, start.Compilation).Analyze);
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

    private sealed class Rules(INamedTypeSymbol mem, INamedTypeSymbol owner, Compilation compilation)
    {
        private static bool Same(ISymbol? a, ISymbol b) => SymbolEqualityComparer.Default.Equals(a, b);

        // Only summarize a single unconditional expression with a direct parameter.
        // The cache is scoped to one compilation. Unknown or recursive wrappers stay opaque.
        private enum Effect { None, Release, Alias, Slice }
        private readonly record struct Summary(Effect Action, int Slot);
        private readonly ConcurrentDictionary<IMethodSymbol, Summary> cache = new(SymbolEqualityComparer.Default);

        private Summary Describe(IMethodSymbol method, int depth = 0, IInvocationOperation? call = null)
        {
            method = method.OriginalDefinition;
            if (method.Name == "Free" && Same(method.ContainingType, mem))
                return new Summary(Effect.Release, 0);
            if (method.Name == "Dispose" && Same(method.ContainingType, owner))
                return new Summary(Effect.Release, -1);
            if (!method.IsStatic || method.MethodKind != MethodKind.Ordinary || method.IsAsync ||
                method.DeclaringSyntaxReferences.Length != 1 || depth >= 6) return default;
            // Nested lookups have a smaller depth budget. Never reuse a top-level
            // result there or diagnostics could depend on concurrent analysis order.
            if (depth == 0 && cache.TryGetValue(method, out var known)) return known;
            if (method.DeclaringSyntaxReferences[0].GetSyntax() is not MethodDeclarationSyntax declaration ||
                !compilation.ContainsSyntaxTree(declaration.SyntaxTree)) return default;

            var model = compilation.GetSemanticModel(declaration.SyntaxTree);
            Summary result;
            if (declaration.Body?.Statements is [IfStatementSyntax branch])
            {
                var yes = StatementEffect(branch.Statement);
                var no = StatementEffect(branch.Else?.Statement);
                if (yes == no) result = yes;
                else if (depth == 0 && call != null &&
                    model.GetOperation(branch.Condition) is IParameterReferenceOperation condition &&
                    Argument(call, condition.Parameter.Ordinal)?.ConstantValue.Value is bool flag)
                    return flag ? yes : no; // A call-site fact must never enter the method cache.
                else return default;
            }
            else
            {
                result = declaration.ExpressionBody is { } expression
                    ? ExpressionEffect(model.GetOperation(expression.Expression), depth)
                    : StatementEffect(declaration.Body);
            }
            if (depth == 0) cache.TryAdd(method, result);
            return result;

            Summary StatementEffect(StatementSyntax? statement)
            {
                if (statement is BlockSyntax { Statements: [var only] }) statement = only;
                var value = statement switch
                {
                    ExpressionStatementSyntax e => e.Expression,
                    ReturnStatementSyntax r => r.Expression,
                    _ => null
                };
                return value == null ? default : ExpressionEffect(model.GetOperation(value), depth);
            }
        }

        private Summary ExpressionEffect(IOperation? operation, int depth)
        {
            if (operation is IConditionalOperation conditional)
            {
                var left = ExpressionEffect(conditional.WhenTrue, depth);
                return left == ExpressionEffect(conditional.WhenFalse, depth) ? left : default;
            }
            var action = Effect.Alias;
            if (operation is IInvocationOperation invocation)
            {
                var summary = Describe(invocation.TargetMethod, depth + 1);
                if (summary.Action == Effect.None)
                {
                    if (invocation.TargetMethod.Name != "Slice" || invocation.Instance is not IParameterReferenceOperation)
                        return default;
                    action = Effect.Slice;
                    operation = invocation.Instance;
                }
                else
                {
                    action = summary.Action;
                    operation = Argument(invocation, summary.Slot);
                }
            }
            else if (operation is IImplicitIndexerReferenceOperation range && range.Argument is IRangeOperation)
            {
                action = Effect.Slice;
                operation = range.Instance;
            }
            if (operation is not IParameterReferenceOperation parameter || parameter.Parameter.RefKind != RefKind.None)
                return default;
            return new Summary(action, parameter.Parameter.Ordinal);
        }

        private static IOperation? Argument(IInvocationOperation call, int slot) =>
            slot == -1 ? call.Instance : call.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == slot)?.Value;

        public void Analyze(OperationBlockAnalysisContext context)
        {
            foreach (var body in context.OperationBlocks.OfType<IBlockOperation>())
            {
                if (!body.Descendants().Any(op =>
                    op is IObjectCreationOperation creation && Same(creation.Type?.OriginalDefinition, owner) ||
                    op is IInvocationOperation { TargetMethod.Name: "AllocZeroed" })) continue;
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
                        var state = output;
                        foreach (var region in branch.FinallyRegions)
                        {
                            // Replay straight-line cleanup only on normal exits from the try.
                            if (region.FirstBlockOrdinal != region.LastBlockOrdinal)
                            {
                                state = new State();
                                break;
                            }
                            state = new State(state);
                            Transfer(graph.Blocks[region.FirstBlockOrdinal], state, null);
                        }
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

            Summary Resolve(IInvocationOperation invocation)
            {
                var method = invocation.TargetMethod;
                if (method.MethodKind == MethodKind.DelegateInvoke &&
                    invocation.Instance is ILocalReferenceOperation local &&
                    state.TryGetValue(local.Local, out var target) &&
                    target.Origin is IMethodReferenceOperation reference)
                    method = reference.Method;
                return Describe(method, call: invocation);
            }

            Binding? Borrow(IOperation value)
            {
                if (value is ILocalReferenceOperation local && state.TryGetValue(local.Local, out var found))
                    return found;
                if (value is IImplicitIndexerReferenceOperation range && range.Argument is IRangeOperation &&
                    Borrow(range.Instance) is { } view)
                    return view with { Slice = true };
                if (value is not IInvocationOperation call) return null;
                if (call is { TargetMethod.Name: "Slice", Instance: { } receiver } && Borrow(receiver) is { } slice)
                    return slice with { Slice = true };
                var summary = Resolve(call);
                if (summary.Action is not (Effect.Alias or Effect.Slice) ||
                    Argument(call, summary.Slot) is not { } argument || Borrow(argument) is not { } original)
                    return null;
                return original with { Slice = original.Slice || summary.Action == Effect.Slice };
            }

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
                    else if (value is IDelegateCreationOperation { Target: IMethodReferenceOperation reference }
                        && reference.Method.IsStatic && reference.Instance == null)
                        state[target.Local] = new Binding(reference);
                    else if (Borrow(value) is { } borrowed)
                        state[target.Local] = borrowed;
                    else state.Remove(target.Local);
                    return;
                }
                if (operation is ICompoundAssignmentOperation { Target: ILocalReferenceOperation changed }
                    && changed.Type?.TypeKind == TypeKind.Delegate)
                    state.Remove(changed.Local);
                if (operation is IInvocationOperation call)
                {
                    var summary = Resolve(call);
                    if (summary.Action == Effect.Release &&
                        Argument(call, summary.Slot) is ILocalReferenceOperation released)
                    {
                        foreach (var argument in call.Arguments)
                            if (argument.Value != released) Visit(argument);
                        Release(released);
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
