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

    /// <summary>Predict from the newest adjacent pair for up to two ticks, using the shortest angular velocity.</summary>
    public bool TryPredictPlanar(int id, double lead, out Vector3 pose)
    {
        if (!(lead >= 0 && lead <= 2)) throw new ArgumentOutOfRangeException(nameof(lead));
        pose = default;
        if (Count == 0 || !Find(At(0),id,out var b)) return false;
        if (lead == 0) { pose = b; return true; }
        if (Count < 2 || At(0).Tick-At(1).Tick != 1 || !Find(At(1),id,out var a)) return false;
        var result = new Vector3((float)(b.X+lead*((double)b.X-a.X)),(float)(b.Y+lead*((double)b.Y-a.Y)),
            (float)Math.IEEERemainder(b.Z+lead*Math.IEEERemainder((double)b.Z-a.Z,Math.Tau),Math.Tau));
        if (!float.IsFinite(result.X) || !float.IsFinite(result.Y)) return false;
        pose = result;
        return true;
    }

    /// <summary>Publish a whole pose group together. If any prediction is missing, hold the whole group.</summary>
    public bool TryPlayPlanarGroup(ReadOnlySpan<int> ids, Span<Vector3> poses, ulong clock,
        double fraction, int delay, double predictionHorizon=1.5)
    {
        if (ids.Length is <1 or >74 || poses.Length<ids.Length) throw new ArgumentException("Invalid pose group.");
        if (delay<0 || delay>=Capacity) throw new ArgumentOutOfRangeException(nameof(delay));
        if (!(fraction>=0 && fraction<1)) throw new ArgumentOutOfRangeException(nameof(fraction));
        if (!(predictionHorizon>=0 && predictionHorizon<=2)) throw new ArgumentOutOfRangeException(nameof(predictionHorizon));
        if (Count==0) return false;
        Span<Vector3> group=stackalloc Vector3[ids.Length];
        ulong tick=clock<(ulong)delay ? 0 : clock-(ulong)delay;
        bool predict=tick>=At(0).Tick;
        double lead=predict && clock>=(ulong)delay ? Math.Min(predictionHorizon,tick-At(0).Tick+fraction) : 0;
        for (int i=0;i<ids.Length;i++)
        {
            if (!predict)
            {
                if (!TryPlayPlanar(ids[i],clock,fraction,delay,out group[i],predictionHorizon)) return false;
            }
            else if (!TryPredictPlanar(ids[i],lead,out group[i]))
            {
                for (int j=0;j<ids.Length;j++)
                    if (!TryPredictPlanar(ids[j],0,out group[j])) return false;
                break;
            }
        }
        group.CopyTo(poses);
        return true;
    }

    /// <summary>Read behind the sender clock. Bridge short losses, predict briefly and hold after longer stalls.</summary>
    public bool TryPlayPlanar(int id, ulong clock, double fraction, int delay, out Vector3 pose,
        double? predictionHorizon=null)
    {
        if (predictionHorizon is double horizon && !(horizon>=0 && horizon<=2))
            throw new ArgumentOutOfRangeException(nameof(predictionHorizon));
        if (delay<0 || delay>=Capacity) throw new ArgumentOutOfRangeException(nameof(delay));
        if (!(fraction>=0 && fraction<1)) throw new ArgumentOutOfRangeException(nameof(fraction));
        pose=default;
        if (Count==0) return false;
        ulong tick=clock<(ulong)delay ? 0 : clock-(ulong)delay;
        if (clock<(ulong)delay) fraction=0;
        if (tick<At(0).Tick)
            return TrySampleSmoothPlanar(id,tick,fraction,out pose) || TrySamplePlanar(id,tick,fraction,out pose,3);
        double lead=tick-At(0).Tick+fraction;
        // Optionally freeze at the extrapolated endpoint so loss cannot rewind the display.
        if (predictionHorizon.HasValue) lead=Math.Min(lead,predictionHorizon.Value);
        return (lead<=2 && TryPredictPlanar(id,lead,out pose)) || TryPredictPlanar(id,0,out pose);
    }

    /// <summary>Monotone cubic interpolation between adjacent planar updates. Falls back to linear at boundaries.</summary>
    public bool TrySampleSmoothPlanar(int id, ulong tick, double fraction, out Vector3 pose) =>
        Sample(id,tick,fraction,out pose,1,true,true);

    private static double Cubic(double a, double b, double c, double d, double t, bool angle = false)
    {
        static double Slope(double left, double right) =>
            left*right <= 0 ? 0 : 2*left*right/(left+right);
        double Delta(double x) => angle ? Math.IEEERemainder(x,Math.Tau) : x;
        double step = Delta(c-b);
        double m0 = Slope(Delta(b-a),step), m1 = Slope(step,Delta(d-c));
        return Delta(b + t*(m0 + t*(3*step-2*m0-m1 + t*(m0+m1-2*step))));
    }

    private bool Sample(int id, ulong tick, double fraction, out Vector3 position, ulong maxGap, bool planar, bool smooth=false)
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
            if (smooth && age+1 < Count && age >= 2 && left.Tick-At(age+1).Tick == 1 &&
                At(age-2).Tick-right.Tick == 1 && Find(At(age+1),id,out var prev) && Find(At(age-2),id,out var next))
            {
                position = new((float)Cubic(prev.X,a.X,b.X,next.X,t),
                    (float)Cubic(prev.Y,a.Y,b.Y,next.Y,t),(float)Cubic(prev.Z,a.Z,b.Z,next.Z,t,true));
                return true;
            }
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
