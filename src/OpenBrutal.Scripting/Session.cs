namespace OpenBrutal.Scripting;

public sealed partial class BrutalScript
{
    public Session CreateSession() => new(this);

    /// <summary>One simulation instance. Each successful step commits state. Use separate sessions for parallel work.</summary>
    public sealed partial class Session
    {
        private readonly BrutalScript _program;
        private double[] _current, _working;
        private int _busy;
        public long Steps { get; private set; }
        public bool IsInitialized => Steps != 0;

        internal Session(BrutalScript program)
        {
            _program = program;
            _current = new double[program._slotCount];
            _working = new double[program._slotCount];
        }

        public double StepNamed(IReadOnlyDictionary<string, double> inputs) => _program.EvaluateNamed(inputs, this);

        public double Step(ReadOnlySpan<double> inputs) => Step(inputs, null);

        public double Step(ReadOnlySpan<double> inputs, Action<ScriptTrace>? trace)
        {
            Enter();
            try
            {
                if (Steps >= MaxSteps) throw new InvalidOperationException("Session step limit reached.");
                if (IsInitialized)
                    foreach (var (start, count) in _program._state.Values)
                        _current.AsSpan(start, count).CopyTo(_working.AsSpan(start, count));
                double result = _program.Evaluate(inputs, _working, Steps, trace);
                (_working, _current) = (_current, _working);
                Steps++;
                return result;
            }
            finally { Volatile.Write(ref _busy, 0); }
        }

        public double GetState(string name, int index = 0)
        {
            Enter();
            try
            {
                if (!IsInitialized) throw new InvalidOperationException("No committed step.");
                if (!_program._state.TryGetValue(name, out var slot)) throw new KeyNotFoundException(name);
                if ((uint)index >= (uint)slot.Count) throw new ArgumentOutOfRangeException(nameof(index));
                return _current[slot.Start + index];
            }
            finally { Volatile.Write(ref _busy, 0); }
        }

        public void Reset()
        {
            Enter();
            try
            {
                Array.Clear(_current);
                Array.Clear(_working);
                Steps = 0;
            }
            finally { Volatile.Write(ref _busy, 0); }
        }

        private void Enter()
        {
            if (Interlocked.Exchange(ref _busy, 1) != 0)
                throw new InvalidOperationException("A session operation is already in progress.");
        }
    }
}
