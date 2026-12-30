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
    using Brutal.Memory;
    class Lifetimes
    {
        static void Release<T>(System.Span<T> items) where T:unmanaged => Mem.Free(items);
        static void Close(int tag, PtrOwner<int> owner) { owner.Dispose(); }
        static void Forward(PtrOwner<int> item) => Close(owner:item, tag:1);
        static void MaybeClose(PtrOwner<int> item, bool flag) { if (flag) item.Dispose(); }
        static PtrOwner<int> Identity(PtrOwner<int> item) => item;
        static System.Span<int> Tail(System.Span<int> items) => items[1..];
        static void Recursive(PtrOwner<int> item) => Recursive(item);
        static void Third(PtrOwner<int> x) => Forward(x);
        static void Fourth(PtrOwner<int> x) => Third(x);
        static void Fifth(PtrOwner<int> x) => Fourth(x);
        static void Sixth(PtrOwner<int> x) => Fifth(x);
        static void Seventh(PtrOwner<int> x) => Sixth(x);
        static void Both(PtrOwner<int> x, bool flag)
        {
            if (flag) Forward(x);
            else { x.Dispose(); }
        }
        static PtrOwner<int> Choose(bool flag, PtrOwner<int> x) => flag ? Identity(x) : x;
        static void Keep(PtrOwner<int> x) { }
        void Indirect(bool condition)
        {
            var a = new PtrOwner<int>(1);
            MaybeClose(a, false);
            _ = a.Value;
            MaybeClose(flag:true, item:a);
            _ = a.Value; // OBL001
            var b = new PtrOwner<int>(2);
            MaybeClose(b, condition);
            _ = b.Value;
            var alias = Choose(condition, b);
            Both(b, condition);
            _ = alias.Value; // OBL001
            var c = new PtrOwner<int>(3);
            System.Action<PtrOwner<int>> release = Forward;
            var saved = release;
            release = Keep;
            release(c);
            _ = c.Value;
            saved(c);
            _ = c.Value; // OBL001
            saved.Invoke(c); // OBL002
            var d = new PtrOwner<int>(4);
            if (condition) release = Forward;
            release(d);
            _ = d.Value;
        }
        void Depth()
        {
            var a = new PtrOwner<int>(1);
            Sixth(a);
            _ = a.Value; // OBL001
            var b = new PtrOwner<int>(1);
            Seventh(b);
            _ = b.Value;
        }
        void Helpers(bool flag)
        {
            var numbers = Mem.AllocZeroed<int>(new Brutal.ElementCount(4));
            var view = numbers[1..];
            var other = Tail(numbers).Slice(1);
            Release(numbers);
            _ = view[0]; // OBL001
            _ = other[0]; // OBL001
            Release(numbers); // OBL002
            var source = new PtrOwner<int>(1);
            var copy = Identity(source);
            MaybeClose(copy, flag);
            _ = source.Value;
            Forward(copy);
            _ = source.Value; // OBL001
            Close(2, copy); // OBL002
            var x = new PtrOwner<int>(2);
            try { _ = x.Value; }
            finally { x.Dispose(); }
            _ = x.Value; // OBL001
            var last = new PtrOwner<int>(2);
            Recursive(last);
            _ = last.Value;
        }
        void Check(bool condition)
        {
            var values = Mem.AllocZeroed<int>(new Brutal.ElementCount(2));
            var empty = Mem.AllocZeroed<int>(new Brutal.ElementCount(0));
            Mem.Free(empty);
            Mem.Free(empty);
            var alias = values;
            var tail = alias.Slice(1);
            Mem.Free(alias);
            _ = tail[0]; // OBL001
            _ = values[0]; // OBL001
            Mem.Free(values); // OBL002
            values = Mem.AllocZeroed<int>(new Brutal.ElementCount(2));
            _ = values[0];
            _ = alias[0]; // OBL001
            if (condition) Mem.Free(values);
            _ = values.Length;
            var first = new PtrOwner<int>(5);
            var second = first;
            if (condition) first.Dispose();
            else second.Dispose();
            _ = second.Value; // OBL001
            first.Dispose(); // OBL002
            second = new PtrOwner<int>(8);
            _ = second.Value;
            second.Dispose();
            for (int i=0; i<3; i++)
            {
                var item = new PtrOwner<int>(i);
                _ = item.Value;
                item.Dispose();
                _ = item.Value; // OBL001
            }
        }
    }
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
var result = await check.WithAnalyzers([new FixedAnalyzer(), new LifetimeAnalyzer()]).GetAllDiagnosticsAsync();
var lines = check.SyntaxTrees.Single().GetText().Lines;
var expected = lines.Where(l => l.ToString().Contains("// OB"))
    .Select(l => (l.LineNumber, l.ToString().Split("// ")[1])).ToArray();
var actual = result.Where(d => d.Severity >= DiagnosticSeverity.Warning)
    .Select(d => (d.Location.GetLineSpan().StartLinePosition.Line, d.Id)).Order().ToArray();
if (!actual.SequenceEqual(expected)) throw new Exception(string.Join(Environment.NewLine, result));
Console.WriteLine($"Generator contracts and {actual.Length} expected fixed-address and lifetime diagnostics passed.");
