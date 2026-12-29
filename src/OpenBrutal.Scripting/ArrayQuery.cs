namespace OpenBrutal.Scripting;

public sealed partial class BrutalScript
{
    private sealed partial class Parser
    {
        // Bind the accumulator and item only inside the body. Nested queries
        // get distinct slots in the current evaluation's scratch storage.
        private Expression ArrayQuery(string operation)
        {
            Require('(');
            string array = Name();
            if (_parameters.ContainsKey(array) || !_lengths.TryGetValue(array, out int length))
                throw Error($"Expected array '{array}'.");
            int start = _globals[array];
            Require(',');
            Expression? seed = null;
            string? accumulator = null;
            int carry = -1;
            if (operation == "fold")
            {
                seed = Conditional();
                Require(',');
                accumulator = NewName();
                _globals.Add(accumulator, carry = _nextSlot++);
                Require(',');
            }
            string item = NewName();
            int slot = _nextSlot++;
            _globals.Add(item, slot);
            Require(':');
            var body = Conditional();
            Require(')');
            _globals.Remove(item);
            if (accumulator != null) _globals.Remove(accumulator);

            return frame =>
            {
                double result = seed?.Invoke(frame) ?? 0;
                for (int i = 0; i < length; i++)
                {
                    if (--frame.Calls[1] < 0) throw new InvalidOperationException("Loop iteration limit exceeded.");
                    if (carry >= 0) frame.Globals[carry] = result;
                    frame.Globals[slot] = frame.Globals[start + i];
                    double value = body(frame);
                    switch (operation)
                    {
                        case "fold": result = value; break;
                        case "countWhere": if (value != 0) result++; break;
                        case "any" when value != 0: return 1;
                        case "all" when value == 0: return 0;
                        case "findIndex" when value != 0: return i;
                    }
                }
                return operation switch { "all" => 1, "findIndex" => -1, _ => result };
            };
        }
    }
}
