using System.Numerics;

namespace OpenBrutal.Physics;

public sealed partial class RigidWorld2D
{
    private void Detect(Body a, Body b)
    {
        if (a.Radius == 0 && b.Radius == 0) { Boxes(a, b); return; }
        if (a.Radius == 0) { CircleBox(b, a); return; }
        if (b.Radius == 0) { CircleBox(a, b); return; }

        var delta = b.Center - a.Center;
        float distance = delta.Length();
        float depth = a.Radius + b.Radius - distance;
        if (depth < 0) return;
        var normal = distance > 0 ? delta / distance : Vector2.UnitX;
        Contact(a, b, normal, a.Center + normal * (a.Radius - depth * .5f), depth);
    }

    private void CircleBox(Body circle, Body box)
    {
        var offset = circle.Center - box.Center;
        var local = new Vector2(Vector2.Dot(offset, box.X), Vector2.Dot(offset, box.Y));
        var closest = Vector2.Clamp(local, -box.Half, box.Half);
        var delta = closest - local;
        float distance = delta.Length();
        if (distance > circle.Radius) return;
        Vector2 normal;
        float depth;
        if (distance > 0)
        {
            normal = box.X * (delta.X / distance) + box.Y * (delta.Y / distance);
            depth = circle.Radius - distance;
        }
        else
        {
            // The center is inside the box. Eject through the nearest face.
            var gap = box.Half - Vector2.Abs(local);
            bool x = gap.X < gap.Y;
            normal = x ? -MathF.CopySign(1, local.X) * box.X : -MathF.CopySign(1, local.Y) * box.Y;
            depth = circle.Radius + (x ? gap.X : gap.Y);
        }
        var point = circle.Center + normal * (circle.Radius - depth * .5f);
        if (circle.Id < box.Id) Contact(circle, box, normal, point, depth);
        else Contact(box, circle, -normal, point, depth);
    }

    private static float Extent(Body box, Vector2 axis) =>
        box.Half.X * MathF.Abs(Vector2.Dot(box.X, axis)) + box.Half.Y * MathF.Abs(Vector2.Dot(box.Y, axis));

    private void Boxes(Body a, Body b)
    {
        // Test both pairs of face normals. The minimum overlap selects the reference face.
        ReadOnlySpan<Vector2> axes = [a.X, a.Y, b.X, b.Y];
        float minimum = float.PositiveInfinity;
        int best = 0;
        var delta = b.Center - a.Center;
        for (int i = 0; i < axes.Length; i++)
        {
            var axis = axes[i];
            float overlap = Extent(a, axis) + Extent(b, axis) - MathF.Abs(Vector2.Dot(delta, axis));
            if (overlap < 0) return;
            if (overlap < minimum) { minimum = overlap; best = i; }
        }

        var reference = best < 2 ? a : b;
        var incident = best < 2 ? b : a;
        var normal = Vector2.Dot(delta, axes[best]) < 0 ? -axes[best] : axes[best];
        var outward = best < 2 ? normal : -normal;
        var tangent = Perp(outward);
        float halfWidth = best % 2 == 0 ? reference.Half.Y : reference.Half.X;
        var face = reference.Center + outward * (best % 2 == 0 ? reference.Half.X : reference.Half.Y);

        // Clip the most opposing incident edge to the two side planes of the reference face.
        float dx = Vector2.Dot(outward, incident.X), dy = Vector2.Dot(outward, incident.Y);
        bool useX = MathF.Abs(dx) >= MathF.Abs(dy);
        var midpoint = incident.Center - (useX ? incident.X * MathF.CopySign(incident.Half.X, dx)
                                              : incident.Y * MathF.CopySign(incident.Half.Y, dy));
        var edge = useX ? incident.Y * incident.Half.Y : incident.X * incident.Half.X;
        float center = Vector2.Dot(midpoint - face, tangent);
        float slope = Vector2.Dot(edge, tangent);
        if (slope < 0) { slope = -slope; edge = -edge; }
        // The chosen incident edge is at most 45 degrees from the reference edge.
        float lo = MathF.Max(-1, (-halfWidth - center) / slope);
        float hi = MathF.Min(1, (halfWidth - center) / slope);
        if (hi < lo) return;
        for (int i = 0; i < 2; i++)
        {
            if (i == 1 && hi - lo < 1e-5f) break;
            var point = midpoint + edge * (i == 0 ? lo : hi);
            float depth = Vector2.Dot(face - point, outward);
            if (depth >= 0) Contact(a, b, normal, point + outward * (depth * .5f), depth);
        }
    }

    private static void CorrectPositions(ReadOnlySpan<Constraint> constraints)
    {
        // Apply one translation per pair, even when a face produced two contacts.
        for (int i = 0; i < constraints.Length; i++)
        {
            ref readonly var c = ref constraints[i];
            var a = c.A;
            var b = c.B;
            float depth = c.Depth;
            if (i + 1 < constraints.Length && constraints[i + 1].A == a && constraints[i + 1].B == b)
                depth = MathF.Max(depth, constraints[++i].Depth);
            var shift = .8f * MathF.Max(0, depth - .0005f) / (a.InvMass + b.InvMass) * c.Normal;
            a.State = a.State with { Position = a.Center - a.InvMass * shift };
            b.State = b.State with { Position = b.Center + b.InvMass * shift };
        }
    }
}
