using System.Globalization;

namespace OpenBrutal.Scripting;

/// <summary>The argument span is borrowed for this call only.</summary>
public delegate double ScriptCallback(ReadOnlySpan<double> arguments);
public readonly record struct ScriptTrace(int Line, string Label, double Value);
public sealed record HostFunction(string Name, int Arity, ScriptCallback Callback);

/// <summary>A parsed numeric program. Runs use isolated variables and may execute concurrently.</summary>
public sealed partial class BrutalScript
{
    private enum Flow { Next, Return, Break, Continue }
    private readonly record struct Outcome(Flow Flow, double Value = 0);
    private delegate Outcome Statement(Frame frame);
    private delegate double Expression(Frame frame);
    private sealed record Signature(Dictionary<string, int> Slots, int Required, double[] Defaults);
    private sealed record Function(int Arity, Expression Body, Signature? Parameters = null);
    private readonly ref struct Frame(Span<double> globals, ReadOnlySpan<double> locals, Span<int> calls, int depth, Action<ScriptTrace>? trace, long tick)
    {
        public readonly Span<double> Globals = globals;
        public readonly ReadOnlySpan<double> Locals = locals;
        public readonly Action<ScriptTrace>? Trace = trace;
        public readonly Span<int> Calls = calls;
        public readonly int Depth = depth;
        public readonly long Tick = tick;
    }
    private readonly List<(Statement Execute, bool InitializeOnce)> _statements = [];
    private readonly Dictionary<string, (int Start, int Count)> _state = new(StringComparer.Ordinal);
    private readonly List<string> _names = [];
    private readonly Dictionary<string, int> _inputOrder = new(StringComparer.Ordinal);
    public IReadOnlyList<string> InputNames { get; }
    private readonly List<int> _inputs = [];
    private int _slotCount;
    private Expression _result = null!;

    private BrutalScript() => InputNames = _names.AsReadOnly();

    public static BrutalScript Parse(string source) => Parse(source, []);

    /// <summary>Compile against explicit, trusted host callbacks. Bindings are fixed at parse time.</summary>
    public static BrutalScript Parse(string source, params HostFunction[] bindings) =>
        Compile(source, bindings, null);

    private static BrutalScript Compile(string source, HostFunction[] bindings, DebugPlan? debug)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(source);
        if (source.Length > 65536) throw new FormatException("Source exceeds 65536 characters.");
        var parser = new Parser(source, debug);
        foreach (var binding in bindings) parser.Bind(binding);
        var program = parser.Parse();
        program._identity = Identity(source, bindings);
        return program;
    }

    public double Run(params double[] inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return Evaluate(inputs);
    }

    /// <summary>Bind every declared input once using exact, case-sensitive names.</summary>
    public double RunNamed(IReadOnlyDictionary<string, double> inputs) => EvaluateNamed(inputs, null);

    private double EvaluateNamed(IReadOnlyDictionary<string, double> inputs, Session? session)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Count != _names.Count) throw new ArgumentException("Expected exactly the declared inputs.", nameof(inputs));
        Span<double> ordered = inputs.Count <= 64 ? stackalloc double[inputs.Count] : new double[inputs.Count];
        ordered.Fill(double.NaN);
        foreach (var (name, value) in inputs)
        {
            if (!_inputOrder.TryGetValue(name, out int index))
                throw new ArgumentException($"Unknown input '{name}'.", nameof(inputs));
            ordered[index] = value;
        }
        return session is null ? Evaluate(ordered) : session.Step(ordered);
    }

    public double RunTraced(ReadOnlySpan<double> inputs, Action<ScriptTrace> trace) =>
        Evaluate(inputs, trace ?? throw new ArgumentNullException(nameof(trace)));

    private double Evaluate(ReadOnlySpan<double> inputs, Action<ScriptTrace>? trace = null)
    {
        // Names resolve at parse time. Every slot is assigned before any expression can read it.
        Span<double> globals = _slotCount <= 64 ? stackalloc double[_slotCount] : new double[_slotCount];
        return Evaluate(inputs, globals, 0, trace);
    }

    private double Evaluate(ReadOnlySpan<double> inputs, Span<double> globals, long tick, Action<ScriptTrace>? trace)
    {
        if (inputs.Length != _inputs.Count)
            throw new ArgumentException($"Expected {_inputs.Count} finite input values.", nameof(inputs));
        for (int i = 0; i < inputs.Length; i++)
        {
            if (!double.IsFinite(inputs[i])) throw new ArgumentException("Expected finite input.", nameof(inputs));
            globals[_inputs[i]] = inputs[i];
        }
        // Function calls, loop iterations and trace statements have independent per-run budgets.
        Span<int> calls = stackalloc int[] { 10000, 10000, 10000, 1_000_000 };
        var frame = new Frame(globals, [], calls, 0, trace, tick);
        foreach (var (execute, once) in _statements)
        {
            if (tick != 0 && once) continue;
            if (execute(frame) is { Flow: Flow.Return } result) return result.Value;
        }
        return _result(frame);
    }

    private sealed partial class Parser(string source, DebugPlan? debug)
    {
        private readonly Dictionary<string, int> _globals = [];
        private readonly Dictionary<string, Function> _functions = new();
        private readonly Dictionary<string, int> _parameters = [];
        private readonly HashSet<string> _constants = [];
        private readonly Dictionary<string, int> _lengths = [];
        private int _functionBase;
        private string? _functionName;
        private int _nextSlot;
        private int _blockDepth;
        private int _loopDepth;
        private int _pos;
        private int _depth;

        private FormatException Error(string message)
        {
            var prefix = source.AsSpan(0, _pos);
            return new FormatException($"Line {prefix.Count('\n') + 1}, column {_pos - prefix.LastIndexOf('\n')}: {message}");
        }

        private char Peek()
        {
            while (_pos < source.Length)
            {
                if (char.IsWhiteSpace(source[_pos])) { _pos++; continue; }
                if (source[_pos] != '#') return source[_pos];
                while (_pos < source.Length && source[_pos] != '\n') _pos++;
            }
            return '\0';
        }

        private bool Take(char token)
        {
            if (Peek() != token) return false;
            _pos++;
            return true;
        }

        private void Require(char token)
        {
            if (!Take(token)) throw Error($"Expected '{token}'.");
        }

        private string Name()
        {
            if (!char.IsAsciiLetter(Peek()) && Peek() != '_') throw Error("Expected a name.");
            int start = _pos++;
            while (_pos < source.Length && (char.IsAsciiLetterOrDigit(source[_pos]) || source[_pos] == '_')) _pos++;
            return source[start.._pos];
        }

        private static int Arity(string name) => name switch
        {
            "abs" or "sqrt" or "sin" or "cos" or "floor" or "ceil" or "sign" or "round" => 1,
            "min" or "max" or "pow" or "atan2" or "hypot" => 2,
            "clamp" or "lerp" or "approach" => 3,
            _ => -1
        };

        public void Bind(HostFunction binding)
        {
            ArgumentNullException.ThrowIfNull(binding);
            ArgumentNullException.ThrowIfNull(binding.Callback);
            string name = binding.Name;
            if (string.IsNullOrEmpty(name) || (!char.IsAsciiLetter(name[0]) && name[0] != '_') ||
                name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') || Reserved(name) ||
                name == "len" || _functions.ContainsKey(name))
                throw new ArgumentException("Invalid, reserved or duplicate host function name.", nameof(binding));
            if (binding.Arity is < 0 or > 64) throw new ArgumentOutOfRangeException(nameof(binding));
            _functions.Add(name, new Function(binding.Arity, frame => Finite(binding.Callback(frame.Locals))));
        }

        private static bool Reserved(string name) => name is "for" or "break" or "continue" or "let" or "fn" or "input" or "return" or "if" or "else" or "repeat" or "while" or "const"
                or "true" or "false" || Arity(name) >= 0;

        private string NewName()
        {
            string name = Name();
            if (Reserved(name) ||
                name == _functionName || _parameters.ContainsKey(name) ||
                _functions.ContainsKey(name) || _globals.ContainsKey(name))
                throw Error($"Reserved or duplicate name '{name}'.");
            return name;
        }

        public BrutalScript Parse()
        {
            var program = new BrutalScript();
            bool controlStarted = false;
            while (true)
            {
                string keyword = Name();
                int position = _pos - keyword.Length;
                if (keyword == "return")
                {
                    program._result = DebugExpression(position, "<main>");
                    program._slotCount = _nextSlot;
                    Require(';');
                    Peek();
                    if (_pos != source.Length) throw Error("Unexpected text after return.");
                    return program;
                }
                if (keyword == "state" && (char.IsAsciiLetter(Peek()) || Peek() == '_'))
                {
                    if (controlStarted) throw Error("Declare state before top-level control flow.");
                    var names = new List<string>();
                    program._statements.Add((ParseStatement("let", names, position), true));
                    string stateName = names.Single();
                    program._state.Add(stateName, (_globals[stateName], _lengths.GetValueOrDefault(stateName, 1)));
                    continue;
                }
                if (keyword == "input")
                {
                    string name = NewName();
                    program._inputs.Add(_nextSlot);
                    program._inputOrder.Add(name, program._names.Count);
                    program._names.Add(name);
                    _globals.Add(name, _nextSlot++);
                }
                else if (keyword == "fn")
                {
                    string name = NewName();
                    Require('(');
                    var defaults = new List<double>();
                    if (!Take(')'))
                    {
                        do
                        {
                            string parameter = NewName();
                            if (parameter == name || !_parameters.TryAdd(parameter, _parameters.Count)) throw Error("Duplicate parameter name.");
                            if (Take('=')) defaults.Add(DefaultValue());
                            else if (defaults.Count != 0) throw Error("Required parameters must precede optional ones.");
                        } while (Take(','));
                        Require(')');
                    }
                    var signature = new Signature(new(_parameters), _parameters.Count - defaults.Count, defaults.ToArray());
                    if (Peek() == '{')
                    {
                        // No recursion or forward calls. Each function owns disjoint slots per run.
                        _functionBase = _nextSlot;
                        _functionName = name;
                        var body = Block(requireReturn: true);
                        _functionName = null;
                        _functionBase = 0;
                        _functions.Add(name, new Function(_parameters.Count, frame =>
                            body(frame) is { Flow: Flow.Return } result ? result.Value : throw new InvalidOperationException("Missing function return."), signature));
                        _parameters.Clear();
                        continue;
                    }
                    Require('=');
                    _functions.Add(name, new Function(_parameters.Count, DebugExpression(position, name), signature));
                    _parameters.Clear();
                }
                else
                {
                    if (keyword is "if" or "for" or "while" or "repeat" || (keyword == "do" && Peek() == '{'))
                        controlStarted = true;
                    program._statements.Add((ParseStatement(keyword, null, position), false));
                    continue;
                }
                Require(';');
            }
        }

        private Statement Block(bool requireReturn = false)
        {
            if (++_blockDepth > 32) throw Error("Block nesting limit exceeded.");
            Require('{');
            var statements = new List<Statement>();
            var declared = new List<string>();
            string? last = null;
            while (!Take('}'))
            {
                if (Peek() == '\0') throw Error("Expected '}'.");
                last = Name();
                statements.Add(ParseStatement(last, declared, _pos - last.Length));
            }
            if (requireReturn && last != "return") throw Error("Function block must end with return.");
            foreach (string name in declared)
            {
                _globals.Remove(name);
                _constants.Remove(name);
                _lengths.Remove(name);
            }
            _blockDepth--;
            return frame =>
            {
                foreach (var statement in statements)
                    if (statement(frame) is { Flow: not Flow.Next } result) return result;
                return default;
            };
        }

        private Statement ParseStatement(string keyword, List<string>? declared, int position)
        {
            if (debug == null) return StatementBody(keyword, declared);
            var site = Site(debug, position, _functionName ?? "<main>");
            var execute = StatementBody(keyword, declared);
            return site.Wrap(execute);
        }

        private Expression DebugExpression(int position, string function)
        {
            if (debug == null) return Conditional();
            var site = Site(debug, position, function);
            return site.Wrap(Conditional());
        }

        private Statement StatementBody(string keyword, List<string>? declared)
        {
            if (keyword == "trace" && Take('('))
            {
                int line = source.AsSpan(0, _pos).Count('\n') + 1;
                string label = Message();
                Require(',');
                var expression = Conditional();
                Require(')');
                Require(';');
                return frame =>
                {
                    if (--frame.Calls[2] < 0) throw new InvalidOperationException("Trace limit exceeded.");
                    double value = expression(frame);
                    frame.Trace?.Invoke(new(line, label, value));
                    return default;
                };
            }
            if (keyword == "assert" && Take('('))
            {
                int line = source.AsSpan(0, _pos).Count('\n') + 1;
                var check = Conditional();
                string suffix = Take(',') ? ": " + Message() : ".";
                Require(')');
                Require(';');
                return frame =>
                {
                    if (check(frame) == 0) throw new InvalidOperationException($"Assertion failed at line {line}{suffix}");
                    return default;
                };
            }
            if (keyword == "return")
            {
                var result = Conditional();
                Require(';');
                return frame => new Outcome(Flow.Return, result(frame));
            }
            if (keyword is "break" or "continue")
            {
                if (_loopDepth == 0) throw Error($"'{keyword}' requires an enclosing loop.");
                Require(';');
                var control = new Outcome(keyword == "break" ? Flow.Break : Flow.Continue);
                return _ => control;
            }
            if (keyword == "for") return ForLoop();
            if (keyword == "do" && Peek() == '{')
            {
                var body = LoopBody();
                if (Name() != "while") throw Error("Expected while after do block.");
                Require('(');
                var test = Conditional();
                Require(')');
                Require(';');
                return frame =>
                {
                    do
                    {
                        if (--frame.Calls[1] < 0) throw new InvalidOperationException("Loop iteration limit exceeded.");
                        var outcome = body(frame);
                        if (outcome.Flow == Flow.Break) break;
                        if (outcome.Flow == Flow.Return) return outcome;
                    } while (test(frame) != 0);
                    return default;
                };
            }
            if (keyword is "input" or "fn") throw Error("Inputs and functions must be declared at top level.");
            if (keyword is "if" or "repeat" or "while")
            {
                Require('(');
                var test = Conditional();
                Require(')');
                var body = keyword == "if" ? Block() : LoopBody();
                if (keyword == "if")
                {
                    Statement? other = null;
                    int start = _pos;
                    if (Peek() == 'e' && Name() == "else")
                    {
                        if (Peek() == '{') other = Block();
                        else
                        {
                            if (Name() != "if") throw Error("Expected if or a block after else.");
                            if (++_blockDepth > 32) throw Error("Conditional nesting limit exceeded.");
                            other = ParseStatement("if", null, _pos - 2);
                            _blockDepth--;
                        }
                    }
                    else _pos = start;
                    return frame => test(frame) != 0 ? body(frame) : other?.Invoke(frame) ?? default;
                }
                bool repeat = keyword == "repeat";
                return frame =>
                {
                    double count = repeat ? test(frame) : 0;
                    if (count < 0 || count != Math.Truncate(count))
                        throw new ArgumentOutOfRangeException("count", "Repeat count must be a nonnegative integer.");
                    for (int i = 0; repeat ? i < count : test(frame) != 0; i++)
                    {
                        if (--frame.Calls[1] < 0) throw new InvalidOperationException("Loop iteration limit exceeded.");
                        var outcome = body(frame);
                        if (outcome.Flow == Flow.Break) break;
                        if (outcome.Flow == Flow.Return) return outcome;
                    }
                    return default;
                };
            }

            bool declaration = keyword is "let" or "const";
            string name = declaration ? NewName() : keyword;
            if (!declaration && !_globals.ContainsKey(name)) throw Error($"Unknown variable '{name}'.");
            if (_constants.Contains(name)) throw Error($"Cannot assign constant '{name}'.");
            if (!declaration && _globals[name] < _functionBase)
                throw Error("Functions cannot change outer variables.");
            Expression? index = declaration ? null : Index(name);
            char op = '=';
            if (!declaration && Peek() is '+' or '-' or '*' or '/' or '%')
            {
                op = source[_pos++];
                if (_pos >= source.Length || source[_pos] != '=') throw Error("Expected compound assignment.");
            }
            Require('=');
            if (declaration && Take('['))
            {
                int mark = _pos;
                if (Peek() == 'f' && Name() == "for")
                    return Comprehension(name, keyword == "const", declared);
                _pos = mark;
                var elements = new List<Expression>();
                if (Peek() == ']') throw Error("Expected a nonempty numeric array.");
                do { elements.Add(Conditional()); } while (Take(','));
                Require(']');
                Require(';');
                int startSlot = _nextSlot;
                _nextSlot += elements.Count;
                _globals.Add(name, startSlot);
                _lengths.Add(name, elements.Count);
                declared?.Add(name);
                if (keyword == "const") _constants.Add(name);
                return frame =>
                {
                    for (int i = 0; i < elements.Count; i++)
                        frame.Globals[startSlot + i] = elements[i](frame);
                    return default;
                };
            }
            var value = Conditional();
            Require(';');
            if (declaration)
            {
                _globals.Add(name, _nextSlot++);
                declared?.Add(name);
                if (keyword == "const") _constants.Add(name);
            }
            int slot = _globals[name];
            return frame =>
            {
                int destination = index is null ? slot : slot + (int)index(frame);
                double right = value(frame);
                ref double left = ref frame.Globals[destination];
                left = op == '=' ? right : Arithmetic(left, op, right);
                return default;
            };
        }

        private Statement Comprehension(string name, bool immutable, List<string>? declared)
        {
            string counter = NewName();
            if (counter == name || Name() != "in") throw Error("Expected a distinct index followed by 'in'.");
            string sourceName = Name();
            int length, sourceSlot = -1;
            if (sourceName == "range" && Take('('))
            {
                Peek();
                double count = Number();
                if (count < 1 || count > 10000 || count != Math.Truncate(count))
                    throw Error("Comprehension length must be an integer from 1 to 10000.");
                length = (int)count;
                Require(')');
            }
            else
            {
                if (_parameters.ContainsKey(sourceName) || !_lengths.TryGetValue(sourceName, out length))
                    throw Error("Expected an array or range(length).");
                sourceSlot = _globals[sourceName];
            }
            Require(':');
            if (_nextSlot + length + 1 > 65536) throw Error("Comprehension exceeds the slot budget.");
            int start = _nextSlot;
            _nextSlot += length;
            int binding = _nextSlot++;
            _globals.Add(counter, binding);
            var element = Conditional();
            _globals.Remove(counter);
            Require(']');
            Require(';');
            _globals.Add(name, start);
            _lengths.Add(name, length);
            if (immutable) _constants.Add(name);
            declared?.Add(name);
            return frame =>
            {
                for (int i = 0; i < length; i++)
                {
                    if (--frame.Calls[1] < 0) throw new InvalidOperationException("Loop iteration limit exceeded.");
                    frame.Globals[binding] = sourceSlot < 0 ? i : frame.Globals[sourceSlot + i];
                    frame.Globals[start + i] = element(frame);
                }
                return default;
            };
        }

        private Statement LoopBody()
        {
            _loopDepth++;
            var body = Block();
            _loopDepth--;
            return body;
        }

        private Statement ArrayLoop(string first, string? second, string array)
        {
            Require(')');
            if (first == second) throw Error("Loop bindings must be distinct.");
            if (_parameters.ContainsKey(array) || !_lengths.TryGetValue(array, out int length))
                throw Error($"Expected array '{array}'.");
            int start = _globals[array];
            int slot = _nextSlot++;
            _globals.Add(first, slot);
            _constants.Add(first);
            if (second != null)
            {
                _globals.Add(second, _nextSlot++);
                _constants.Add(second);
            }
            var body = LoopBody();
            _globals.Remove(first);
            _constants.Remove(first);
            if (second != null)
            {
                _globals.Remove(second);
                _constants.Remove(second);
            }
            return frame =>
            {
                for (int i = 0; i < length; i++)
                {
                    if (--frame.Calls[1] < 0) throw new InvalidOperationException("Loop iteration limit exceeded.");
                    double value = frame.Globals[start + i];
                    frame.Globals[slot] = second == null ? value : i;
                    if (second != null) frame.Globals[slot + 1] = value;
                    var outcome = body(frame);
                    if (outcome.Flow == Flow.Break) break;
                    if (outcome.Flow == Flow.Return) return outcome;
                }
                return default;
            };
        }

        private Statement ForLoop()
        {
            Require('(');
            string counter = NewName();
            string? item = Take(',') ? NewName() : null;
            if (Name() != "in") throw Error("Expected 'in'.");
            string sourceName = Name();
            if (sourceName != "range" || Peek() != '(')
                return ArrayLoop(counter, item, sourceName);
            if (item != null) throw Error("Range loops require one counter.");
            Require('(');
            var first = Conditional();
            bool explicitStart = Take(',');
            Expression start = explicitStart ? first : _ => 0;
            var end = explicitStart ? Conditional() : first;
            Expression? step = Take(',') ? Conditional() : null;
            Require(')');
            Require(')');
            int slot = _nextSlot++;
            _globals.Add(counter, slot);
            _constants.Add(counter);
            var body = LoopBody();
            _globals.Remove(counter);
            _constants.Remove(counter);

            static int Integer(double number)
            {
                if (number < int.MinValue || number > int.MaxValue || number != Math.Truncate(number))
                    throw new ArgumentOutOfRangeException(nameof(number), "Range requires 32-bit integers.");
                return (int)number;
            }

            return frame =>
            {
                long i = Integer(start(frame));
                int stop = Integer(end(frame));
                int stride = step is null ? 1 : Integer(step(frame));
                if (stride == 0) throw new ArgumentOutOfRangeException(nameof(stride), "Range step cannot be zero.");
                for (; stride > 0 ? i < stop : i > stop; i += stride)
                {
                    if (--frame.Calls[1] < 0) throw new InvalidOperationException("Loop iteration limit exceeded.");
                    frame.Globals[slot] = i;
                    var outcome = body(frame);
                    if (outcome.Flow == Flow.Break) break;
                    if (outcome.Flow == Flow.Return) return outcome;
                }
                return default;
            };
        }

        private Expression? Index(string name)
        {
            if (!_lengths.TryGetValue(name, out int length))
            {
                if (Peek() == '[') throw Error($"'{name}' is not an array.");
                return null;
            }
            Require('[');
            var offset = Conditional();
            Require(']');
            return frame =>
            {
                double i = offset(frame);
                if (i < 0 || i >= length || Math.Truncate(i) != i)
                    throw new ArgumentOutOfRangeException(name, i, $"Expected an integer index from 0 through {length-1}.");
                return i;
            };
        }

        private static double Arithmetic(double a, char op, double b) => Finite(op switch
        {
            '+' => a + b, '-' => a - b, '*' => a * b, '/' => a / b, '%' => a % b,
            _ => throw new InvalidOperationException()
        });

        private Expression Conditional()
        {
            if (++_depth > 48) throw Error("Expression nesting limit exceeded.");
            var condition = Logical(Conjunction, '|');
            Expression result = condition;
            if (Take('?'))
            {
                var yes = Conditional();
                Require(':');
                var no = Conditional();
                result = frame => condition(frame) != 0 ? yes(frame) : no(frame);
            }
            _depth--;
            return frame =>
            {
                if (frame.Depth >= 96) throw new InvalidOperationException("Evaluation depth exceeded.");
                return result(new Frame(frame.Globals, frame.Locals, frame.Calls, frame.Depth + 1, frame.Trace, frame.Tick));
            };
        }

        private Expression Conjunction() => Logical(Comparison, '&');

        private Expression Logical(Func<Expression> operand, char token)
        {
            var first = operand();
            if (Peek() != token) return first;
            var terms = new List<Expression> { first };
            while (Take(token))
            {
                if (_pos >= source.Length || source[_pos++] != token) throw Error($"Expected '{token}{token}'.");
                terms.Add(operand());
            }
            bool stop = token == '|';
            return frame =>
            {
                foreach (var term in terms)
                    if ((term(frame) != 0) == stop) return stop ? 1 : 0;
                return stop ? 0 : 1;
            };
        }

        private Expression Comparison()
        {
            var left = Chain(Product, "+-");
            if (Peek() is not ('<' or '>' or '=' or '!')) return left;
            char op = source[_pos++];
            bool equal = _pos < source.Length && source[_pos] == '=';
            if (equal) _pos++;
            else if (op is '=' or '!') throw Error("Expected == or !=.");
            var right = Chain(Product, "+-");
            return frame =>
            {
                double a = left(frame), b = right(frame);
                bool match = op switch
                {
                    '<' => equal ? a <= b : a < b,
                    '>' => equal ? a >= b : a > b,
                    '=' => a == b,
                    _ => a != b
                };
                return match ? 1 : 0;
            };
        }

        private Expression Product() => Chain(Atom, "*/%");

        // Flat chains keep long left-associative expressions off the call stack.
        private Expression Chain(Func<Expression> operand, string operators)
        {
            var first = operand();
            if (!operators.Contains(Peek())) return first;
            var rest = new List<(char Op, Expression Right)>();
            while (operators.Contains(Peek())) rest.Add((source[_pos++], operand()));
            return frame =>
            {
                double value = first(frame);
                foreach (var (op, right) in rest)
                {
                    double b = right(frame);
                    value = Arithmetic(value, op, b);
                }
                return value;
            };
        }

        private Expression Atom()
        {
            if (Peek() is not ('+' or '-' or '!')) return Primary();
            var operators = new List<char>();
            while (Peek() is '+' or '-' or '!') operators.Add(source[_pos++]);
            var value = Primary();
            return frame =>
            {
                double result = value(frame);
                for (int i = operators.Count - 1; i >= 0; i--)
                    result = operators[i] switch { '-' => -result, '!' => result == 0 ? 1 : 0, _ => result };
                return result;
            };
        }

        private string Message()
        {
            Require('"');
            var text = new System.Text.StringBuilder();
            while (_pos < source.Length)
            {
                char c = source[_pos++];
                if (c == '"') return text.ToString();
                if (c == '\\')
                {
                    if (_pos == source.Length || source[_pos] is not ('\\' or '"'))
                        throw Error("Only quotes and backslashes can be escaped.");
                    c = source[_pos++];
                }
                if (char.IsControl(c) || text.Length >= 256) throw Error("Invalid diagnostic text.");
                text.Append(c);
            }
            throw Error("Unterminated diagnostic text.");
        }

        private Expression Match()
        {
            Require('(');
            var selector = Conditional();
            Require(')');
            Require('{');
            var arms = new Dictionary<double, Expression>();
            while (!Take('_'))
            {
                bool negative = Take('-');
                if (!negative) Take('+');
                Peek();
                double key = Number();
                Require(':');
                if (!arms.TryAdd(negative ? -key : key, Conditional())) throw Error("Duplicate match key.");
                Require(',');
            }
            Require(':');
            var fallback = Conditional();
            Require('}');
            return frame => arms.TryGetValue(selector(frame), out var arm) ? arm(frame) : fallback(frame);
        }

        private double DefaultValue()
        {
            if (char.IsAsciiLetter(Peek()))
                return Name() switch
                {
                    "true" => 1, "false" => 0,
                    _ => throw Error("Expected a numeric or boolean default literal.")
                };
            bool negative = Take('-');
            if (!negative) Take('+');
            Peek();
            double value = Number();
            return negative ? -value : value;
        }

        // Resolve argument destinations once. At runtime, evaluate expressions in source order.
        private Expression ScriptCall(string name, Function function, Signature signature)
        {
            var supplied = new bool[function.Arity];
            var arguments = new List<(int Slot, Expression Value)>();
            bool named = false;
            if (!Take(')'))
            {
                do
                {
                    int start = _pos;
                    string? label = null;
                    if (char.IsAsciiLetter(Peek()) || Peek() == '_')
                    {
                        string candidate = Name();
                        if (Take(':')) label = candidate;
                        else _pos = start;
                    }
                    int slot = arguments.Count;
                    if (label != null)
                    {
                        named = true;
                        if (!signature.Slots.TryGetValue(label, out slot))
                            throw Error($"Unknown parameter '{label}' for '{name}'.");
                    }
                    else if (named) throw Error("Positional arguments must precede named arguments.");
                    if (slot >= function.Arity) throw Error($"Too many arguments for '{name}'.");
                    if (supplied[slot]) throw Error($"Duplicate argument for '{name}'.");
                    supplied[slot] = true;
                    arguments.Add((slot, Conditional()));
                } while (Take(','));
                Require(')');
            }
            foreach (var (parameter, index) in signature.Slots)
                if (index < signature.Required && !supplied[index])
                    throw Error($"Missing argument '{parameter}' for '{name}'.");
            return frame =>
            {
                if (--frame.Calls[0] < 0) throw new InvalidOperationException("Function call limit exceeded.");
                Span<double> locals = function.Arity <= 8 ? stackalloc double[function.Arity] : new double[function.Arity];
                signature.Defaults.AsSpan().CopyTo(locals[signature.Required..]);
                foreach (var (slot, value) in arguments) locals[slot] = value(frame);
                return function.Body(new Frame(frame.Globals, locals, frame.Calls, frame.Depth + 1, frame.Trace, frame.Tick));
            };
        }

        private double Number()
        {
            if (source.AsSpan(_pos).StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                _pos += 2;
                int digits = _pos;
                while (_pos < source.Length && char.IsAsciiHexDigit(source[_pos])) _pos++;
                if (_pos - digits is < 1 or > 8) throw Error("Expected one to eight hexadecimal digits.");
                return uint.Parse(source.AsSpan(digits, _pos - digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            int start = _pos;
            while (_pos < source.Length && (char.IsAsciiDigit(source[_pos]) || source[_pos] == '.')) _pos++;
            if (_pos < source.Length && source[_pos] is 'e' or 'E')
            {
                _pos++;
                if (_pos < source.Length && source[_pos] is '+' or '-') _pos++;
                while (_pos < source.Length && char.IsAsciiDigit(source[_pos])) _pos++;
            }
            if (!double.TryParse(source.AsSpan(start, _pos - start), NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
                throw Error("Invalid number.");
            return number;
        }

        private static double Sample(ReadOnlySpan<double> values, double t, string operation)
        {
            bool loop = operation == "sampleLoop";
            double position = loop ? (t - Math.Floor(t)) * values.Length
                : Math.Clamp(t, 0, 1) * (values.Length - 1);
            int left = (int)position;
            if (left >= values.Length) return values[0];
            int right = left + 1 < values.Length ? left + 1 : loop ? 0 : left;
            double fraction = position - left;
            if (operation == "gradient")
            {
                uint a = Color(values[left]);
                return fraction == 0 ? a : Blend(a, Color(values[right]), fraction);
            }
            return Finite(double.Lerp(values[left], values[right], fraction));
        }

        private static double Reduce(string operation, ReadOnlySpan<double> values)
        {
            if (operation is "sum" or "mean")
            {
                double total = 0;
                foreach (double value in values) total = Finite(total + value);
                return operation == "mean" ? total / values.Length : total;
            }
            bool minimum = operation is "minOf" or "argmin";
            int best = 0;
            for (int i = 1; i < values.Length; i++)
                if (minimum ? values[i] < values[best] : values[i] > values[best]) best = i;
            return operation is "argmin" or "argmax" ? best : values[best];
        }

        private Expression Primary()
        {
            if (Take('('))
            {
                var value = Conditional();
                Require(')');
                return value;
            }
            if (char.IsAsciiDigit(Peek()) || Peek() == '.')
            {
                double number = Number();
                return _ => number;
            }
            string name = Name();
            if ((name is "fold" or "any" or "all" or "findIndex" or "countWhere")
                && Peek() == '(' && !_functions.ContainsKey(name))
                return ArrayQuery(name);
            if (name == "match" && Peek() == '(' && !_functions.ContainsKey(name)) return Match();
            if ((name is "len" or "sum" or "mean" or "minOf" or "maxOf" or "argmin" or "argmax"
                or "contains" or "indexOf" or "countOf" or "sample" or "sampleLoop" or "gradient")
                && Peek() == '(' && !_functions.ContainsKey(name))
            {
                Require('(');
                string array = Name();
                if (_parameters.ContainsKey(array) || !_lengths.TryGetValue(array, out int length))
                    throw Error($"Expected array '{array}'.");
                Expression? needle = null;
                if (name is "contains" or "indexOf" or "countOf" or "sample" or "sampleLoop" or "gradient")
                {
                    Require(',');
                    needle = Conditional();
                }
                Require(')');
                if (name == "len") return _ => length;
                int start = _globals[array];
                return frame =>
                {
                    if (--frame.Calls[0] < 0) throw new InvalidOperationException("Function call limit exceeded.");
                    var values = frame.Globals.Slice(start, length);
                    if (needle == null) return Reduce(name, values);
                    double target = needle(frame);
                    return name switch
                    {
                        "contains" => values.Contains(target) ? 1 : 0,
                        "indexOf" => values.IndexOf(target),
                        "countOf" => values.Count(target),
                        _ => Sample(values, target, name)
                    };
                };
            }
            if (!Take('('))
            {
                if (name == "true") return _ => 1;
                if (name == "false") return _ => 0;
                if (_parameters.TryGetValue(name, out int local)) return frame => frame.Locals[local];
                if (_globals.TryGetValue(name, out int global))
                {
                    var index = Index(name);
                    return index is null ? frame => frame.Globals[global] :
                        frame => frame.Globals[global + (int)index(frame)];
                }
                throw Error($"Unknown variable '{name}'.");
            }
            _functions.TryGetValue(name, out var function);
            if (function?.Parameters is { } signature) return ScriptCall(name, function, signature);
            var args = new List<Expression>();
            if (!Take(')'))
            {
                do { args.Add(Conditional()); } while (Take(','));
                Require(')');
            }
            // Existing scripts and host bindings can override these optional built-ins.
            int count = function?.Arity ?? (name switch
            {
                "radians" or "degrees" or "fract" or "saturate" => 1,
                "red" or "green" or "blue" or "alpha" or "luminance" => 1,
                "tick" => 0,
                "every" or "random" => 1,
                "chance" or "step" or "noise2" or "over" => 2,
                "brakeSpeed" or "approachAngle" or "meshMask" or "rgb" or "mixColor" or "hsv" => 3,
                "expose" or "addLight" or "fresnel" or "falloff" or "iorFresnel" => 2,
                "panoramaV" or "angleWrap" or "roughness" or "reflectance" => 1,
                "oscillate" => 4,
                "rgba" => 4,
                "triangle" or "ease" => 1,
                "checker2" or "tileEdge" or "panoramaU" or "halton" or "pingPong" or "wrap" or "deltaAngle" => 2,
                "decay" or "smootherstep" or "smoothstep" or "mixAngle" or "inverseLerp" => 3,
                "refractX" or "refractY" or "remapClamped" or "hermite" => 5,
                "bezier" or "damp" => 4,
                "rotateX" or "rotateY" => 3,
                "lengthSq2" => 2,
                "circleSdf" or "pulse" => 3,
                "boxSdf" or "reflectX" or "reflectY" => 4,
                "dot2" or "cross2" or "distance2" => 4,
                _ => Arity(name)
            });
            if (count < 0) throw Error($"Unknown function '{name}'.");
            if (count != args.Count) throw Error($"Expected {count} arguments for '{name}'.");
            return frame =>
            {
                if (--frame.Calls[0] < 0)
                    throw new InvalidOperationException("Function call limit exceeded.");
                if (function is null)
                {
                    double a = count >= 1 ? args[0](frame) : 0;
                    double b = count >= 2 ? args[1](frame) : 0;
                    double c = count >= 3 ? args[2](frame) : 0;
                    double d = count >= 4 ? args[3](frame) : 0;
                    return Finite(name switch
                    {
                        "tick" => frame.Tick,
                        "every" => a is >= 1 and <= int.MaxValue && a == Math.Truncate(a)
                            ? (frame.Tick % (int)a == 0 ? 1 : 0) : throw new ArgumentOutOfRangeException("period"),
                        "random" => RandomAt(frame.Tick, a),
                        "chance" => a is >= 0 and <= 1 ? (RandomAt(frame.Tick, b) < a ? 1 : 0)
                            : throw new ArgumentOutOfRangeException("probability"),
                        "abs" => Math.Abs(a), "sqrt" => Math.Sqrt(a),
                        "sin" => Math.Sin(a), "cos" => Math.Cos(a),
                        "min" => Math.Min(a, b), "max" => Math.Max(a, b),
                        "floor" => Math.Floor(a), "ceil" => Math.Ceiling(a),
                        "sign" => Math.Sign(a), "round" => Math.Round(a),
                        "hypot" => double.Hypot(a, b),
                        "rgb" => Pack(a, b, c, 255),
                        "rgba" => Pack(a, b, c, d),
                        "red" => Color(a) >> 24,
                        "green" => (Color(a) >> 16) & 255,
                        "blue" => (Color(a) >> 8) & 255,
                        "alpha" => Color(a) & 255,
                        "luminance" => Luminance(Color(a)),
                        "hsv" => Hsv(a, b, c),
                        "expose" => Expose(Color(a), b),
                        "addLight" => AddLight(Color(a), Color(b)),
                        "fresnel" => a is >= 0 and <= 1 && b is >= 0 and <= 1
                            ? b + (1-b) * Math.Pow(1-a, 5) : throw new ArgumentException("Expected cosine and reflectance in [0,1]."),
                        "falloff" => a >= 0 && b > 0 ? 1 / (1 + (a/b)*(a/b))
                            : throw new ArgumentException("Expected nonnegative distance and positive half-power radius."),
                        "brakeSpeed" => a >= 0 && b >= 0 && c >= 0
                            ? Math.Min(c,Math.Sqrt(a)*Math.Sqrt(b)*Math.Sqrt(2))
                            : throw new ArgumentException("Expected nonnegative distance, deceleration and speed limit."),
                        "approachAngle" => c >= 0 ? Math.IEEERemainder(a+Math.Clamp(DeltaAngle(a,b),-c,c),Math.Tau)
                            : throw new ArgumentException("Expected a nonnegative angular step."),
                        "meshMask" => (a != 0 ? 1 : 0) | (b != 0 ? 2 : 0) | (c != 0 ? 4 : 0),
                        "mixColor" => Blend(Color(a), Color(b), c),
                        "over" => Blend(Color(a), Color(b), null),
                        "checker2" => Math.Abs(Math.Floor(a)%2)==Math.Abs(Math.Floor(b)%2) ? 0 : 1,
                        "tileEdge" => Math.Min(Math.Abs(a-Math.Round(a)),Math.Abs(b-Math.Round(b))),
                        "fract" => Math.Min(a - Math.Floor(a), double.BitDecrement(1)),
                        "saturate" => Math.Clamp(a, 0, 1),
                        "step" => b < a ? 0 : 1,
                        "halton" => Halton(a,b),
                        "remapClamped" => double.Lerp(d,args[4](frame),Math.Clamp(InverseLerp(b,c,a),0,1)),
                        "pingPong" => b > 0 && double.IsFinite(2*b) ? b-Math.Abs(Wrap(a,2*b)-b)
                            : throw new ArgumentOutOfRangeException("extent"),
                        "decay" => b >= 0 && c >= 0 ? a*Math.Exp(-b*c)
                            : throw new ArgumentException("Expected nonnegative drag rate and time."),
                        "smootherstep" => SmoothStep(a,b,c,true),
                        "hermite" => Hermite(a,b,c,d,args[4](frame)),
                        "smoothstep" => SmoothStep(a, b, c),
                        "wrap" => Wrap(a, b),
                        "triangle" => 1 - Math.Abs(2 * Wrap(a, 1) - 1),
                        "ease" => Ease(a),
                        "angleWrap" => Math.IEEERemainder(a,Math.Tau),
                        "panoramaU" => Wrap(.5+Math.Atan2(b,a)/Math.Tau,1),
                        "panoramaV" => Math.Acos(Math.Clamp(a,-1,1))/Math.PI,
                        "deltaAngle" => DeltaAngle(a, b),
                        "mixAngle" => a + DeltaAngle(a, b) * c,
                        "inverseLerp" => InverseLerp(a, b, c),
                        "bezier" => double.Lerp(double.Lerp(a, b, d), double.Lerp(b, c, d), d),
                        "reflectance" => Reflectance(a),
                        "iorFresnel" => a is >= 0 and <= 1 ? double.Lerp(Reflectance(b), 1, Math.Pow(1-a,5))
                            : throw new ArgumentOutOfRangeException("cosine"),
                        "roughness" => a is >= 0 and <= 1 ? Math.Max(.04,1-a)
                            : throw new ArgumentOutOfRangeException("gloss"),
                        "oscillate" => d > 0 ? double.Lerp(a,b,.5-.5*Math.Cos(Math.Tau*(Wrap(c,d)/d)))
                            : throw new ArgumentOutOfRangeException("period"),
                        "damp" => Damp(a, b, c, d),
                        "noise2" => Noise(a, b),
                        "radians" => double.DegreesToRadians(a),
                        "degrees" => double.RadiansToDegrees(a),
                        "rotateX" => a * Math.Cos(c) - b * Math.Sin(c),
                        "rotateY" => a * Math.Sin(c) + b * Math.Cos(c),
                        "lengthSq2" => a * a + b * b,
                        "circleSdf" => c > 0 ? double.Hypot(a, b) - c : throw new ArgumentOutOfRangeException("radius"),
                        "boxSdf" => BoxDistance(a, b, c, d),
                        "refractX" => RefractAxis(a,b,c,d,args[4](frame)),
                        "refractY" => RefractAxis(b,a,d,c,args[4](frame)),
                        "reflectX" => ReflectAxis(a, b, c, d),
                        "reflectY" => ReflectAxis(b, a, d, c),
                        "pulse" => c is >= 0 and <= 1 ? (Wrap(a, b) < b * c ? 1 : 0)
                            : throw new ArgumentOutOfRangeException("duty"),
                        "dot2" => a * c + b * d,
                        "cross2" => a * d - b * c,
                        "distance2" => double.Hypot(c - a, d - b),
                        "approach" => c < 0 ? throw new ArgumentOutOfRangeException("step") :
                            Math.Abs(b - a) <= c ? b : a + Math.CopySign(c, b - a),
                        "pow" => Math.Pow(a, b), "atan2" => Math.Atan2(a, b),
                        "clamp" => Math.Clamp(a, b, c), "lerp" => a + (b - a) * c,
                        _ => throw new InvalidOperationException()
                    });
                }
                Span<double> locals = count <= 8 ? stackalloc double[count] : new double[count];
                for (int i = 0; i < count; i++) locals[i] = args[i](frame);
                return function.Body(new Frame(frame.Globals, locals, frame.Calls, frame.Depth + 1, frame.Trace, frame.Tick));
            };
        }

        private static double Finite(double value) => double.IsFinite(value) ? value :
            throw new ArithmeticException("Non-finite result. Check divisors, ranges and square roots.");
    }
}
