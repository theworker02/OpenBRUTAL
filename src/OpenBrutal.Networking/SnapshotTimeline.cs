using System.Numerics;

namespace OpenBrutal.Networking;

/// <summary>Single-owner history for rendering a monotonic snapshot stream at fractional ticks.</summary>
public sealed class SnapshotTimeline
{
    private readonly Snapshot[] _entries;
    private int _next;
    public int Count { get; private set; }
    public int Capacity => _entries.Length;

    public SnapshotTimeline(int capacity = 32)
    {
        if (capacity is < 2 or > 1024) throw new ArgumentOutOfRangeException(nameof(capacity));
        _entries = new Snapshot[capacity];
    }

    private int Slot(int age) => (_next - 1 - age + Capacity) % Capacity;
    private Snapshot At(int age) => _entries[Slot(age)];

    public void Append(Snapshot snapshot)
    {
        if (Count != 0 && snapshot.Tick <= At(0).Tick)
            throw new ArgumentException("Expected a newer tick.", nameof(snapshot));
        Insert(snapshot,0);
    }

    /// <summary>Accept a reordered update once. Reject duplicates and ticks older than a full history.</summary>
    public bool TryInsert(Snapshot snapshot)
    {
        int age = 0;
        while (age < Count && At(age).Tick > snapshot.Tick) age++;
        if (age == Capacity || (age < Count && At(age).Tick == snapshot.Tick)) return false;
        Insert(snapshot,age);
        return true;
    }

    private void Insert(Snapshot snapshot, int age)
    {
        ArgumentNullException.ThrowIfNull(snapshot.Poses);
        if (snapshot.Poses.Length > 74) throw new ArgumentException("Too many poses.", nameof(snapshot));
        var poses = (Pose[])snapshot.Poses.Clone();
        var seen = new HashSet<int>();
        foreach (var pose in poses)
            if (!seen.Add(pose.Id) || !float.IsFinite(pose.Position.X) ||
                !float.IsFinite(pose.Position.Y) || !float.IsFinite(pose.Position.Z))
                throw new ArgumentException("Duplicate ID or invalid position.", nameof(snapshot));
        _next = (_next + 1) % Capacity;
        for (int i=0; i<age; i++) _entries[Slot(i)] = At(i+1);
        _entries[Slot(age)] = new(snapshot.Tick, poses);
        Count = Math.Min(Count + 1, Capacity);
    }

    /// <summary>Sample tick + fraction. Do not extrapolate, cross a missing ID or bridge too large a gap.</summary>
    public bool TrySample(int id, ulong tick, double fraction, out Vector3 position, ulong maxGap = 1) =>
        Sample(id,tick,fraction,out position,maxGap,false);

    /// <summary>Sample (x, y, angle in radians), interpolating rotation along the shortest arc.</summary>
    public bool TrySamplePlanar(int id, ulong tick, double fraction, out Vector3 pose, ulong maxGap = 1) =>
        Sample(id,tick,fraction,out pose,maxGap,true);

    private bool Sample(int id, ulong tick, double fraction, out Vector3 position, ulong maxGap, bool planar)
    {
        if (!(fraction >= 0 && fraction < 1)) throw new ArgumentOutOfRangeException(nameof(fraction));
        position = default;
        for (int age = 0; age < Count; age++)
        {
            var left = At(age);
            if (left.Tick > tick) continue;
            if (!Find(left, id, out var a)) return false;
            if (left.Tick == tick && fraction == 0) { position = a; return true; }
            if (age == 0) return false;
            var right = At(age - 1);
            ulong gap = right.Tick - left.Tick;
            if (gap > maxGap || !Find(right, id, out var b)) return false;
            // Subtract ticks as integers before converting to preserve sub-tick precision.
            double t = (tick - left.Tick + fraction) / gap;
            position = new((float)double.Lerp(a.X,b.X,t), (float)double.Lerp(a.Y,b.Y,t),
                planar ? (float)Math.IEEERemainder(a.Z+t*Math.IEEERemainder((double)b.Z-a.Z,Math.Tau),Math.Tau)
                       : (float)double.Lerp(a.Z,b.Z,t));
            return true;
        }
        return false;
    }

    private static bool Find(Snapshot snapshot, int id, out Vector3 value)
    {
        foreach (var pose in snapshot.Poses)
            if (pose.Id == id) { value = pose.Position; return true; }
        value = default;
        return false;
    }
}
