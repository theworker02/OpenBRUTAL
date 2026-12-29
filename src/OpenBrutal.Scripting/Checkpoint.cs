using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace OpenBrutal.Scripting;

public sealed partial class BrutalScript
{
    private byte[] _identity = [];
    private const long MaxSteps = 1L << 53;

    private static byte[] Identity(string source, HostFunction[] bindings)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data, Encoding.UTF8);
        writer.Write(source);
        foreach (var host in bindings.OrderBy(b => b.Name, StringComparer.Ordinal))
        {
            writer.Write(host.Name);
            writer.Write(host.Arity);
        }
        writer.Flush();
        return SHA256.HashData(data.GetBuffer().AsSpan(0, (int)data.Length));
    }

    // SplitMix64 finalizer. Sampling by tick and stream keeps control flow independent.
    private static double RandomAt(long tick, double seed)
    {
        if (seed < int.MinValue || seed > int.MaxValue || seed != Math.Truncate(seed))
            throw new ArgumentOutOfRangeException(nameof(seed));
        unchecked
        {
            ulong x = ((ulong)tick + 1) * 0x9e3779b97f4a7c15UL + (uint)(int)seed;
            x = (x ^ (x >> 30)) * 0xbf58476d1ce4e5b9UL;
            x = (x ^ (x >> 27)) * 0x94d049bb133111ebUL;
            return ((x ^ (x >> 31)) >> 11) / 9007199254740992d;
        }
    }

    public sealed partial class Session
    {
        private int PayloadSize => 44 + 8 * _program._state.Values.Sum(v => v.Count);

        /// <summary>Capture committed numeric state and the next tick. Caller owns the returned bytes.</summary>
        public byte[] Save()
        {
            Enter();
            try
            {
                if (!IsInitialized) throw new InvalidOperationException("No committed step.");
                int size = PayloadSize;
                byte[] result = new byte[size + 32];
                "OBC1"u8.CopyTo(result);
                _program._identity.CopyTo(result, 4);
                BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(36), Steps);
                int position = 44;
                foreach (var pair in _program._state.OrderBy(p => p.Value.Start))
                {
                    var (start, count) = pair.Value;
                    foreach (double value in _current.AsSpan(start, count))
                    {
                        BinaryPrimitives.WriteDoubleLittleEndian(result.AsSpan(position), value);
                        position += 8;
                    }
                }
                SHA256.HashData(result.AsSpan(0, size), result.AsSpan(size));
                return result;
            }
            finally { Volatile.Write(ref _busy, 0); }
        }

        /// <summary>Validate the whole checkpoint before replacing any committed state.</summary>
        public void Restore(ReadOnlySpan<byte> checkpoint)
        {
            Enter();
            try
            {
                int size = PayloadSize;
                if (checkpoint.Length != size + 32 || !checkpoint.StartsWith("OBC1"u8) ||
                    !checkpoint.Slice(4, 32).SequenceEqual(_program._identity) ||
                    !checkpoint[size..].SequenceEqual(SHA256.HashData(checkpoint[..size])))
                    throw new InvalidDataException("Invalid checkpoint or different script signature.");
                long steps = BinaryPrimitives.ReadInt64LittleEndian(checkpoint[36..]);
                if (steps is < 1 or > MaxSteps) throw new InvalidDataException("Invalid checkpoint tick.");
                int position = 44;
                foreach (var pair in _program._state.OrderBy(p => p.Value.Start))
                {
                    var (start, count) = pair.Value;
                    for (int i = 0; i < count; i++, position += 8)
                    {
                        double value = BinaryPrimitives.ReadDoubleLittleEndian(checkpoint[position..]);
                        if (!double.IsFinite(value)) throw new InvalidDataException("Invalid checkpoint value.");
                        _working[start + i] = value;
                    }
                }
                (_working, _current) = (_current, _working);
                Steps = steps;
            }
            finally { Volatile.Write(ref _busy, 0); }
        }
    }
}
