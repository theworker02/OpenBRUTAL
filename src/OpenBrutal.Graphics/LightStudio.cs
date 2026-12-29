using System.Numerics;
using OpenBrutal.Shared;

namespace OpenBrutal.Graphics;

/// <summary>Linear RGB surface parameters. Emission is radiance, independent of the base color.</summary>
public readonly record struct LitSphere(Vector3 Center, float Radius, Vector3 Color,
    float Roughness = .3f, float Metal = 0, Vector3 Emission = default);
public readonly record struct StudioLight(Vector3 Position, Vector3 Power, float Radius = 0);

/// <summary>Deterministic CPU reference renderer for spheres above a reflective floor at Y=0.</summary>
public sealed class LightStudio
{
    private readonly LitSphere[] _objects;
    private readonly StudioLight[] _lights;
    public LightStudio(ReadOnlySpan<LitSphere> spheres, ReadOnlySpan<StudioLight> lights)
    {
        if (spheres.Length > 64 || lights.Length > 16) throw new ArgumentException("Scene exceeds 64 spheres or 16 lights.");
        _objects = spheres.ToArray();
        _lights = lights.ToArray();
        foreach (var s in _objects)
            if (!Valid(s.Center) || !(s.Radius is >= .001f and <= 1000) || !Positive(s.Color) ||
                Vector3.Max(s.Color, Vector3.One) != Vector3.One || !Positive(s.Emission) ||
                !(s.Roughness is >= .04f and <= 1) || !(s.Metal is >= 0 and <= 1))
                throw new ArgumentException("Invalid sphere or material.", nameof(spheres));
        foreach (var l in _lights)
            if (!Valid(l.Position) || !Positive(l.Power) || !(l.Radius is >= 0 and <= 1000))
                throw new ArgumentException("Invalid light.", nameof(lights));
    }

    /// <summary>Read sRGB channels of a packed 0xRRGGBBAA script color. Alpha does not affect radiance.</summary>
    public static Vector3 LinearRgb(uint color) => new(
        (float)Srgb.Decode((byte)(color >> 24)),
        (float)Srgb.Decode((byte)((color >> 16) & 255)),
        (float)Srgb.Decode((byte)((color >> 8) & 255)));

    private static bool Valid(Vector3 v) => v.LengthSquared() <= 1e10f;
    private static bool Positive(Vector3 v) => Valid(v) && Vector3.Min(v, Vector3.Zero) == Vector3.Zero;

    public TextureData Render(int width, int height, Vector3 eye, Vector3 target, float verticalFov,
        int workers = 1, float exposure = 1, float bloom = .2f, CancellationToken token = default)
    {
        if (width is < 1 or > 4096 || height is < 1 or > 4096 || width*height > 4194304)
            throw new ArgumentException("Expected at most four megapixels.");
        if (workers is < 1 or > 128) throw new ArgumentOutOfRangeException(nameof(workers));
        if (!(exposure is > 0 and <= 64) || !(bloom is >= 0 and <= 4))
            throw new ArgumentException("Invalid exposure or bloom.");
        var forward = target - eye;
        var right = Vector3.Cross(forward, Vector3.UnitY);
        if (!Valid(eye) || !Valid(target) || eye.Y <= 0 || right.LengthSquared() < 1e-8f ||
            !(verticalFov > 0 && verticalFov < MathF.PI)) throw new ArgumentException("Invalid camera.");
        token.ThrowIfCancellationRequested();
        forward = Vector3.Normalize(forward);
        right = Vector3.Normalize(right);
        var up = Vector3.Cross(right, forward);
        float pitch = 2 * MathF.Tan(verticalFov / 2) / height;
        var hdr = new Vector3[width*height];
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = token };
        Parallel.For(0, height, options, y =>
        {
            for (int x = 0; x < width; x++)
            {
                var sum = Vector3.Zero;
                for (int i = 0; i < 4; i++)
                {
                    float u = (x + .25f + (i & 1)*.5f - width*.5f) * pitch;
                    float v = (height*.5f - y - .25f - (i >> 1)*.5f) * pitch;
                    sum += Trace(eye, Vector3.Normalize(forward + right*u + up*v), true);
                }
                hdr[y*width+x] = sum * (.25f * exposure);
            }
        });
        if (bloom > 0) Glow(hdr, width, height, bloom, options);
        var rgba = new byte[hdr.Length*4];
        Parallel.For(0, height, options, y =>
        {
            for (int i = y*width; i < (y+1)*width; i++)
            {
                Vector3 c = hdr[i];
                rgba[4*i] = Map(c.X);
                rgba[4*i+1] = Map(c.Y);
                rgba[4*i+2] = Map(c.Z);
                rgba[4*i+3] = 255;
            }
        });
        return new TextureData(width, height, rgba, true);
    }

    private static byte Map(float x) => Srgb.Encode(x / (1 + x));

    private static float Intersect(Vector3 origin, Vector3 ray, LitSphere s)
    {
        Vector3 delta = s.Center - origin;
        float t = Vector3.Dot(delta, ray);
        float disc = s.Radius*s.Radius - (delta - t*ray).LengthSquared();
        if (disc <= 0) return float.PositiveInfinity;
        float root = MathF.Sqrt(disc);
        return t-root > .0001f ? t-root : t+root > .0001f ? t+root : float.PositiveInfinity;
    }

    // Approximate a spherical light and blocker as projected disks. Integrate
    // their overlap instead of quantizing a penumbra into a few shadow rays.
    private float Visibility(Vector3 p, StudioLight light, int owner)
    {
        var delta = light.Position - p;
        float length = delta.Length();
        var ray = delta / length;
        float visible = 1;
        for (int k = 0; k < _objects.Length; k++)
        {
            if (k == owner) continue;
            var sphere = _objects[k];
            float r = sphere.Radius;
            if (sphere.Emission != default && Vector3.DistanceSquared(sphere.Center, light.Position) <= r*r)
                continue;
            var offset = sphere.Center - p;
            float depth = Vector3.Dot(offset, ray);
            if (depth <= 0 || depth >= length) continue;
            float a = light.Radius * (depth / length);
            float d = (offset - ray*depth).Length();
            if (d >= r+a) continue;
            if (a <= .00001f || d+a <= r) return 0;
            if (d+r <= a) { visible *= 1 - r*r/(a*a); continue; }
            float x = (d*d+a*a-r*r)/(2*d);
            float y = MathF.Sqrt(Math.Max(0,a*a-x*x));
            float overlap = a*a*MathF.Acos(Math.Clamp(x/a,-1,1))
                + r*r*MathF.Acos(Math.Clamp((d-x)/r,-1,1)) - d*y;
            visible *= 1 - Math.Clamp(overlap/(MathF.PI*a*a),0,1);
        }
        return visible;
    }

    private Vector3 Trace(Vector3 origin, Vector3 ray, bool reflect)
    {
        float distance = ray.Y < 0 ? -origin.Y / ray.Y : float.PositiveInfinity;
        int id = -1;
        for (int i = 0; i < _objects.Length; i++)
        {
            float t = Intersect(origin, ray, _objects[i]);
            if (t < distance) { distance = t; id = i; }
        }
        var sky = new Vector3(.014f,.025f,.055f);
        if (distance > 5000) return sky;
        var p = origin + distance*ray;
        var n = Vector3.UnitY;
        var albedo = new Vector3(.085f,.115f,.16f);
        float rough = .32f, metal = .32f;
        Vector3 emission = default;
        if (id >= 0)
        {
            var s = _objects[id];
            n = Vector3.Normalize(p - s.Center);
            albedo = s.Color;
            rough = s.Roughness;
            metal = s.Metal;
            emission = s.Emission;
        }
        else
        {
            float seam = Math.Min(Math.Abs(p.X - MathF.Round(p.X)), Math.Abs(p.Z - MathF.Round(p.Z)));
            if (seam < .007f) albedo *= .35f;
        }
        var f0 = Vector3.Lerp(new Vector3(.04f), albedo, metal);
        float nv = Math.Max(.001f, -Vector3.Dot(n, ray));
        var result = emission + albedo * (.025f + .08f * Math.Max(0,n.Y));
        float a2 = rough*rough*rough*rough;
        foreach (var light in _lights)
        {
            var delta = light.Position - p;
            float d2 = delta.LengthSquared();
            if (d2 < 1e-8f) continue;
            var l = delta / MathF.Sqrt(d2);
            float nl = Vector3.Dot(n,l);
            if (nl <= 0) continue;
            var h = Vector3.Normalize(l-ray);
            float nh = Math.Clamp(Vector3.Dot(n,h),0,1);
            float spread = Math.Min(1, a2 + light.Radius*light.Radius/(4*d2));
            float denom = nh*nh*(spread-1)+1;
            float distribution = spread / (MathF.PI*denom*denom);
            float geometry = Mask(nv,a2)*Mask(nl,a2);
            var f = Fresnel(f0, Vector3.Dot(l,h));
            var diffuse = (Vector3.One-f)*albedo*((1-metal)/MathF.PI);
            var specular = f * (distribution*geometry/(4*nv*nl));
            float attenuation = nl / Math.Max(.01f, d2 + light.Radius*light.Radius);
            result += (diffuse+specular)*light.Power*(attenuation*Visibility(p,light,id));
        }
        if (reflect)
        {
            var bounce = Trace(p+n*.001f,Vector3.Reflect(ray,n),false);
            result += Fresnel(f0,nv)*bounce*(1-rough);
        }
        return Vector3.Lerp(result,sky,1-MathF.Exp(-.03f*Math.Max(0,distance-18)));
    }

    private static float Mask(float cosine, float a2) =>
        2*cosine/(cosine + MathF.Sqrt(a2+(1-a2)*cosine*cosine));

    private static Vector3 Fresnel(Vector3 f0, float cosine) =>
        Vector3.Lerp(f0,Vector3.One,MathF.Pow(1-Math.Clamp(cosine,0,1),5));

    private static void Glow(Vector3[] image, int width, int height, float strength, ParallelOptions options)
    {
        var temp = new Vector3[image.Length];
        int radius = Math.Clamp(width/40, 2, 48);
        float[] kernel = new float[radius+1];
        for (int i=0;i<=radius;i++) kernel[i] = MathF.Exp(-4f*i*i/(radius*radius));
        float norm = 2*kernel.Sum()-1;
        for (int i=0;i<=radius;i++) kernel[i] /= norm;
        Parallel.For(0,height,options,y =>
        {
            for (int x=0;x<width;x++)
            {
                Vector3 sum = default;
                for (int j=-radius;j<=radius;j++)
                {
                    var bright = image[y*width+Math.Clamp(x+j,0,width-1)]-Vector3.One;
                    sum += kernel[Math.Abs(j)]*Vector3.Max(bright,Vector3.Zero);
                }
                temp[y*width+x] = sum;
            }
        });
        Parallel.For(0,height,options,y =>
        {
            for (int x=0;x<width;x++)
            {
                Vector3 sum = default;
                for (int j=-radius;j<=radius;j++)
                    sum += kernel[Math.Abs(j)]*temp[Math.Clamp(y+j,0,height-1)*width+x];
                image[y*width+x] += strength*sum;
            }
        });
    }
}
