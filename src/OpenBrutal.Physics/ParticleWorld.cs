using System.Numerics;

namespace OpenBrutal.Physics;

public readonly record struct Particle(Vector3 Position, Vector3 Velocity, float Radius,
    float InverseMass = 1, float Restitution = 0.5f);

public readonly record struct Contact(int First, int Second, Vector3 Normal, float Impulse);

/// <summary>Single-threaded discrete sphere solver. Planar mode constrains all motion to XY.</summary>
public sealed class ParticleWorld
{
    private readonly List<Particle> _bodies = [];
    private readonly List<Contact> _contacts = [];
    public bool Planar { get; }
    public int Count => _bodies.Count;
    public IReadOnlyList<Contact> Contacts { get; }

    public ParticleWorld(bool planar = false)
    {
        Planar = planar;
        Contacts = _contacts.AsReadOnly();
    }

    public Particle this[int index]
    {
        get => _bodies[index];
        set { Validate(value); _bodies[index] = value; }
    }

    public int Add(Particle body)
    {
        Validate(body);
        _bodies.Add(body);
        return Count - 1;
    }

    private void Validate(Particle body)
    {
        if (!float.IsFinite(body.Position.LengthSquared()) || !float.IsFinite(body.Velocity.LengthSquared()) ||
            !float.IsFinite(body.Radius) || body.Radius <= 0 || !float.IsFinite(body.InverseMass) ||
            body.InverseMass < 0 || !(body.Restitution >= 0 && body.Restitution <= 1) ||
            (body.InverseMass == 0 && body.Velocity != Vector3.Zero) ||
            (Planar && (body.Position.Z != 0 || body.Velocity.Z != 0)))
            throw new ArgumentException("Invalid particle for this world.", nameof(body));
    }

    public void Step(float seconds, Vector3 gravity)
    {
        if (!float.IsFinite(seconds) || seconds <= 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (!float.IsFinite(gravity.LengthSquared()) || (Planar && gravity.Z != 0))
            throw new ArgumentException("Invalid gravity.", nameof(gravity));
        _contacts.Clear();
        for (int i = 0; i < Count; i++)
        {
            var p = _bodies[i];
            if (p.InverseMass == 0) continue;
            var velocity = p.Velocity + gravity * seconds;
            this[i] = p with { Velocity = velocity, Position = p.Position + velocity * seconds };
        }
        for (int i = 0; i < Count; i++)
            for (int j = i + 1; j < Count; j++) Resolve(i, j);
    }

    private void Resolve(int i, int j)
    {
        var a = _bodies[i];
        var b = _bodies[j];
        float sum = a.InverseMass + b.InverseMass;
        if (sum == 0) return;
        var offset = b.Position - a.Position;
        float distance = offset.Length();
        float overlap = a.Radius + b.Radius - distance;
        if (overlap < 0) return;

        // Coincident centers have no unique separation axis. Use a stable fallback.
        var normal = distance > 1e-8f ? offset / distance : Vector3.UnitX;
        float approach = MathF.Min(0, Vector3.Dot(b.Velocity - a.Velocity, normal));
        float impulse = -(1 + MathF.Min(a.Restitution, b.Restitution)) * approach / sum;
        if (!float.IsFinite(sum) || !float.IsFinite(impulse)) throw new ArithmeticException("Contact overflow.");
        this[i] = a with
        {
            Position = a.Position - normal * (overlap * (a.InverseMass / sum)),
            Velocity = a.Velocity - normal * (impulse * a.InverseMass)
        };
        this[j] = b with
        {
            Position = b.Position + normal * (overlap * (b.InverseMass / sum)),
            Velocity = b.Velocity + normal * (impulse * b.InverseMass)
        };
        _contacts.Add(new(i, j, normal, impulse));
    }
}
