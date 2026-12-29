using System.Globalization;

namespace OpenBrutal.Scripting;

/// <summary>A parsed numeric program. Runs use isolated variables and may execute concurrently.</summary>
public sealed class BrutalScript
{
    private delegate double Expression(Frame frame);
    private sealed record Function(int Arity, Expression Body);
    private readonly ref struct Frame(Span<double> globals, ReadOnlySpan<double> locals, Span<int> calls, int depth)
    {
        public readonly Span<double> Globals = globals;
        public readonly ReadOnlySpan<double> Locals = locals;
        public readonly Span<int> Calls = calls;
        public readonly int Depth = depth;
    }
    private readonly List<(int Slot, Expression Value)> _statements = [];
    private readonly List<int> _inputs = [];
    private int _slotCount;
    private Expression _result = null!;

    private BrutalScript() { }

    public static BrutalScript Parse(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Length > 65536) throw new FormatException("Source exceeds 65536 characters.");
        return new Parser(source).Parse();
    }

    public double Run(params double[] inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Length != _inputs.Count)
            throw new ArgumentException($"Expected {_inputs.Count} finite input values.", nameof(inputs));
        // Names resolve at parse time. Every slot is assigned before any expression can read it.
        Span<double> globals = _slotCount <= 64 ? stackalloc double[_slotCount] : new double[_slotCount];
        for (int i = 0; i < inputs.Length; i++)
        {
            if (!double.IsFinite(inputs[i])) throw new ArgumentException("Expected finite input.", nameof(inputs));
            globals[_inputs[i]] = inputs[i];
        }
        Span<int> calls = stackalloc int[] { 10000 };
        var frame = new Frame(globals, [], calls, 0);
        foreach (var (slot, value) in _statements) globals[slot] = value(frame);
        return _result(frame);
    }

    private sealed class Parser(string source)
    {
        private readonly Dictionary<string, int> _globals = [];
        private readonly Dictionary<string, Function> _functions = new();
        private readonly Dictionary<string, int> _parameters = [];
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
            "abs" or "sqrt" or "sin" or "cos" or "floor" or "ceil" => 1,
            "min" or "max" or "pow" or "atan2" => 2,
            "clamp" or "lerp" => 3,
            _ => -1
        };

        private string NewName()
        {
            string name = Name();
            if (name is "let" or "fn" or "input" or "return" || Arity(name) >= 0 ||
                _functions.ContainsKey(name) || _globals.ContainsKey(name))
                throw Error($"Reserved or duplicate name '{name}'.");
            return name;
        }

        public BrutalScript Parse()
        {
            var program = new BrutalScript();
            while (true)
            {
                string keyword = Name();
                if (keyword == "return")
                {
                    program._result = Conditional();
                    program._slotCount = _globals.Count;
                    Require(';');
                    Peek();
                    if (_pos != source.Length) throw Error("Unexpected text after return.");
                    return program;
                }
                if (keyword == "input")
                {
                    string name = NewName();
                    program._inputs.Add(_globals.Count);
                    _globals.Add(name, _globals.Count);
                }
                else if (keyword == "fn")
                {
                    string name = NewName();
                    Require('(');
                    if (!Take(')'))
                    {
                        do
                        {
                            string parameter = NewName();
                            if (parameter == name || !_parameters.TryAdd(parameter, _parameters.Count)) throw Error("Duplicate parameter name.");
                        } while (Take(','));
                        Require(')');
                    }
                    Require('=');
                    _functions.Add(name, new Function(_parameters.Count, Conditional()));
                    _parameters.Clear();
                }
                else
                {
                    string name = keyword == "let" ? NewName() : keyword;
                    if (keyword != "let" && !_globals.ContainsKey(name)) throw Error($"Unknown variable '{name}'.");
                    Require('=');
                    var value = Conditional();
                    if (keyword == "let") _globals.Add(name, _globals.Count);
                    program._statements.Add((_globals[name], value));
                }
                Require(';');
            }
        }

        private Expression Conditional()
        {
            if (++_depth > 48) throw Error("Expression nesting limit exceeded.");
            var condition = Comparison();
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
                return result(new Frame(frame.Globals, frame.Locals, frame.Calls, frame.Depth + 1));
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
                    value = Finite(op switch
                    {
                        '+' => value + b, '-' => value - b, '*' => value * b,
                        '/' => value / b, _ => value % b
                    });
                }
                return value;
            };
        }

        private Expression Atom()
        {
            bool negative = false;
            while (Peek() is '+' or '-') if (source[_pos++] == '-') negative = !negative;
            var value = Primary();
            return negative ? frame => -value(frame) : value;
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
                int start = _pos;
                while (_pos < source.Length && (char.IsAsciiDigit(source[_pos]) || source[_pos] == '.')) _pos++;
                if (!double.TryParse(source.AsSpan(start, _pos - start), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
                    throw Error("Invalid number.");
                return _ => number;
            }
            string name = Name();
            if (!Take('('))
            {
                if (_parameters.TryGetValue(name, out int local)) return frame => frame.Locals[local];
                if (_globals.TryGetValue(name, out int global)) return frame => frame.Globals[global];
                throw Error($"Unknown variable '{name}'.");
            }
            var args = new List<Expression>();
            if (!Take(')'))
            {
                do { args.Add(Conditional()); } while (Take(','));
                Require(')');
            }
            _functions.TryGetValue(name, out var function);
            int count = function?.Arity ?? Arity(name);
            if (count < 0) throw Error($"Unknown function '{name}'.");
            if (count != args.Count) throw Error($"Expected {count} arguments for '{name}'.");
            return frame =>
            {
                if (--frame.Calls[0] < 0)
                    throw new InvalidOperationException("Function call limit exceeded.");
                if (function is null)
                {
                    double a = args[0](frame);
                    double b = count >= 2 ? args[1](frame) : 0;
                    double c = count == 3 ? args[2](frame) : 0;
                    return Finite(name switch
                    {
                        "abs" => Math.Abs(a), "sqrt" => Math.Sqrt(a),
                        "sin" => Math.Sin(a), "cos" => Math.Cos(a),
                        "min" => Math.Min(a, b), "max" => Math.Max(a, b),
                        "floor" => Math.Floor(a), "ceil" => Math.Ceiling(a),
                        "pow" => Math.Pow(a, b), "atan2" => Math.Atan2(a, b),
                        "clamp" => Math.Clamp(a, b, c), "lerp" => a + (b - a) * c,
                        _ => throw new InvalidOperationException()
                    });
                }
                Span<double> locals = count <= 8 ? stackalloc double[count] : new double[count];
                for (int i = 0; i < count; i++) locals[i] = args[i](frame);
                return function.Body(new Frame(frame.Globals, locals, frame.Calls, frame.Depth + 1));
            };
        }

        private static double Finite(double value) => double.IsFinite(value) ? value :
            throw new ArithmeticException("Non-finite result. Check divisors, ranges and square roots.");
    }
}
