using System.Globalization;

namespace OpenBrutal.Scripting;

/// <summary>A parsed numeric program. Runs use isolated variables and may execute concurrently.</summary>
public sealed class BrutalScript
{
    private delegate double Expression(Frame frame);
    private sealed record Function(string[] Parameters, Expression Body);
    private sealed class RunState
    {
        public readonly Dictionary<string, double> Globals = new();
        public int RemainingCalls = 10000;
    }
    private readonly record struct Frame(RunState State, Dictionary<string, double> Locals, int Depth);
    private readonly List<Action<Frame>> _statements = [];
    private readonly List<string> _inputs = [];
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
        if (inputs.Length != _inputs.Count || inputs.Any(x => !double.IsFinite(x)))
            throw new ArgumentException($"Expected {_inputs.Count} finite input values.", nameof(inputs));
        var state = new RunState();
        for (int i = 0; i < inputs.Length; i++) state.Globals.Add(_inputs[i], inputs[i]);
        var frame = new Frame(state, state.Globals, 0);
        foreach (var statement in _statements) statement(frame);
        return _result(frame);
    }

    private sealed class Parser(string source)
    {
        private readonly HashSet<string> _globals = [];
        private readonly Dictionary<string, Function> _functions = new();
        private readonly HashSet<string> _parameters = [];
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
            "abs" or "sqrt" or "sin" or "cos" => 1,
            "min" or "max" => 2,
            "clamp" or "lerp" => 3,
            _ => -1
        };

        private string NewName()
        {
            string name = Name();
            if (name is "let" or "fn" or "input" or "return" || Arity(name) >= 0 ||
                _functions.ContainsKey(name) || _globals.Contains(name))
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
                    program._result = Sum();
                    Require(';');
                    Peek();
                    if (_pos != source.Length) throw Error("Unexpected text after return.");
                    return program;
                }
                if (keyword == "input")
                {
                    string name = NewName();
                    program._inputs.Add(name);
                    _globals.Add(name);
                }
                else if (keyword == "fn")
                {
                    string name = NewName();
                    Require('(');
                    var names = new List<string>();
                    if (!Take(')'))
                    {
                        do
                        {
                            string parameter = NewName();
                            if (parameter == name || !_parameters.Add(parameter)) throw Error("Duplicate parameter name.");
                            names.Add(parameter);
                        } while (Take(','));
                        Require(')');
                    }
                    Require('=');
                    _functions.Add(name, new Function(names.ToArray(), Sum()));
                    _parameters.Clear();
                }
                else
                {
                    string name = keyword == "let" ? NewName() : keyword;
                    if (keyword != "let" && !_globals.Contains(name)) throw Error($"Unknown variable '{name}'.");
                    Require('=');
                    var value = Sum();
                    program._statements.Add(frame => frame.State.Globals[name] = value(frame));
                    _globals.Add(name);
                }
                Require(';');
            }
        }

        private Expression Sum()
        {
            if (++_depth > 48) throw Error("Expression nesting limit exceeded.");
            var result = Chain(Product, "+-");
            _depth--;
            return frame =>
            {
                if (frame.Depth >= 96) throw new InvalidOperationException("Evaluation depth exceeded.");
                return result(frame with { Depth = frame.Depth + 1 });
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
                var value = Sum();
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
                if (_parameters.Contains(name)) return frame => frame.Locals[name];
                if (_globals.Contains(name)) return frame => frame.State.Globals[name];
                throw Error($"Unknown variable '{name}'.");
            }
            var args = new List<Expression>();
            if (!Take(')'))
            {
                do { args.Add(Sum()); } while (Take(','));
                Require(')');
            }
            _functions.TryGetValue(name, out var function);
            int count = function?.Parameters.Length ?? Arity(name);
            if (count < 0) throw Error($"Unknown function '{name}'.");
            if (count != args.Count) throw Error($"Expected {count} arguments for '{name}'.");
            return frame =>
            {
                if (--frame.State.RemainingCalls < 0)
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
                        "clamp" => Math.Clamp(a, b, c), "lerp" => a + (b - a) * c,
                        _ => throw new InvalidOperationException()
                    });
                }
                var locals = new Dictionary<string, double>();
                for (int i = 0; i < count; i++) locals.Add(function.Parameters[i], args[i](frame));
                return function.Body(new Frame(frame.State, locals, frame.Depth + 1));
            };
        }

        private static double Finite(double value) => double.IsFinite(value) ? value :
            throw new ArithmeticException("Non-finite result. Check divisors, ranges and square roots.");
    }
}
