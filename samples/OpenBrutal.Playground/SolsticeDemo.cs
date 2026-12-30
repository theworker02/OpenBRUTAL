using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Networking;
using OpenBrutal.Physics;
using OpenBrutal.Scripting;
using OpenBrutal.Vulkan;

internal static class SolsticeDemo
{
    public static async Task Run(string file, string output)
    {
        var script = BrutalScript.Parse(File.ReadAllText(file));
        if (!script.InputNames.SequenceEqual(new[]{"u","v"}))
            throw new ArgumentException("Expected inputs u, v.");
        const int count = 10;
        var world = new RigidWorld2D();
        for (int i=0; i<count; i++)
        {
            int row = i/2;
            var center = new Vector2((i%2==0 ? -1 : 1)*(3.5f-.18f*row),2-2.25f*row);
            world.AddBox(new(center),new(.72f,1.4f));
        }
        var (history,sent) = await LumenDemo.Simulate(tick =>
        {
            var poses = new Pose[count];
            for (int i=0; i<count; i++)
            {
                float angle = (float)script.Run(-1-i,tick/60d);
                world.ApplyAngularSpring(i,angle,1.6f,.68f,1f/60);
            }
            world.Step(1f/60,default);
            for (int i=0; i<count; i++)
                poses[i] = new(i,new(world[i].Position,world[i].Angle));
            return new((ulong)tick,poses);
        },true);

        const int width=1080, height=648;
        var eye = new Vector3(0,2.05f,9);
        var vp = SceneCamera.Perspective(eye,new(0,1.48f,0),.63f,(float)width/height);
        LitSphere[] orbs = [
            new(new(0,1.38f,0),1.24f,new(.95f,.82f,.62f),.09f,1),
            new(new(-1.53f,.43f,1.35f),.43f,new(.12f,.65f,.76f),.16f,.9f),
            new(new(1.49f,.29f,1.82f),.29f,new(1,.32f,.08f),.2f,.74f)];
        var lighting = new SceneLighting(eye,new(.025f,.034f,.07f),1.45f,
            [new(new(-3,5,-5),new(230,80,35),.55f),new(new(4,4,3),new(34,75,128),.4f)],orbs);
        var textures = new List<TextureData> { Panorama(script), TextureData.Solid(120,130,160),
            TextureData.Solid(42,60,98), TextureData.Solid(255,112,32) };
        var draws = new List<MeshDraw>
        {
            new(1,1,Matrix4x4.CreateScale(65)*Matrix4x4.CreateTranslation(eye)) { Sky=true },
            new(0,1,Matrix4x4.CreateScale(90,.1f,90)*Matrix4x4.CreateTranslation(0,-.05f,0))
                { Material=new(.11f,.88f) }
        };
        for (int i=0; i<count; i++)
        {
            if (!history.TrySamplePlanar(i,118,.5,out var pose)) throw new InvalidDataException("Missing pillar pose.");
            double mask = script.Run(-11,pose.Z);
            if (!(mask >= 0 && mask <= 7 && double.IsInteger(mask)))
                throw new ArgumentException("Expected meshMask flags.");
            float h = 4.6f-.66f*(i/2);
            var model = Matrix4x4.CreateRotationY(-pose.Z)*Matrix4x4.CreateTranslation(pose.X,h/2,pose.Y);
            draws.Add(new(0,2,Matrix4x4.CreateScale(.72f,h,1.4f)*model)
                { Material=new(.34f,.57f), Visibility=MeshVisibility.All, ReflectionColor=new(.008f,.023f,.06f) });
            draws.Add(new(0,3,Matrix4x4.CreateScale(.075f,h*.88f,.02f)*Matrix4x4.CreateTranslation(0,0,.7f)*model)
                { Material=new(.4f,0,5), Visibility=(MeshVisibility)(int)mask, ReflectionColor=new(5,2,.5f) });
        }
        for (int i=0; i<orbs.Length; i++)
        {
            var s = orbs[i];
            draws.Add(new(1,textures.Count,Matrix4x4.CreateScale(s.Radius)*Matrix4x4.CreateTranslation(s.Center))
                { Material=new(i==0 ? .09f : .18f,s.Metal,0,i+1) });
            textures.Add(TextureData.Solid((byte)(255*s.Color.X),(byte)(255*s.Color.Y),(byte)(255*s.Color.Z)));
        }
        var status = VulkanRuntime.SceneRenderer.TryCreate(width*2,height*2,
            [MeshData.Cube(),MeshData.Sphere(128,64)],textures,TextureFilter.Trilinear,out var renderer,out var error);
        if (status != VulkanSmokeStatus.Succeeded || renderer == null)
            throw new InvalidOperationException(error ?? "Vulkan renderer unavailable.");
        using (renderer)
        {
            var image = renderer.Render(new(vp,default,0,draws.ToArray()) { Lighting=lighting, EnvironmentTexture=0 });
            var linear = new TextureData(width*2,height*2,image.Rgba.Span).WithMipmaps().GetMipLevel(1);
            using var stream = File.Open(output,FileMode.CreateNew,FileAccess.Write);
            SceneAssetLoader.WritePng(stream,linear.ToSrgb());
            int triangles = 12*draws.Count(d => (d.Visibility & (MeshVisibility.Shadow|MeshVisibility.Reflection)) != 0);
            Console.WriteLine($"Solstice on {renderer.DeviceName}: 120 snapshots, {sent-120} retries, {triangles} ray triangles.");
        }
    }

    private static TextureData Panorama(BrutalScript script)
    {
        const int w=1536,h=w/2;
        var bytes = new byte[w*h*4];
        for (int y=0; y<h; y++)
        for (int x=0; x<w; x++)
        {
            double value = script.Run((x+.5)/w,(y+.5)/h);
            if (!(value >= 0 && value <= uint.MaxValue && double.IsInteger(value)))
                throw new ArgumentException("Expected packed RGBA.");
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4*(y*w+x)),(uint)value);
        }
        return new TextureData(w,h,bytes,true).WithMipmaps();
    }
}
