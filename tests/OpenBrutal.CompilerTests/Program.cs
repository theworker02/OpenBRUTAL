using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using OpenBrutal.Generators;

var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
    .Append(typeof(Brutal.INullable).Assembly.Location).Distinct()
    .Select(path => MetadataReference.CreateFromFile(path)).ToArray();

CSharpCompilation Compile(string source) => CSharpCompilation.Create("Consumer",
    [CSharpSyntaxTree.ParseText(source)], refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

void Handles(string source, int count, params string[] expected)
{
    var driver = CSharpGeneratorDriver.Create(new HandleGenerator())
        .RunGeneratorsAndUpdateCompilation(Compile("using Brutal.Interop; " + source), out var result, out var diagnostics);
    var errors = result.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    if (driver.GetRunResult().GeneratedTrees.Length != count ||
        !diagnostics.Select(d => d.Id).SequenceEqual(expected) || (expected.Length == 0 && errors.Length > 0))
        throw new Exception(string.Join(Environment.NewLine, diagnostics.Concat(errors)));
}

Handles("""
    namespace A { [InteropHandle] public readonly partial struct Id : IInteropHandle<uint, Id> { } }
    namespace B { [InteropHandle] public readonly partial record struct Id(nint Pointer) : IInteropHandle<nint, Id>; }
    namespace @event { [InteropHandle] internal partial struct @class : IInteropHandle<byte,@class>
    { public bool IsNull() => Pointer == 255; } }
    """, 3);
Handles("""
    [InteropHandle] readonly record struct Manual(uint Pointer) : IInteropHandle<uint,Manual>
    { public bool IsNull() => Pointer == 0; }
    """, 0);
Handles("[InteropHandle] partial struct Bad { }", 0, "OBG001");
Handles("[InteropHandle] struct Bad : IInteropHandle<uint,Bad> { }", 0, "OBG001");

var check = Compile("""
    using Brutal.Attributes;
    [Fixed] sealed class Stable { }
    class Ordinary { }
    class Consumer<T>
    {
        static void Accept([Fixed] object item) { }
        static void Maybe<U>([FixedWhen(nameof(U))] object item) { }
        [return: FixedWhen(nameof(T))] public object Read([Fixed] object input) => input;
        [Fixed] public object BadProperty => new object(); // OBF001
        [return: Fixed] static object BadReturn(object input) => input; // OBF001
        static void BadName([FixedWhen("Typo")] object x) { } // OBF002
        static void Direct([FixedWhen(typeof(Stable))] object x) { }
        void Test([Fixed] object ok, object unknown, bool flag)
        {
            Accept(ok);
            Accept(new Stable());
            Accept(unknown); // OBF001
            Maybe<Stable>(unknown); // OBF001
            Maybe<Ordinary>(unknown);
            Direct(unknown); // OBF001
            Accept(new Consumer<Stable>().Read(ok));
            Accept(new Consumer<Ordinary>().Read(ok)); // OBF001
            Accept(flag ? ok : unknown); // OBF001
            Accept(flag ? ok : new Stable());
        }
    }
    """);
var result = await check.WithAnalyzers([new FixedAnalyzer()]).GetAllDiagnosticsAsync();
var lines = check.SyntaxTrees.Single().GetText().Lines;
var expected = lines.Where(l => l.ToString().Contains("// OBF"))
    .Select(l => (l.LineNumber, l.ToString().Split("// ")[1])).ToArray();
var actual = result.Where(d => d.Severity >= DiagnosticSeverity.Warning)
    .Select(d => (d.Location.GetLineSpan().StartLinePosition.Line, d.Id)).Order().ToArray();
if (!actual.SequenceEqual(expected)) throw new Exception(string.Join(Environment.NewLine, result));
Console.WriteLine($"Generator contracts and {actual.Length} expected fixed-address diagnostics passed.");
