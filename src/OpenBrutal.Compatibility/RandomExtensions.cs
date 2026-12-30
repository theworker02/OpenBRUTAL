using Brutal.Numerics;

namespace Brutal.Maths;

public static class RandomExtensions
{
    public static float NextSingle(this Random random,float minimum,float maximum)
    {
        if (!float.IsFinite(minimum) || !float.IsFinite(maximum) || minimum>=maximum)
            throw new ArgumentException("Expected finite ascending bounds.");
        return Math.Clamp((float)double.Lerp(minimum,maximum,random.NextDouble()),minimum,float.BitDecrement(maximum));
    }

    private static void Check(float radius)
    {
        if (!float.IsFinite(radius) || radius<0) throw new ArgumentOutOfRangeException(nameof(radius));
    }

    public static float2 NextSinglePointInRectangle(this Random random,float width,float height)
    {
        Check(width);
        Check(height);
        return new(width*random.NextSingle(),height*random.NextSingle());
    }

    public static float2 NextSinglePointInCircle(this Random random,float radius)
    {
        Check(radius);
        float r=radius*MathF.Sqrt(random.NextSingle());
        var (sin,cos)=MathF.SinCos(MathF.Tau*random.NextSingle());
        return new(r*cos,r*sin);
    }

    public static float3 NextSingleUnit3(this Random random)
    {
        float z=random.NextSingle(-1,1);
        float radius=MathF.Sqrt(1-z*z);
        var (sin,cos)=MathF.SinCos(MathF.Tau*random.NextSingle());
        return new(radius*cos,radius*sin,z);
    }

    public static float3 NextSinglePointInSphere(this Random random,float radius)
    {
        Check(radius);
        return random.NextSingleUnit3()*(radius*MathF.Cbrt(random.NextSingle()));
    }
}
