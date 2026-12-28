using System.Numerics;

namespace OpenBrutal.Mathematics;

/// <summary>Right-handed SRT; System.Numerics row-vector conventions. Local * parent yields world.</summary>
public readonly record struct Transform(Vector3 Translation, Quaternion Rotation, Vector3 Scale)
{
    public static Transform Identity => new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    public Matrix4x4 ToMatrix()
    {
        float length = Rotation.LengthSquared();
        if (!float.IsFinite(length) || length < 1e-12f) throw new InvalidOperationException("Invalid rotation.");
        if (!Geometry.IsFinite(Translation) || !Geometry.IsFinite(Scale)) throw new InvalidOperationException("Invalid transform.");
        return Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(Rotation)) *
            Matrix4x4.CreateTranslation(Translation);
    }

    public Vector3 TransformPoint(Vector3 point) => Vector3.Transform(point, ToMatrix());
}

public readonly record struct Aabb
{
    public Vector3 Min { get; }
    public Vector3 Max { get; }
    public Aabb(Vector3 min, Vector3 max)
    {
        if (!Geometry.IsFinite(min) || !Geometry.IsFinite(max) || min.X > max.X || min.Y > max.Y || min.Z > max.Z)
            throw new ArgumentException("Invalid bounding box.");
        Min = min; Max = max;
    }
    public bool Contains(Vector3 p) => p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y && p.Z >= Min.Z && p.Z <= Max.Z;
    public bool Intersects(Aabb b) => Min.X <= b.Max.X && Max.X >= b.Min.X && Min.Y <= b.Max.Y && Max.Y >= b.Min.Y && Min.Z <= b.Max.Z && Max.Z >= b.Min.Z;
    public Aabb Merge(Aabb b) => new(Vector3.Min(Min, b.Min), Vector3.Max(Max, b.Max));

    /// <summary>Ray parameter in direction units; direction need not be normalized. Tangents count as hits.</summary>
    public bool IntersectRay(Vector3 origin, Vector3 direction, out float enter)
    {
        enter = 0;
        if (!Geometry.IsFinite(origin) || !Geometry.IsFinite(direction) || direction == Vector3.Zero) return false;
        float exit = float.PositiveInfinity;
        return Slab(origin.X, direction.X, Min.X, Max.X, ref enter, ref exit) &&
               Slab(origin.Y, direction.Y, Min.Y, Max.Y, ref enter, ref exit) &&
               Slab(origin.Z, direction.Z, Min.Z, Max.Z, ref enter, ref exit);
    }

    private static bool Slab(float origin, float direction, float min, float max, ref float enter, ref float exit)
    {
        if (direction == 0) return origin >= min && origin <= max;
        float a = (min - origin) / direction, b = (max - origin) / direction;
        if (a > b) (a, b) = (b, a);
        enter = MathF.Max(enter, a);
        exit = MathF.Min(exit, b);
        return enter <= exit;
    }
}

public static class Geometry
{
    public static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
