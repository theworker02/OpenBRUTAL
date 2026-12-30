using System.Numerics;

namespace Brutal.Numerics;

public readonly record struct int2(int X,int Y);
public readonly record struct float2(float X,float Y);

public readonly record struct float3(float X,float Y,float Z)
{
    public Vector3 ToVector3() => new(X,Y,Z);
    public static float3 FromVector3(Vector3 value) => new(value.X,value.Y,value.Z);
    public static float3 operator +(float3 a,float3 b) => FromVector3(a.ToVector3()+b.ToVector3());
    public static float3 operator -(float3 a,float3 b) => FromVector3(a.ToVector3()-b.ToVector3());
    public static float3 operator *(float3 v,float scale) => FromVector3(v.ToVector3()*scale);
    public static float3 operator *(float scale,float3 v) => v*scale;
    public float Length() => ToVector3().Length();
    public static float Dot(float3 a,float3 b) => Vector3.Dot(a.ToVector3(),b.ToVector3());
    public static float3 Cross(float3 a,float3 b) => FromVector3(Vector3.Cross(a.ToVector3(),b.ToVector3()));
    public static float3 Transform(float3 v,float4x4 transform) =>
        FromVector3(Vector3.Transform(v.ToVector3(),transform.Matrix));
}

public readonly record struct float4x4(Matrix4x4 Matrix)
{
    public static float4x4 Identity => new(Matrix4x4.Identity);
    public static float4x4 CreateRotationX(float radians) => new(Matrix4x4.CreateRotationX(radians));
    public static float4x4 CreateRotationY(float radians) => new(Matrix4x4.CreateRotationY(radians));
    public static float4x4 CreateRotationZ(float radians) => new(Matrix4x4.CreateRotationZ(radians));
    public static float4x4 CreateTranslation(float x,float y,float z) => new(Matrix4x4.CreateTranslation(x,y,z));
    public static float4x4 CreateScale(float scale) => new(Matrix4x4.CreateScale(scale));
    public static float4x4 operator *(float4x4 a,float4x4 b) => new(a.Matrix*b.Matrix);
}
