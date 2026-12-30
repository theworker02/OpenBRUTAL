using System.Numerics;
using System.Runtime.InteropServices;

namespace OpenBrutal.Graphics;

/// <summary>Interleaved GPU vertex: position, unit normal (or normalized on upload), UV.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct MeshVertex(Vector3 Position, Vector3 Normal, Vector2 UV);

/// <summary>Immutable indexed triangle-list mesh. Indices are unsigned 32-bit, and all values are finite.</summary>
public sealed class MeshData
{
    private readonly MeshVertex[] vertices;
    private readonly uint[] indices;
    public ReadOnlySpan<MeshVertex> Vertices => vertices;
    public ReadOnlySpan<uint> Indices => indices;
    public MeshData(ReadOnlySpan<MeshVertex> vertices, ReadOnlySpan<uint> indices)
        : this(vertices, indices, false) { }

    internal MeshData(ReadOnlySpan<MeshVertex> vertices, ReadOnlySpan<uint> indices, bool preserveNormals)
    {
        if (vertices.IsEmpty || vertices.Length > 4_000_000) throw new ArgumentOutOfRangeException(nameof(vertices));
        if (indices.IsEmpty || indices.Length % 3 != 0 || indices.Length > 12_000_000) throw new ArgumentException("Expected a bounded triangle list.",nameof(indices));
        this.vertices=vertices.ToArray();this.indices=indices.ToArray();
        foreach(ref var v in this.vertices.AsSpan())
        {
            if(!Finite(v.Position)||!Finite(v.Normal)||!float.IsFinite(v.UV.X)||!float.IsFinite(v.UV.Y) || !float.IsFinite(v.Normal.LengthSquared()) || v.Normal.LengthSquared()<1e-12f)
                throw new ArgumentException("Invalid vertex position, normal or UV.",nameof(vertices));
            if (!preserveNormals) v=v with {Normal=Vector3.Normalize(v.Normal)};
            else if (MathF.Abs(v.Normal.LengthSquared()-1) > 1e-5f)
                throw new ArgumentException("Expected a unit normal.",nameof(vertices));
        }
        foreach(uint index in this.indices)if(index>=this.vertices.Length)throw new ArgumentException("Index outside vertex range.",nameof(indices));
    }
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    /// <summary>Unit radius UV sphere with a duplicated texture seam and nondegenerate polar triangles.</summary>
    /// <summary>Unit major radius around the Y axis with a separate UV seam on each circle.</summary>
    public static MeshData Torus(float tube = .08f, int segments = 64, int sides = 12)
    {
        if (!(tube > 0 && tube < 1)) throw new ArgumentOutOfRangeException(nameof(tube));
        if (segments is < 3 or > 512) throw new ArgumentOutOfRangeException(nameof(segments));
        if (sides is < 3 or > 256) throw new ArgumentOutOfRangeException(nameof(sides));
        var vertices = new MeshVertex[(segments+1)*(sides+1)];
        var indices = new uint[6*segments*sides];
        int cursor = 0;
        for (int i=0; i<=segments; i++)
        {
            float u = (float)i/segments;
            var (z,x) = MathF.SinCos(i == segments ? 0 : u*MathF.Tau);
            var radial = new Vector3(x,0,z);
            for (int j=0; j<=sides; j++)
            {
                float v = (float)j/sides;
                var (y,r) = MathF.SinCos(j == sides ? 0 : v*MathF.Tau);
                var normal = radial*r+Vector3.UnitY*y;
                uint a = (uint)(i*(sides+1)+j);
                vertices[a] = new(radial+normal*tube,normal,new(u,v));
                if (i == segments || j == sides) continue;
                uint b = a+(uint)sides+1;
                indices[cursor++]=a; indices[cursor++]=a+1; indices[cursor++]=b;
                indices[cursor++]=b; indices[cursor++]=a+1; indices[cursor++]=b+1;
            }
        }
        return new(vertices,indices);
    }

    public static MeshData Sphere(int segments = 48, int rings = 24)
    {
        if (segments is < 3 or > 512) throw new ArgumentOutOfRangeException(nameof(segments));
        if (rings is < 2 or > 256) throw new ArgumentOutOfRangeException(nameof(rings));
        var vertices = new MeshVertex[(segments+1)*(rings+1)];
        var indices = new uint[6*segments*(rings-1)];
        int cursor = 0;
        for (int row=0; row<=rings; row++)
        {
            float v = (float)row / rings;
            var (radius,y) = MathF.SinCos(v*MathF.PI);
            for (int col=0; col<=segments; col++)
            {
                float u = (float)col / segments;
                var (z,x) = MathF.SinCos(col == segments ? 0 : u*MathF.Tau);
                Vector3 point = row == 0 ? Vector3.UnitY : row == rings ? -Vector3.UnitY : new(radius*x,y,radius*z);
                uint a = (uint)(row*(segments+1)+col);
                vertices[a] = new(point,point,new(u,v));
                if (col == segments || row == rings) continue;
                uint b = a+(uint)segments+1;
                if (row > 0) { indices[cursor++]=a; indices[cursor++]=a+1; indices[cursor++]=b; }
                if (row < rings-1) { indices[cursor++]=a+1; indices[cursor++]=b+1; indices[cursor++]=b; }
            }
        }
        return new(vertices,indices);
    }

    /// <summary>Closed cylinder centered on the Y axis, unit height and diameter, with a UV seam.</summary>
    public static MeshData Cylinder(int segments = 32)
    {
        if (segments is < 3 or > 4096) throw new ArgumentOutOfRangeException(nameof(segments));
        var vertices = new MeshVertex[2 + 4 * (segments + 1)];
        var indices = new uint[12 * segments];
        vertices[0] = new(new(0,.5f,0), Vector3.UnitY, new(.5f));
        vertices[1] = new(new(0,-.5f,0), -Vector3.UnitY, new(.5f));
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            var (z, x) = MathF.SinCos(i == segments ? 0 : u * MathF.Tau);
            var radial = new Vector3(x, 0, z);
            var top = .5f * (radial + Vector3.UnitY);
            var bottom = .5f * (radial - Vector3.UnitY);
            var uv = new Vector2(top.X + .5f, top.Z + .5f);
            uint k = (uint)(2 + 4*i);
            vertices[k] = new(top, radial, new(u, 0));
            vertices[k+1] = new(bottom, radial, new(u, 1));
            vertices[k+2] = new(top, Vector3.UnitY, uv);
            vertices[k+3] = new(bottom, -Vector3.UnitY, uv);
            if (i == segments) break;
            ReadOnlySpan<uint> faces = [k+1,k,k+5, k+5,k,k+4, 0,k+6,k+2, 1,k+3,k+7];
            faces.CopyTo(indices.AsSpan(i*12));
        }
        return new(vertices, indices);
    }

    /// <summary>24 vertices (face normals and UV seams), 36 indices, unit side length.</summary>
    public static MeshData Cube()
    {
        var vertices=new List<MeshVertex>();var indices=new List<uint>();
        void Face(Vector3 n,Vector3 u,Vector3 v)
        {
            uint start=(uint)vertices.Count;Vector3 center=n*.5f;
            vertices.Add(new(center-u*.5f-v*.5f,n,new(0,0)));
            vertices.Add(new(center+u*.5f-v*.5f,n,new(1,0)));
            vertices.Add(new(center+u*.5f+v*.5f,n,new(1,1)));
            vertices.Add(new(center-u*.5f+v*.5f,n,new(0,1)));
            indices.AddRange([start,start+1,start+2,start,start+2,start+3]);
        }
        Face(Vector3.UnitZ,Vector3.UnitX,Vector3.UnitY);Face(-Vector3.UnitZ,-Vector3.UnitX,Vector3.UnitY);
        Face(Vector3.UnitX,-Vector3.UnitZ,Vector3.UnitY);Face(-Vector3.UnitX,Vector3.UnitZ,Vector3.UnitY);
        Face(Vector3.UnitY,Vector3.UnitX,-Vector3.UnitZ);Face(-Vector3.UnitY,Vector3.UnitX,Vector3.UnitZ);
        return new(CollectionsMarshal.AsSpan(vertices),CollectionsMarshal.AsSpan(indices));
    }
    public static MeshData Quad()=>new([
        new(new(-.5f,-.5f,0),Vector3.UnitZ,new(0,0)),new(new(.5f,-.5f,0),Vector3.UnitZ,new(1,0)),
        new(new(.5f,.5f,0),Vector3.UnitZ,new(1,1)),new(new(-.5f,.5f,0),Vector3.UnitZ,new(0,1))], [0,1,2,0,2,3]);
}

public sealed partial class TextureData
{
    private readonly byte[] pixels;
    public int Width {get;}
    public int Height {get;}
    public ReadOnlySpan<byte> Rgba=>pixels;
    public bool IsSrgb { get; }
    internal byte RenderingIntent { get; init; }
    public TextureData(int width,int height,ReadOnlySpan<byte> rgba) : this(width,height,rgba,false) { }
    public TextureData(int width,int height,ReadOnlySpan<byte> rgba,bool srgb)
    {
        IsSrgb = srgb;
        if(width is <1 or >4096||height is <1 or >4096)throw new ArgumentOutOfRangeException(nameof(width));
        if(rgba.Length!=checked(width*height*4))throw new ArgumentException("Expected tightly packed RGBA8.",nameof(rgba));
        Width=width;Height=height;pixels=rgba.ToArray();ByteLength=pixels.Length;
    }
    public static TextureData Solid(byte r,byte g,byte b,byte a=255)=>new(1,1,[r,g,b,a]);
    public static TextureData Checker(int size,int tileSize)
    {
        if(size is <1 or >4096||tileSize<=0)throw new ArgumentOutOfRangeException(nameof(size));
        byte[] rgba=new byte[size*size*4];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            int i=(y*size+x)*4;bool light=((x/tileSize+y/tileSize)&1)==0;
            rgba[i]=light?(byte)232:(byte)34;rgba[i+1]=light?(byte)169:(byte)88;rgba[i+2]=light?(byte)72:(byte)124;rgba[i+3]=255;
        }
        return new(size,size,rgba);
    }
}

/// <summary>System.Numerics row-vector convention; Vulkan clip-space depth 0..1 and flipped viewport Y.</summary>
public static class SceneCamera
{
    public static Matrix4x4 Perspective(Vector3 eye,Vector3 target,float fieldOfView,float aspect,float near=.1f,float far=100f)
    {
        if(!float.IsFinite(aspect)||aspect<=0||!float.IsFinite(fieldOfView)||fieldOfView<=0||fieldOfView>=MathF.PI||
            !float.IsFinite(near)||!float.IsFinite(far)||near<=0||far<=near)throw new ArgumentOutOfRangeException(nameof(aspect));
        Vector3 direction=target-eye;
        if(!float.IsFinite(direction.LengthSquared())||direction.LengthSquared()<1e-12f||Vector3.Cross(direction,Vector3.UnitY).LengthSquared()<1e-12f)
            throw new ArgumentException("Camera target or up direction is degenerate.");
        var projection=Matrix4x4.CreatePerspectiveFieldOfView(fieldOfView,aspect,near,far);projection.M22=-projection.M22;
        return Matrix4x4.CreateLookAt(eye,target,Vector3.UnitY)*projection;
    }
}
