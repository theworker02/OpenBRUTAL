using System.Numerics;

namespace OpenBrutal.Physics;

/// <summary>Position and linear velocity at the center of mass. Angles are in radians.</summary>
public readonly record struct Motion2D(Vector2 Position, Vector2 Velocity = default,
    float Angle = 0, float AngularVelocity = 0);

/// <summary>Normal points from First to Second. Impulses are totals for this step.</summary>
public readonly record struct Contact2D(int First, int Second, Vector2 Point, Vector2 Normal,
    float Penetration, float NormalImpulse, float TangentImpulse);

/// <summary>Single-threaded rigid bodies. Zero mass denotes a fixed or kinematic obstacle.</summary>
public sealed partial class RigidWorld2D
{
    private sealed class Body(int id, Motion2D motion, Vector2 half, float radius,
        float invMass, float invInertia, float friction, float bounce)
    {
        public readonly int Id = id;
        public Motion2D State = motion;
        public bool Continuous;
        public readonly Vector2 Half = half;
        public readonly float Radius = radius, InvMass = invMass, InvInertia = invInertia;
        public readonly float Friction = friction, Bounce = bounce;
        public Vector2 X, Y, Min, Max;
        public Vector2 Center => State.Position;

        public void UpdateBounds()
        {
            var (sin, cos) = MathF.SinCos(State.Angle);
            X = new(cos, sin);
            Y = new(-sin, cos);
            var extent = Radius > 0 ? new Vector2(Radius) : Vector2.Abs(X) * Half.X + Vector2.Abs(Y) * Half.Y;
            Min = Center - extent;
            Max = Center + extent;
        }

        public Vector2 VelocityAt(Vector2 arm) => State.Velocity + Perp(arm) * State.AngularVelocity;

        public void Push(Vector2 impulse, Vector2 arm)
        {
            if (InvMass == 0) return;
            State = State with
            {
                Velocity = State.Velocity + impulse * InvMass,
                AngularVelocity = State.AngularVelocity + Cross(arm, impulse) * InvInertia
            };
        }
    }

    private struct Constraint
    {
        public Body A, B;
        public Vector2 Point, Normal, RA, RB;
        public float Depth, NormalMass, TangentMass, Friction, Target, NormalImpulse, TangentImpulse;
    }

    private readonly List<Body> _bodies = [];
    private readonly List<Body> _order = [];
    private readonly List<Constraint> _constraints = [];
    private readonly List<Contact2D> _contacts = [];
    public IReadOnlyList<Contact2D> Contacts { get; }
    public int Count => _bodies.Count;
    public int CandidatePairs { get; private set; }
    public Motion2D this[int id] => _bodies[id].State;

    public RigidWorld2D()
    {
        Contacts = _contacts.AsReadOnly();
        Impacts = _impacts.AsReadOnly();
    }

    public int AddCircle(Motion2D motion, float radius, float mass = 1, float friction = .5f, float restitution = 0)
    {
        if (!Dimension(radius)) throw new ArgumentOutOfRangeException(nameof(radius));
        return Add(motion, default, radius, mass, mass * radius * radius * .5f, friction, restitution);
    }

    /// <summary>Size is the full width and height in local axes.</summary>
    public int AddBox(Motion2D motion, Vector2 size, float mass = 1, float friction = .5f, float restitution = 0)
    {
        if (!Dimension(size.X) || !Dimension(size.Y)) throw new ArgumentOutOfRangeException(nameof(size));
        return Add(motion, size * .5f, 0, mass, mass * size.LengthSquared() / 12, friction, restitution);
    }

    private static bool Dimension(float x) => x is >= .0001f and <= 1_000_000;
    private static bool Finite(Vector2 v) => float.IsFinite(v.LengthSquared());
    private static bool Valid(Motion2D m) => Finite(m.Position) && Finite(m.Velocity) &&
        float.IsFinite(m.Angle) && float.IsFinite(m.AngularVelocity);

    private int Add(Motion2D motion, Vector2 half, float radius, float mass, float inertia, float friction, float restitution)
    {
        if (mass != 0 && !Dimension(mass)) throw new ArgumentOutOfRangeException(nameof(mass));
        if (!(friction >= 0 && friction <= 1)) throw new ArgumentOutOfRangeException(nameof(friction));
        if (!(restitution >= 0 && restitution <= 1)) throw new ArgumentOutOfRangeException(nameof(restitution));
        if (!Valid(motion) || (mass == 0 && (motion.Velocity != Vector2.Zero || motion.AngularVelocity != 0)))
            throw new ArgumentException("Invalid body motion.", nameof(motion));
        var body = new Body(Count, motion, half, radius, mass == 0 ? 0 : 1 / mass,
            mass == 0 ? 0 : 1 / inertia, friction, restitution);
        body.UpdateBounds();
        _bodies.Add(body);
        _order.Add(body);
        return body.Id;
    }

    /// <summary>Give a zero-mass obstacle prescribed linear motion. Set zero to stop it.</summary>
    public void SetKinematicVelocity(int id, Vector2 velocity)
    {
        var body = _bodies[id];
        if (body.InvMass != 0) throw new ArgumentException("Expected a zero-mass obstacle.", nameof(id));
        if (!Finite(velocity)) throw new ArgumentException("Non-finite velocity.", nameof(velocity));
        body.State = body.State with { Velocity = velocity };
    }

    /// <summary>Apply the implicit velocity update for a damped spring at the center of mass.
    /// Call before Step with the same timestep. Frequency is in Hz, damping ratio 1 is critical.</summary>
    public void ApplySpring(int id, Vector2 target, float hertz, float dampingRatio, float seconds)
    {
        var body = _bodies[id];
        if (body.InvMass == 0) throw new ArgumentException("Spring requires a dynamic body.", nameof(id));
        if (!Finite(target)) throw new ArgumentException("Invalid spring target.", nameof(target));
        var (retain, pull) = SpringFactors(hertz,dampingRatio,seconds);
        var velocity = body.State.Velocity * retain +
            (target-body.Center) * pull;
        if (!Finite(velocity)) throw new ArithmeticException("Spring velocity overflow.");
        body.State = body.State with { Velocity = velocity };
    }

    private static (float Retain,float Pull) SpringFactors(float hertz, float dampingRatio, float seconds)
    {
        if (!(hertz is > 0 and <= 10000)) throw new ArgumentOutOfRangeException(nameof(hertz));
        if (!(dampingRatio is >= 0 and <= 100)) throw new ArgumentOutOfRangeException(nameof(dampingRatio));
        if (!float.IsFinite(seconds) || seconds <= 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        double omega = Math.Tau * hertz, phase = omega * seconds;
        double inverse = 1 / (1 + phase * (2 * dampingRatio + phase));
        return ((float)inverse,(float)(inverse * omega * phase));
    }

    /// <summary>Steer toward the nearest equivalent angle before Step. Target is in radians.</summary>
    public void ApplyAngularSpring(int id, float target, float hertz, float dampingRatio, float seconds)
    {
        var body = _bodies[id];
        if (body.InvMass == 0) throw new ArgumentException("Spring requires a dynamic body.", nameof(id));
        if (!float.IsFinite(target)) throw new ArgumentOutOfRangeException(nameof(target));
        var (retain,pull) = SpringFactors(hertz,dampingRatio,seconds);
        double arc = Math.IEEERemainder((double)target-body.State.Angle,Math.Tau);
        float spin = body.State.AngularVelocity*retain + (float)arc*pull;
        if (!float.IsFinite(spin)) throw new ArithmeticException("Spring velocity overflow.");
        body.State = body.State with { AngularVelocity = spin };
    }

    /// <summary>Drive a body toward radians per second, capped by torque and rotational inertia.</summary>
    public void ApplyMotor(int id, float speed, float maxTorque, float seconds)
    {
        var body = _bodies[id];
        if (body.InvInertia == 0) throw new ArgumentException("Motor requires a dynamic body.",nameof(id));
        if (!float.IsFinite(speed)) throw new ArgumentOutOfRangeException(nameof(speed));
        if (!(maxTorque >= 0 && float.IsFinite(maxTorque))) throw new ArgumentOutOfRangeException(nameof(maxTorque));
        if (!(seconds > 0 && float.IsFinite(seconds))) throw new ArgumentOutOfRangeException(nameof(seconds));
        double limit = (double)maxTorque*seconds*body.InvInertia;
        double current = body.State.AngularVelocity;
        float spin = (float)Math.Clamp((double)speed,current-limit,current+limit);
        body.State = body.State with { AngularVelocity = spin };
    }

    /// <summary>Track the shortest arc with an exponential response, speed limit and torque budget.</summary>
    public void ApplyAngleDrive(int id, float target, float halfLife, float maxSpeed, float maxTorque, float seconds)
    {
        if (!float.IsFinite(target)) throw new ArgumentOutOfRangeException(nameof(target));
        if (!(halfLife>0 && float.IsFinite(halfLife))) throw new ArgumentOutOfRangeException(nameof(halfLife));
        if (!(maxSpeed>=0 && float.IsFinite(maxSpeed))) throw new ArgumentOutOfRangeException(nameof(maxSpeed));
        if (!(seconds>0 && float.IsFinite(seconds))) throw new ArgumentOutOfRangeException(nameof(seconds));
        double arc=Math.IEEERemainder((double)target-this[id].Angle,Math.Tau);
        double speed=-arc*double.ExpM1(-Math.Log(2)*seconds/halfLife)/seconds;
        ApplyMotor(id,(float)Math.Clamp(speed,-maxSpeed,maxSpeed),maxTorque,seconds);
    }

    /// <summary>Follow a moving anchor. Without saturation, positional error halves every halfLife seconds.</summary>
    public void ApplyTrackingDrive(int id, Vector2 anchor, Vector2 feedForward, float halfLife, float maxForce, float seconds)
    {
        if (!Finite(anchor)) throw new ArgumentOutOfRangeException(nameof(anchor));
        if (!Finite(feedForward)) throw new ArgumentOutOfRangeException(nameof(feedForward));
        if (!(halfLife>0 && float.IsFinite(halfLife))) throw new ArgumentOutOfRangeException(nameof(halfLife));
        if (!(seconds>0 && float.IsFinite(seconds))) throw new ArgumentOutOfRangeException(nameof(seconds));
        var p=this[id].Position;
        double gain=-double.ExpM1(-Math.Log(2)*seconds/halfLife)/seconds;
        ApplyVelocityDrive(id,new((float)(feedForward.X+((double)anchor.X-p.X)*gain),
            (float)(feedForward.Y+((double)anchor.Y-p.Y)*gain)),maxForce,seconds);
    }

    /// <summary>Steer toward a world velocity, limiting the total impulse to force times timestep.</summary>
    public void ApplyVelocityDrive(int id, Vector2 target, float maxForce, float seconds)
    {
        var body = _bodies[id];
        if (body.InvMass==0) throw new ArgumentException("Drive requires a dynamic body.",nameof(id));
        if (!Finite(target)) throw new ArgumentOutOfRangeException(nameof(target));
        if (!(maxForce>=0 && float.IsFinite(maxForce))) throw new ArgumentOutOfRangeException(nameof(maxForce));
        if (!(seconds>0 && float.IsFinite(seconds))) throw new ArgumentOutOfRangeException(nameof(seconds));
        var v=body.State.Velocity;
        double dx=(double)target.X-v.X, dy=(double)target.Y-v.Y;
        double distance=Math.Sqrt(dx*dx+dy*dy);
        double step=(double)maxForce*body.InvMass*seconds;
        var velocity=distance<=step ? target : new Vector2((float)(v.X+dx*step/distance),(float)(v.Y+dy*step/distance));
        body.State=body.State with { Velocity=velocity };
    }

    /// <summary>Exponential linear and spin damping. Rates are inverse seconds.</summary>
    public void ApplyDrag(int id, float linearRate, float angularRate, float seconds)
    {
        var body = _bodies[id];
        if (body.InvMass == 0) throw new ArgumentException("Drag requires a dynamic body.",nameof(id));
        if (!(seconds > 0 && float.IsFinite(seconds))) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (!(linearRate >= 0 && float.IsFinite(linearRate))) throw new ArgumentOutOfRangeException(nameof(linearRate));
        if (!(angularRate >= 0 && float.IsFinite(angularRate))) throw new ArgumentOutOfRangeException(nameof(angularRate));
        body.State = body.State with {
            Velocity = body.State.Velocity*MathF.Exp(-linearRate*seconds),
            AngularVelocity = body.State.AngularVelocity*MathF.Exp(-angularRate*seconds)
        };
    }

    /// <summary>Integrate body-local force for a timestep. An offset nozzle also generates torque.</summary>
    public void ApplyThruster(int id, Vector2 force, Vector2 nozzle, float seconds)
    {
        var body = _bodies[id];
        if (body.InvMass == 0) throw new ArgumentException("Thruster requires a dynamic body.",nameof(id));
        if (!(seconds > 0 && float.IsFinite(seconds))) throw new ArgumentOutOfRangeException(nameof(seconds));
        Vector2 Rotate(Vector2 v) => body.X*v.X+body.Y*v.Y;
        ApplyImpulse(id,Rotate(force)*seconds,body.Center+Rotate(nozzle));
    }

    /// <summary>Apply a world-space impulse. Omitting the point applies it at the center.</summary>
    public void ApplyImpulse(int id, Vector2 impulse, Vector2? point = null)
    {
        var body = _bodies[id];
        var arm = (point ?? body.Center) - body.Center;
        if (!Finite(impulse) || !Finite(arm)) throw new ArgumentException("Invalid impulse or application point.");
        var before = body.State;
        body.Push(impulse, arm);
        if (!Valid(body.State))
        {
            body.State = before;
            throw new ArithmeticException("Impulse overflow.");
        }
    }

    public void Step(float seconds, Vector2 gravity, int iterations = 10)
    {
        if (!float.IsFinite(seconds) || seconds <= 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (!Finite(gravity)) throw new ArgumentOutOfRangeException(nameof(gravity));
        if (iterations is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(iterations));
        _contacts.Clear();
        _impacts.Clear();
        SweepLimitReached = false;
        _constraints.Clear();
        CandidatePairs = 0;
        foreach (var body in _bodies)
        {
            if (body.InvMass != 0)
            {
                var m = body.State;
                var v = m.Velocity + gravity * seconds;
                var next = new Motion2D(m.Position + v * seconds, v,
                    MathF.IEEERemainder(m.Angle + m.AngularVelocity * seconds, MathF.Tau), m.AngularVelocity);
                if (!Valid(next)) throw new ArithmeticException("Motion overflow.");
                if (body.Continuous) body.State = m with { Velocity = v };
                else body.State = next;
            }
            body.UpdateBounds();
        }
        AdvanceContinuous(seconds);
        // Kinematic poses stay at the step origin during the shared sweep.
        foreach (var body in _bodies)
        {
            if (body.InvMass != 0 || body.State.Velocity == default) continue;
            var next = body.State with { Position = body.Center + body.State.Velocity * seconds };
            if (!Valid(next)) throw new ArithmeticException("Kinematic motion overflow.");
            body.State = next;
            body.UpdateBounds();
        }
        // Sweep on X, breaking ties by stable body ID.
        _order.Sort(static (a, b) => a.Min.X == b.Min.X ? a.Id.CompareTo(b.Id) : a.Min.X.CompareTo(b.Min.X));
        for (int i = 0; i < Count; i++)
        {
            var a = _order[i];
            for (int j = i + 1; j < Count; j++)
            {
                var b = _order[j];
                if (b.Min.X > a.Max.X) break;
                if (b.Min.Y > a.Max.Y || a.Min.Y > b.Max.Y || a.InvMass + b.InvMass == 0) continue;
                CandidatePairs++;
                if (a.Id < b.Id) Detect(a, b);
                else Detect(b, a);
            }
        }
        var constraints = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_constraints);
        foreach (var joint in _joints.Values) joint.Prepare();
        for (int pass = 0; pass < iterations; pass++)
        {
            foreach (ref var c in constraints) Solve(ref c);
            foreach (var joint in _joints.Values) joint.SolveVelocity();
        }

        CorrectPositions(constraints);
        for (int pass = 0; pass < iterations && _joints.Count > 0; pass++)
        {
            bool changed = false;
            foreach (var joint in _joints.Values) changed |= joint.Correct();
            if (!changed) break;
        }
        foreach (ref readonly var c in constraints)
            _contacts.Add(new(c.A.Id, c.B.Id, c.Point, c.Normal, c.Depth, c.NormalImpulse, c.TangentImpulse));
        foreach (var body in _bodies)
            if (!Valid(body.State)) throw new ArithmeticException("Solver overflow.");
    }

    private static Vector2 Perp(Vector2 v) => new(-v.Y, v.X);
    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    private static float EffectiveMass(Body a, Body b, Vector2 ra, Vector2 rb, Vector2 axis)
    {
        float x = Cross(ra, axis), y = Cross(rb, axis);
        return 1 / (a.InvMass + b.InvMass + x * x * a.InvInertia + y * y * b.InvInertia);
    }

    private void Contact(Body a, Body b, Vector2 normal, Vector2 point, float depth)
    {
        var ra = point - a.Center;
        var rb = point - b.Center;
        float speed = Vector2.Dot(b.VelocityAt(rb) - a.VelocityAt(ra), normal);
        _constraints.Add(new Constraint
        {
            A = a, B = b, Point = point, Normal = normal, Depth = depth, RA = ra, RB = rb,
            NormalMass = EffectiveMass(a, b, ra, rb, normal),
            TangentMass = EffectiveMass(a, b, ra, rb, Perp(normal)),
            Friction = MathF.Sqrt(a.Friction * b.Friction),
            Target = speed < -.25f ? -MathF.Min(a.Bounce, b.Bounce) * speed : 0
        });
    }

    private static void Solve(ref Constraint c)
    {
        var a = c.A;
        var b = c.B;
        var velocity = b.VelocityAt(c.RB) - a.VelocityAt(c.RA);
        float delta = (c.Target - Vector2.Dot(velocity, c.Normal)) * c.NormalMass;
        float next = MathF.Max(0, c.NormalImpulse + delta);
        var impulse = (next - c.NormalImpulse) * c.Normal;
        c.NormalImpulse = next;
        a.Push(-impulse, c.RA);
        b.Push(impulse, c.RB);

        var tangent = Perp(c.Normal);
        velocity = b.VelocityAt(c.RB) - a.VelocityAt(c.RA);
        float limit = c.Friction * next;
        next = Math.Clamp(c.TangentImpulse - Vector2.Dot(velocity, tangent) * c.TangentMass, -limit, limit);
        impulse = (next - c.TangentImpulse) * tangent;
        c.TangentImpulse = next;
        a.Push(-impulse, c.RA);
        b.Push(impulse, c.RB);
    }
}
