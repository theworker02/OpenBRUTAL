namespace OpenBrutal.Scripting;

public readonly record struct ScriptLocation(string Function, int Line, int Column);
public sealed record ScriptPause(long Tick, ScriptLocation Location, IReadOnlyDictionary<string, double[]> Variables);

/// <summary>Innermost failing statement first, then the calling script statements.</summary>
public sealed class ScriptRuntimeException : Exception
{
    private readonly List<ScriptLocation> _frames = [];
    public IReadOnlyList<ScriptLocation> Frames { get; }
    public long Tick { get; }

    internal ScriptRuntimeException(Exception cause, ScriptLocation location, long tick)
        : base(cause.Message, cause)
    {
        Tick = tick;
        Frames = _frames.AsReadOnly();
        _frames.Add(location);
    }

    internal void AddCaller(ScriptLocation site)
    {
        // An enclosing branch or loop is part of the same function.
        if (_frames[^1].Function != site.Function) _frames.Add(site);
    }
}

public sealed partial class BrutalScript
{
    /// <summary>Instrument one source line. Use line zero for fault locations only.</summary>
    public static BrutalScript ParseDebug(string source, int line = 0, Action<ScriptPause>? onPause = null,
        params HostFunction[] bindings)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (line < 0) throw new ArgumentOutOfRangeException(nameof(line));
        if (line != 0) ArgumentNullException.ThrowIfNull(onPause);
        return Instrument(source, line == 0 ? [] : [line], false, onPause, bindings);
    }

    /// <summary>Capture a set of one-based source lines. Repeated lines count once.</summary>
    public static BrutalScript ParseBreakpoints(string source, ReadOnlySpan<int> lines, Action<ScriptPause> onPause,
        params HostFunction[] bindings)
    {
        ArgumentNullException.ThrowIfNull(onPause);
        if (lines.IsEmpty) throw new ArgumentException("Specify at least one breakpoint.", nameof(lines));
        return Instrument(source, lines, false, onPause, bindings);
    }

    /// <summary>Capture every instrumented statement and expression-bodied function in execution order.</summary>
    public static BrutalScript ParseStepping(string source, Action<ScriptPause> onPause, params HostFunction[] bindings)
    {
        ArgumentNullException.ThrowIfNull(onPause);
        return Instrument(source, [], true, onPause, bindings);
    }

    private static BrutalScript Instrument(string source, ReadOnlySpan<int> lines, bool all,
        Action<ScriptPause>? callback, HostFunction[] bindings)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Length > 65536) throw new FormatException("Source exceeds 65536 characters.");
        var plan = new DebugPlan(source, lines, all, callback);
        var script = Compile(source, bindings, plan);
        foreach (int line in plan.Requested)
            if (!plan.Matched.Contains(line))
                throw new ArgumentException($"No executable statement starts on line {line}.", nameof(lines));
        return script;
    }

    private sealed class DebugPlan
    {
        private readonly List<int> _lines = [0];
        public readonly HashSet<int> Requested = [];
        public readonly HashSet<int> Matched = [];
        public readonly bool All;
        public readonly Action<ScriptPause>? Callback;
        public int RemainingBindings = 65536;

        public DebugPlan(string source, ReadOnlySpan<int> lines, bool all, Action<ScriptPause>? callback)
        {
            All = all;
            foreach (int line in lines)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(line);
                Requested.Add(line);
            }
            Callback = callback;
            for (int i = 0; i < source.Length; i++)
                if (source[i] == '\n') _lines.Add(i + 1);
        }

        public ScriptLocation Locate(int offset, string function)
        {
            int index = _lines.BinarySearch(offset);
            if (index < 0) index = ~index - 1;
            return new(function, index + 1, offset - _lines[index] + 1);
        }
    }

    private readonly record struct Binding(string Name, int Slot, int Count, bool Parameter);

    private sealed class DebugSite(ScriptLocation location, Action<ScriptPause>? callback, Binding[] bindings)
    {
        private void Pause(Frame frame)
        {
            if (callback is null) return;
            if (--frame.Calls[3] < 0) throw new InvalidOperationException("Debug capture budget exceeded.");
            var snapshot = new Dictionary<string, double[]>(bindings.Length, StringComparer.Ordinal);
            foreach (var binding in bindings)
            {
                if ((frame.Calls[3] -= binding.Count) < 0)
                    throw new InvalidOperationException("Debug capture budget exceeded.");
                ReadOnlySpan<double> values = binding.Parameter ? frame.Locals : frame.Globals;
                snapshot.Add(binding.Name, values.Slice(binding.Slot, binding.Count).ToArray());
            }
            callback(new(frame.Tick, location, snapshot));
        }

        public Statement Wrap(Statement execute) => frame =>
        {
            try { Pause(frame); return execute(frame); }
            catch (ScriptRuntimeException error) { error.AddCaller(location); throw; }
            catch (Exception error) { throw new ScriptRuntimeException(error, location, frame.Tick); }
        };

        public Expression Wrap(Expression evaluate) => frame =>
        {
            try { Pause(frame); return evaluate(frame); }
            catch (ScriptRuntimeException error) { error.AddCaller(location); throw; }
            catch (Exception error) { throw new ScriptRuntimeException(error, location, frame.Tick); }
        };
    }

    private sealed partial class Parser
    {
        private DebugSite Site(DebugPlan plan, int position, string function)
        {
            var location = plan.Locate(position, function);
            if (!plan.All && !plan.Requested.Contains(location.Line)) return new(location, null, []);
            plan.Matched.Add(location.Line);
            if ((plan.RemainingBindings -= _globals.Count + _parameters.Count) < 0)
                throw Error("Too many breakpoint bindings across debug sites.");
            var bindings = new List<Binding>();
            foreach (var (name, slot) in _globals)
                if (!_parameters.ContainsKey(name))
                    bindings.Add(new(name, slot, _lengths.GetValueOrDefault(name, 1), false));
            foreach (var (name, slot) in _parameters)
                bindings.Add(new(name, slot, 1, true));
            return new(location, plan.Callback, bindings.ToArray());
        }
    }
}
