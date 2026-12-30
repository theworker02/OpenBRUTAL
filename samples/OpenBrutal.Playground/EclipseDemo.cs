using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Networking;
using OpenBrutal.Physics;
using OpenBrutal.Scripting;
using OpenBrutal.Vulkan;

internal static class EclipseDemo
{
    public static async Task Run(string file, string output, ulong sampleTick)
    {
        var script = BrutalScript.Parse(File.ReadAllText(file));
        if (!script.InputNames.SequenceEqual(new[]{"u","v"}))
            throw new ArgumentException("Expected inputs u, v.");
        var world = new RigidWorld2D();
        // Separate shafts drive three gimbals and a moving lamp.
        for (int i=0; i<4; i++) world.AddCircle(new(new(3*i,0)),1);
        var (history,sent) = await ScenePlayback.Simulate(tick =>
        {
            for (int i=0; i<4; i++)
                world.ApplyMotor(i,(float)script.Run(-1-i,tick/60d),1.8f,1f/60);
            world.Step(1f/60,default);
            var poses = new Pose[4];
            for (int i=0; i<4; i++)
                poses[i] = new(i,new(world[i].Position,world[i].Angle));
            return new((ulong)tick,poses);
        },true);

        const int width=1080, height=648;
        var eye = new Vector3(0,3.1f,8.5f);
        var center = new Vector3(0,1.86f,0);
        var vp = SceneCamera.Perspective(eye,new(0,1.55f,0),.64f,(float)width/height);
        var orb = new LitSphere(center,.83f,new(.72f,.87f,1),.08f,.97f);
        MeshData[] meshes = [MeshData.Cube(),MeshData.Sphere(96,48),MeshData.Torus(.05f)];
        TextureData[] textures = [ScenePlayback.Panorama(script),TextureData.Solid(92,110,140),
            TextureData.Solid(220,110,40),TextureData.Solid(180,220,255),TextureData.Solid(18,34,65)];
        var status = VulkanRuntime.SceneRenderer.TryCreate(width*2,height*2,meshes,textures,TextureFilter.Trilinear,
            out var renderer,out var error);
        if (status != VulkanSmokeStatus.Succeeded || renderer == null)
            throw new InvalidOperationException(error ?? "Vulkan renderer unavailable.");
        using (renderer)
        {
            var draws = new List<MeshDraw>
            {
                new(1,1,Matrix4x4.CreateScale(65)*Matrix4x4.CreateTranslation(eye)) { Sky=true },
                new(0,1,Matrix4x4.CreateScale(90,.1f,90)*Matrix4x4.CreateTranslation(0,-.05f,0))
                    { Material=new(.14f,.76f), Visibility=MeshVisibility.Camera|MeshVisibility.Reflection,
                      ReflectionColor=new(.06f,.09f,.16f) },
                new(1,3,Matrix4x4.CreateScale(orb.Radius)*Matrix4x4.CreateTranslation(center))
                    { Material=new(orb.Roughness,orb.Metal,0,1) }
            };
            for (int i=0; i<40; i++)
            {
                float x = (i%2==0 ? -1 : 1)*(2.1f+.26f*(i/2));
                float h = 1.6f+1.1f*MathF.Sin(1.15f*Math.Abs(x))+.15f*Math.Abs(x);
                var model = Matrix4x4.CreateScale(.17f,h,.35f)*Matrix4x4.CreateTranslation(x,h/2,-4+.055f*x*x);
                draws.Add(new(0,4,model){ Material=new(.32f,.54f), Visibility=MeshVisibility.All,
                    ReflectionColor=new(.01f,.03f,.09f) });
            }
            float Angle(int i) => history.TrySamplePlanar(i,sampleTick,.5,out var pose)
                ? pose.Z : throw new InvalidDataException("Missing motor pose.");
            for (int i=0; i<3; i++)
            {
                var model = Matrix4x4.CreateScale(1.08f+.28f*i)*Matrix4x4.CreateRotationX(.55f+.38f*i)
                    *Matrix4x4.CreateRotationY(Angle(i))*Matrix4x4.CreateTranslation(center);
                bool gold = i!=1;
                draws.Add(new(2,gold ? 2 : 3,model) { Material=new(.14f,.86f,gold ? .15f : .03f),
                    Visibility=MeshVisibility.All, ReflectionColor=gold ? new(1,.36f,.06f) : new(.22f,.68f,1) });
            }
            var key = new Vector3(4*MathF.Cos(Angle(3)),5,4*MathF.Sin(Angle(3)));
            var lighting = new SceneLighting(eye,new(.016f,.028f,.055f),1.6f,
                [new(key,new(280,130,45),.65f),new(new(4,3,-2),new(20,95,200),.28f)],[orb]);
            var frame = new SceneFrame(vp,default,0,draws.ToArray()) { Lighting=lighting, EnvironmentTexture=0,
                ReflectionBounces=3, ShadowSamples=8 };
            var image = renderer.Render(frame);
            using var stream = File.Open(output,FileMode.CreateNew,FileAccess.Write);
            var linear = new TextureData(width*2,height*2,image.Rgba.Span).WithMipmaps().GetMipLevel(1);
            SceneAssetLoader.WritePng(stream,linear.ToSrgb());
            int count = draws.Where(d => (d.Visibility & (MeshVisibility.Shadow|MeshVisibility.Reflection)) != 0)
                .Sum(d => meshes[d.Mesh].Indices.Length/3);
            Console.WriteLine($"Eclipse on {renderer.DeviceName}: {history.Count} snapshots, {sent-history.Count} retries, {count} ray triangles.");
        }
    }
}
