using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace OpenBrutal.Generators;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FixedAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Unproven = new("OBF001", "Fixed address required",
        "Cannot verify a fixed address for '{0}'", "Interop", DiagnosticSeverity.Warning, true);
    private static readonly DiagnosticDescriptor Unknown = new("OBF002", "Unknown fixed condition",
        "'{0}' does not name a type parameter in scope", "Interop", DiagnosticSeverity.Warning, true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Unproven, Unknown];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            var fixedType = start.Compilation.GetTypeByMetadataName("Brutal.Attributes.FixedAttribute");
            var conditional = start.Compilation.GetTypeByMetadataName("Brutal.Attributes.FixedWhenAttribute");
            if (fixedType == null || conditional == null) return;
            var rules = new Rules(fixedType, conditional);
            start.RegisterOperationAction(rules.Check, OperationKind.Argument, OperationKind.Return);
            start.RegisterSymbolAction(rules.Validate, SymbolKind.Method, SymbolKind.Property);
        });
    }

    private sealed class Rules(INamedTypeSymbol fixedType, INamedTypeSymbol conditional)
    {
        private static bool Same(ISymbol? x, ISymbol y) => SymbolEqualityComparer.Default.Equals(x, y);

        private static ITypeSymbol? Resolve(ISymbol? owner, string name)
        {
            for (; owner != null; owner = owner.ContainingSymbol)
            {
                if (owner is IMethodSymbol method)
                    foreach (var p in method.TypeParameters)
                        if (p.Name == name) return method.TypeArguments[p.Ordinal];
                if (owner is INamedTypeSymbol type)
                    foreach (var p in type.TypeParameters)
                        if (p.Name == name) return type.TypeArguments[p.Ordinal];
            }
            return null;
        }

        public void Validate(SymbolAnalysisContext context)
        {
            void ValidateAttributes(ImmutableArray<AttributeData> attributes)
            {
                foreach (var attr in attributes)
                    if (Same(attr.AttributeClass, conditional) &&
                        attr.ConstructorArguments is [{ Value: string name }] &&
                        Resolve(context.Symbol, name) == null && attr.ApplicationSyntaxReference is { } node)
                        context.ReportDiagnostic(Diagnostic.Create(Unknown,
                            node.GetSyntax(context.CancellationToken).GetLocation(), name));
            }
            if (context.Symbol is IMethodSymbol method)
            {
                ValidateAttributes(method.GetReturnTypeAttributes());
                foreach (var parameter in method.Parameters) ValidateAttributes(parameter.GetAttributes());
            }
            else ValidateAttributes(context.Symbol.GetAttributes());
        }

        private bool Marked(ITypeSymbol? type)
        {
            if (type == null) return false;
            bool Has(ITypeSymbol t) => t.GetAttributes().Any(a => Same(a.AttributeClass, fixedType));
            if (Has(type) || type.AllInterfaces.Any(Has)) return true;
            for (var parent = type.BaseType; parent != null; parent = parent.BaseType)
                if (Has(parent)) return true;
            return false;
        }

        private bool Requires(ISymbol symbol)
        {
            var attributes = symbol is IMethodSymbol method ? method.GetReturnTypeAttributes() : symbol.GetAttributes();
            foreach (var attr in attributes)
            {
                if (Same(attr.AttributeClass, fixedType)) return true;
                if (Same(attr.AttributeClass, conditional) && attr.ConstructorArguments is [var arg])
                    return Marked(arg.Value is string name ? Resolve(symbol, name) : arg.Value as ITypeSymbol);
            }
            return false;
        }

        private bool Proven(IOperation value)
        {
            if (Marked(value.Type) || value.ConstantValue is { HasValue: true, Value: null }) return true;
            return value switch
            {
                IConversionOperation { OperatorMethod: null } c => Proven(c.Operand),
                IParameterReferenceOperation p => Requires(p.Parameter),
                IFieldReferenceOperation f => Requires(f.Field),
                IPropertyReferenceOperation p => Requires(p.Property),
                IInvocationOperation i => Requires(i.TargetMethod),
                IConditionalOperation { WhenFalse: { } other } c => Proven(c.WhenTrue) && Proven(other),
                _ => false
            };
        }

        public void Check(OperationAnalysisContext context)
        {
            if (context.Operation is IArgumentOperation { Parameter: { RefKind: not RefKind.Out } p } arg &&
                Requires(p) && !Proven(arg.Value))
                context.ReportDiagnostic(Diagnostic.Create(Unproven, arg.Syntax.GetLocation(), p.Name));
            if (context.Operation is IReturnOperation { ReturnedValue: { } value } ret &&
                context.ContainingSymbol is IMethodSymbol method)
            {
                for (var parent = ret.Parent; parent != null; parent = parent.Parent)
                {
                    if (parent is IAnonymousFunctionOperation lambda) { method = lambda.Symbol; break; }
                    if (parent is ILocalFunctionOperation local) { method = local.Symbol; break; }
                }
                if ((Requires(method) || method.AssociatedSymbol is IPropertySymbol property && Requires(property))
                    && !Proven(value))
                    context.ReportDiagnostic(Diagnostic.Create(Unproven, value.Syntax.GetLocation(), method.Name));
            }
        }
    }
}
