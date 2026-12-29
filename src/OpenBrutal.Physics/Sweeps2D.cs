using System.Numerics;

namespace OpenBrutal.Physics;

/// <summary>Fraction of the requested displacement, disk center and outward obstacle normal.</summary>
public readonly record struct CircleHit2D(int Obstacle, float Fraction, Vector2 Center, Vector2 Normal);

/// <summary>One continuous collision, timed from the beginning of the step in seconds.</summary>
public readonly record struct Impact2D(int Disk, int Obstacle, float Time, Vector2 Point,
    Vector2 Normal, float NormalImpulse);

public sealed partial class RigidWorld2D
{
    private readonly List<Impact2D> _impacts = [];
    public IReadOnlyList<Impact2D> Impacts { get; }
    public bool SweepLimitReached { get; private set; }

    public void SetContinuous(int id, bool enabled = true)
    {
        var disk = _bodies[id];
        if (disk.Radius == 0 || disk.InvMass == 0)
            throw new ArgumentException("Continuous motion requires a dynamic disk.", nameof(id));
        disk.Continuous = enabled;
    }

    /// <summary>First approaching hit against zero-mass geometry at its current pose. Zero travel and separating motion miss.</summary>
    public CircleHit2D? CastCircle(Vector2 start, float radius, Vector2 travel) =>
        Sweep(start, radius, travel, -1);

    private CircleHit2D? Sweep(Vector2 start, float radius, Vector2 travel, int exclude, float elapsed = 0, float duration = 0)
    {
        if (!Dimension(radius)) throw new ArgumentOutOfRangeException(nameof(radius));
        if (!Finite(start) || !Finite(travel) || !Finite(start + travel))
            throw new ArgumentException("Invalid sweep coordinates.");
        if (travel == default && duration == 0) return null;
        var lo = Vector2.Min(start, start + travel) - new Vector2(radius);
        var hi = Vector2.Max(start, start + travel) + new Vector2(radius);
        CircleHit2D? best = null;
        foreach (var obstacle in _bodies)
        {
            if (obstacle.Id == exclude || obstacle.InvMass != 0) continue;
            var velocity = obstacle.State.Velocity;
            if (velocity == default && (obstacle.Max.X < lo.X || obstacle.Min.X > hi.X ||
                obstacle.Max.Y < lo.Y || obstacle.Min.Y > hi.Y)) continue;
            var offset = start - (obstacle.Center + velocity * elapsed);
            var relative = travel - velocity * duration;
            if (relative == default) continue;
            if (obstacle.Radius > 0)
            {
                if (RoundHit(offset, relative, obstacle.Radius + radius, out float t, out var normal))
                    Consider(obstacle.Id, t, normal);
                continue;
            }

            // A disk expands the box into four finite face strips and four round corners.
            var x = obstacle.X;
            var y = obstacle.Y;
            var p = new Vector2(Vector2.Dot(offset, x), Vector2.Dot(offset, y));
            var v = new Vector2(Vector2.Dot(relative, x), Vector2.Dot(relative, y));
            var h = obstacle.Half;
            var nearest = p - Vector2.Clamp(p, -h, h);
            if (nearest.LengthSquared() <= radius * radius)
            {
                var gap = h - Vector2.Abs(p);
                var n = nearest != default ? Vector2.Normalize(nearest) :
                    gap.X < gap.Y ? new Vector2(MathF.CopySign(1, p.X), 0) :
                    new Vector2(0, MathF.CopySign(1, p.Y));
                Consider(obstacle.Id, 0, n.X * x + n.Y * y);
                continue;
            }
            if (v.X != 0)
            {
                float sign = -MathF.Sign(v.X);
                float t = (sign * (h.X + radius) - p.X) / v.X;
                if (MathF.Abs(p.Y + t * v.Y) <= h.Y) Consider(obstacle.Id, t, sign * x);
            }
            if (v.Y != 0)
            {
                float sign = -MathF.Sign(v.Y);
                float t = (sign * (h.Y + radius) - p.Y) / v.Y;
                if (MathF.Abs(p.X + t * v.X) <= h.X) Consider(obstacle.Id, t, sign * y);
            }
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            {
                var corner = new Vector2(sx * h.X, sy * h.Y);
                if (RoundHit(p - corner, v, radius, out float t, out var n) && sx*n.X >= 0 && sy*n.Y >= 0)
                    Consider(obstacle.Id, t, n.X * x + n.Y * y);
            }
        }
        return best;

        void Consider(int id, float fraction, Vector2 normal)
        {
            if (!(fraction >= 0 && fraction <= 1) || Vector2.Dot(normal, travel - _bodies[id].State.Velocity * duration) >= 0 ||
                best is { } previous && fraction >= previous.Fraction) return;
            best = new(id, fraction, start + travel * fraction, normal);
        }
    }

    private static bool RoundHit(Vector2 p, Vector2 v, float radius, out float t, out Vector2 normal)
    {
        t = 0;
        normal = default;
        double a = (double)v.X*v.X + (double)v.Y*v.Y;
        double b = (double)p.X*v.X + (double)p.Y*v.Y;
        double c = (double)p.X*p.X + (double)p.Y*p.Y - (double)radius*radius;
        if (b >= 0) return false;
        double determinant = b*b - a*c;
        if (determinant <= 0) return false;
        // Use the conjugate form of the near root to avoid cancellation near contact.
        double fraction = c <= 0 ? 0 : c / (-b + Math.Sqrt(determinant));
        if (fraction > 1) return false;
        t = (float)fraction;
        normal = Vector2.Normalize(new((float)(p.X + v.X*fraction), (float)(p.Y + v.Y*fraction)));
        return true;
    }

    // Resolve the earliest event globally so both sides of a disk collision
    // have advanced to exactly the same simulation time before exchanging momentum.
    private void AdvanceContinuous(float seconds)
    {
        _moving.Clear();
        foreach (var body in _bodies)
            if (body.Continuous) _moving.Add(body);
        if (_moving.Count == 0) return;

        float remaining = seconds;
        int lastA = -1, lastB = -1;
        for (long pass = 0; pass < 16L * _moving.Count && remaining > 0; pass++)
        {
            Body? disk = null;
            CircleHit2D? best = null;
            for (int i = 0; i < _moving.Count; i++)
            {
                var a = _moving[i];
                var hit = Sweep(a.Center, a.Radius, a.State.Velocity * remaining,
                    a.Id == lastA ? lastB : -1, seconds - remaining, remaining);
                if (hit is { } wall && (best == null || wall.Fraction < best.Value.Fraction))
                    (disk, best) = (a, wall);

                for (int j = i + 1; j < _moving.Count; j++)
                {
                    var b = _moving[j];
                    if (a.Id == lastA && b.Id == lastB) continue;
                    var travel = (a.State.Velocity - b.State.Velocity) * remaining;
                    if (!RoundHit(a.Center - b.Center, travel, a.Radius + b.Radius, out float t, out var n)
                        || (best is { } prior && t >= prior.Fraction)) continue;
                    disk = a;
                    best = new(b.Id, t, a.Center + a.State.Velocity * (remaining * t), n);
                }
            }
            float duration = remaining * (best?.Fraction ?? 1);
            foreach (var body in _moving)
            {
                var m = body.State;
                body.State = m with
                {
                    Position = m.Position + m.Velocity * duration,
                    Angle = MathF.IEEERemainder(m.Angle + m.AngularVelocity * duration, MathF.Tau)
                };
                body.UpdateBounds();
            }
            if (disk == null || best is not { } impact) return;
            remaining -= duration;
            disk.State = disk.State with { Position = impact.Center };
            disk.UpdateBounds();
            lastA = disk.Id;
            lastB = impact.Obstacle;
            var obstacle = _bodies[lastB];
            var point = impact.Center - disk.Radius * impact.Normal;
            Contact(obstacle, disk, impact.Normal, point, 0);
            var constraint = _constraints[^1];
            _constraints.RemoveAt(_constraints.Count - 1);
            Solve(ref constraint);
            _impacts.Add(new(disk.Id, obstacle.Id, seconds - remaining, point,
                impact.Normal, constraint.NormalImpulse));
        }
        if (remaining > 0) SweepLimitReached = true;
    }

    private readonly List<Body> _moving = [];
}
