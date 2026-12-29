using System.Numerics;

namespace OpenBrutal.Physics;

public readonly record struct DistanceJoint2D(int First, int Second, Vector2 AnchorA, Vector2 AnchorB, float Length)
{
    public float Error => Vector2.Distance(AnchorA, AnchorB) - Length;
}

public sealed partial class RigidWorld2D
{
    private readonly Dictionary<int, Joint> _joints = [];
    private int _nextJoint;

    /// <summary>Attach two body-local points. Connected bodies still collide.</summary>
    public int AddDistanceJoint(int first, int second, float length, Vector2 localA = default, Vector2 localB = default)
    {
        var a = _bodies[first];
        var b = _bodies[second];
        if (a == b || a.InvMass + b.InvMass == 0)
            throw new ArgumentException("Choose distinct bodies with at least one movable body.");
        if (!Dimension(length)) throw new ArgumentOutOfRangeException(nameof(length));
        if (!Finite(localA) || !Finite(localB)) throw new ArgumentException("Invalid local anchor.");
        int id = checked(_nextJoint++);
        _joints.Add(id, new Joint(a, b, localA, localB, length));
        return id;
    }

    /// <summary>Read current world-space endpoints and the requested separation.</summary>
    public DistanceJoint2D GetDistanceJoint(int id) => _joints[id].Snapshot();
    public bool RemoveDistanceJoint(int id) => _joints.Remove(id);

    private sealed class Joint(Body a, Body b, Vector2 localA, Vector2 localB, float length)
    {
        private Vector2 _ra, _rb, _axis;
        private float _mass;

        private static Vector2 Rotate(Vector2 local, float angle)
        {
            if (local == default) return default;
            var (sin, cos) = MathF.SinCos(angle);
            return local * cos + Perp(local) * sin;
        }

        public DistanceJoint2D Snapshot() => new(a.Id, b.Id,
            a.Center + Rotate(localA, a.State.Angle), b.Center + Rotate(localB, b.State.Angle), length);

        public float Prepare()
        {
            _ra = Rotate(localA, a.State.Angle);
            _rb = Rotate(localB, b.State.Angle);
            var delta = (b.Center + _rb) - (a.Center + _ra);
            float distance = delta.Length();
            _axis = distance > 0 ? delta / distance : Vector2.UnitX;
            _mass = EffectiveMass(a, b, _ra, _rb, _axis);
            return distance - length;
        }

        public void SolveVelocity()
        {
            float speed = Vector2.Dot(b.VelocityAt(_rb) - a.VelocityAt(_ra), _axis);
            var impulse = _axis * (speed * _mass);
            a.Push(impulse, _ra);
            b.Push(-impulse, _rb);
        }

        public bool Correct()
        {
            float error = Prepare();
            if (error == 0) return false;
            var correction = _axis * (error * _mass);
            Move(a, _ra, correction);
            Move(b, _rb, -correction);
            return true;
        }

        private static void Move(Body body, Vector2 arm, Vector2 correction)
        {
            if (body.InvMass == 0) return;
            var m = body.State;
            float turn = Math.Clamp(Cross(arm, correction) * body.InvInertia, -.2f, .2f);
            body.State = m with
            {
                Position = m.Position + correction * body.InvMass,
                Angle = MathF.IEEERemainder(m.Angle + turn, MathF.Tau)
            };
        }
    }
}
