using System.Numerics;
using OpenBrutal.Graphics;

namespace OpenBrutal.Vulkan;

/// <summary>Linear material applied to the draw's sampled texture. Proxy is one-based, zero for none.</summary>
public readonly record struct SurfaceMaterial(float Roughness, float Metallic, float Emission = 0, int Proxy = 0);

/// <summary>Immutable lighting data copied into the selected frame slot. Mirrors mesh.frag's std430 layout.</summary>
public sealed class SceneLighting
{
    public const int MaxLights = 8, MaxProxies = 16;
    internal const int Words = 3 + 2 * MaxLights + 2 * MaxProxies;
    internal readonly Vector4[] Data = new Vector4[Words];
    internal readonly float[] Roughness = new float[MaxProxies];
    public int ProxyCount { get; }

    public SceneLighting(Vector3 eye, Vector3 ambient, float exposure,
        ReadOnlySpan<StudioLight> lights, ReadOnlySpan<LitSphere> proxies)
    {
        if (lights.Length > MaxLights || proxies.Length > MaxProxies)
            throw new ArgumentException("Expected at most eight lights and sixteen sphere proxies.");
        if (!Valid(eye) || !Positive(ambient) || !(exposure is > 0 and <= 64))
            throw new ArgumentException("Invalid camera, ambient light or exposure.");
        ProxyCount = proxies.Length;
        Data[0] = new(eye, exposure);
        Data[1] = new(ambient, lights.Length);
        Data[2] = new(ProxyCount, 0, 0, 0);
        for (int i = 0; i < lights.Length; i++)
        {
            var light = lights[i];
            if (!Valid(light.Position) || !Positive(light.Power) || !(light.Radius is >= 0 and <= 1000))
                throw new ArgumentException("Invalid point light.", nameof(lights));
            Data[3 + 2*i] = new(light.Position, light.Radius);
            Data[4 + 2*i] = new(light.Power, 0);
        }
        for (int i = 0; i < proxies.Length; i++)
        {
            var proxy = proxies[i];
            Roughness[i] = proxy.Roughness;
            if (!Valid(proxy.Center) || !(proxy.Radius is >= .001f and <= 1000) ||
                !Positive(proxy.Color) || !Positive(proxy.Emission) ||
                !(proxy.Metal is >= 0 and <= 1) || !(proxy.Roughness is >= 0 and <= 1))
                throw new ArgumentException("Invalid sphere proxy.", nameof(proxies));
            int index = 3 + 2 * MaxLights + 2*i;
            Data[index] = new(proxy.Center, proxy.Radius);
            Data[index+1] = new(proxy.Color + proxy.Emission, proxy.Emission == default ? -proxy.Metal*(1-proxy.Roughness) : 1);
        }
    }

    private static bool Valid(Vector3 v) => v.LengthSquared() <= 1e10f;
    private static bool Positive(Vector3 v) => Valid(v) && Vector3.Min(v,Vector3.Zero) == Vector3.Zero;

    internal Vector4 Pack(SurfaceMaterial? surface)
    {
        var m = surface ?? new SurfaceMaterial(.5f,0);
        if (!(m.Roughness is >= .04f and <= 1) || !(m.Metallic is >= 0 and <= 1) ||
            !(m.Emission is >= 0 and <= 1000) || m.Proxy < 0 || m.Proxy > ProxyCount)
            throw new ArgumentException("Invalid roughness, metallic fraction, emission or proxy.");
        return new(m.Roughness, m.Metallic, m.Emission, -1-m.Proxy);
    }
}
