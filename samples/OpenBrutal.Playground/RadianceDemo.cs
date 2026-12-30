using System.Diagnostics;
using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Networking;
using OpenBrutal.Physics;
using OpenBrutal.Scripting;
using OpenBrutal.Vulkan;

internal static class RadianceDemo
{
    // Two repeating tiles per axis. Alpha stores linear roughness.
    private static TextureData Inlay(Func<int,int,double> sample, bool band)
    {
        const int side=256;
        byte[] pixels=new byte[side*side*4];
        for (int y=0;y<side;y++)
        for (int x=0;x<side;x++)
        {
            int i=4*(y*side+x), index=y*side+x;
            double edge=sample(13,index);
            bool alternate=sample(12,index)>0;
            bool line=band ? x%128<14 : edge is >.026 and <.044;
            byte value=line ? (byte)250 : !band && edge<.012 ? (byte)12 :
                band ? (byte)85 : alternate ? (byte)142 : (byte)94;
            pixels[i]=value;
            pixels[i+1]=line ? (byte)185 : value;
            pixels[i+2]=line ? (byte)92 : value;
            pixels[i+3]=line ? (byte)36 : band ? (byte)65 : alternate ? (byte)94 : (byte)46;
        }
        return new TextureData(side,side,pixels).WithMipmaps();
    }

    private static TextureData Bevels()
    {
        const int side=256;
        var pixels=new byte[side*side*4];
        static float Slope(int x) => (x%128) switch { 0 or 1 => -.45f, 126 or 127 => .45f, _ => 0 };
        for (int y=0;y<side;y++)
        for (int x=0;x<side;x++)
        {
            var n=Vector3.Normalize(new(Slope(x),Slope(y),1));
            int i=4*(x+y*side);
            pixels[i]=(byte)MathF.Round((1+n.X)*127.5f);
            pixels[i+1]=(byte)MathF.Round((1+n.Y)*127.5f);
            pixels[i+2]=(byte)MathF.Round((1+n.Z)*127.5f);
            pixels[i+3]=255;
        }
        return new TextureData(side,side,pixels).WithMipmaps();
    }

    public static void Run(string file, string output, int frameLimit, bool photon=false, RayBackend backend=RayBackend.Portable, bool afterglow=false)
    {
        string source=File.ReadAllText(file);
        var script = BrutalScript.Parse(source);
        bool optics=afterglow && AfterglowContract.HasOptics(source);
        if (!script.InputNames.SequenceEqual(new[]{"channel","time"}))
            throw new ArgumentException("Expected inputs channel, time.");
        string title=afterglow ? "Afterglow" : photon ? "Photon" : "Radiance";
        var world = new RigidWorld2D();
        world.AddCircle(new(new(-2.65f,0)),.42f);
        world.AddCircle(new(new(2.65f,0)),.42f);
        world.AddCircle(new(new(0,0)),1.18f);
        Snapshot Step(int tick)
        {
            const float dt = 1f/60;
            for (int i=0; i<2; i++)
            {
                if (photon && !afterglow)
                {
                    world.ApplyDrag(i,.52f,.8f,dt);
                    world.ApplySpring(i,new(i==0 ? -2.45f : 2.45f,0),.46f,.42f,dt);
                }
                if (afterglow)
                    world.ApplyTrackingDrive(i,new(i==0 ? -2.45f : 2.45f,0),
                        new((float)script.Run(i,tick*dt),(float)script.Run(8+i,tick*dt)),.65f,2.6f,dt);
                else world.ApplyThruster(i,new((float)script.Run(i,tick*dt),0),new(0,.14f),dt);
            }
            if (optics) world.ApplyAngleDrive(2,(float)script.Run(2,tick*dt),.18f,3,5,dt);
            else world.ApplyMotor(2,(float)script.Run(2,tick*dt),2,dt);
            world.Step(dt,default);
            var poses = new Pose[3];
            for (int i=0; i<3; i++) poses[i] = new(i,new(world[i].Position,world[i].Angle));
            return new((ulong)tick,poses);
        }

        bool live = output == "--live", bench = output == "--bench";
        var (history,sent) = photon && live ? (new SnapshotTimeline(),0)
            : ScenePlayback.Simulate(Step,true).GetAwaiter().GetResult();
        double depth = photon ? script.Run(4,0) : 1;
        if (!(depth >= 1 && depth <= 8 && double.IsInteger(depth)))
            throw new ArgumentException("Photon channel 4 must be a path depth from 1 to 8.");
        int Setting(int channel,int limit)
        {
            double value=script.Run(channel,0);
            if (!double.IsInteger(value) || value<0 || value>limit)
                throw new ArgumentException($"Invalid Afterglow setting on channel {channel}.");
            return (int)value;
        }
        CameraPathOptions? camera=afterglow ? new(Setting(5,16),Setting(6,256),Setting(7,3)) : null;
        int width = live || bench ? 640 : afterglow ? 960 : 1920, height = width*9/16;
        using var window = live ? GlfwWindow.TryCreate(1280,720,"OpenBRUTAL | "+title,out var why)
            ?? throw new InvalidOperationException(why) : null;
        MeshData[] meshes = [MeshData.Cube(),MeshData.Sphere(80,40),afterglow ? MeshData.Torus(.053f,128,32) : MeshData.Torus(.064f,96,12)];
        Vector3[] palette = [new(.34f,.38f,.45f),new(.95f,.16f,.035f),new(.025f,.63f,1),
            new(.78f,.81f,.88f),new(.055f,.066f,.11f),new(.006f,.009f,.018f)];
        if (photon)
        {
            palette[1]=new(1,.32f,.045f);
            palette[2]=new(.32f,.09f,1);
            palette[4]=new(.018f,.012f,.04f);
        }
        if (afterglow)
        {
            palette[0]=new(.22f,.28f,.38f);
            palette[1]=new(1,.22f,.065f);
            palette[2]=new(.035f,.72f,.84f);
        }
        var textures = palette.Select(c => TextureData.Solid((byte)(255*c.X),(byte)(255*c.Y),(byte)(255*c.Z))).ToArray();
        float coat=afterglow ? (float)script.Run(11,0) : 0;
        if (afterglow)
        {
            double Sample(int channel,int index) => script.Run(channel,index);
            textures[0]=Inlay(Sample,false);
            textures[3]=Inlay(Sample,true);
        }
        if (optics)
        {
            textures=[..textures,Bevels(),TextureData.Solid(224,251,255)];
            // Each pin light has its own map, including indices above the old sampler limit.
            textures=[..textures,..Enumerable.Range(0,16).Select(i=>
                TextureData.Solid(255,(byte)(165+6*i),(byte)(255-4*i)))];
        }
        var status = VulkanRuntime.SceneRenderer.TryCreate(width,height,meshes,textures,TextureFilter.Trilinear,
            out var renderer,out var error,window:window,backend:backend);
        if (status!=VulkanSmokeStatus.Succeeded || renderer==null)
            throw new InvalidOperationException(error ?? "Vulkan unavailable.");
        using (renderer)
        {
            if (photon) Console.WriteLine(renderer.HardwareQueries ? "Vulkan KHR ray queries" : "Portable Vulkan BVH");
            var eye = new Vector3(0,2.6f,8);
            var vp = SceneCamera.Perspective(eye,new(0,1.35f,0),.6f,16f/9);
            var draws = new List<MeshDraw>();
            void Box(int color, Vector3 size, Vector3 position, float emission=0)
            {
                var model = Matrix4x4.CreateScale(size)*Matrix4x4.CreateTranslation(position);
                draws.Add(new(0,color,model) { Material=new(.21f,color==0 ? .57f : .08f,emission),
                    Visibility=MeshVisibility.All, ReflectionColor=palette[color],
                    PathMaterial=afterglow && color==0 ? new(new(6,7),coat,true,1,
                        optics ? 6 : null,optics ? (float)script.Run(16,0) : 0) : null });
            }
            Box(0,new(18,.1f,20),new(0,-.05f,0));
            Box(4,new(18,12,.2f),new(0,4,-4));
            for (int side=-1; side<=1; side+=2)
            {
                int color = side<0 ? 1 : 2;
                Box(color,new(.15f,7,10),new(side*4.55f,3,-1));
                for (int i=0; i<6; i++)
                {
                    float h = 1.1f+i*.72f;
                    Box(color,new(.105f,h,.1f),new(side*(2.2f+i*.39f),h/2,-3.82f),3);
                }
            }
            if (afterglow)
            {
                for (int i=0;i<16;i++)
                {
                    float y=(float)script.Run(20+i,0);
                    Box(i%2+1,new(.058f,.058f,.058f),new((i-7.5f)*.44f,y,-3.7f),6);
                    if (optics) draws[^1]=draws[^1] with {Texture=8+i,PathMaterial=new(Vector2.One)};
                }
                for (int i=0;i<2;i++)
                {
                    var m=Matrix4x4.CreateScale(1.84f+.36f*i)*Matrix4x4.CreateRotationX(.42f+.24f*i)
                        *Matrix4x4.CreateRotationZ(i==0 ? .4f : -.48f)*Matrix4x4.CreateTranslation(0,1.6f,-.12f);
                    draws.Add(new(2,i+1,m){Material=new(.18f,.36f,.85f),Visibility=MeshVisibility.All,ReflectionColor=palette[i+1]});
                }
            }
            else if (photon)
            {
                for (int i=0;i<3;i++)
                {
                    float radius=1.8f+.38f*i;
                    var transform=Matrix4x4.CreateScale(radius,radius*.28f,radius)*
                        Matrix4x4.CreateRotationX(MathF.PI/2)*Matrix4x4.CreateTranslation(0,1.65f,-3.6f+i*.1f);
                    draws.Add(new(2,i%2+1,transform) { Material=new(.3f,.1f,1.8f),
                        Visibility=MeshVisibility.All, ReflectionColor=palette[i%2+1] });
                }
            }
            int ring = draws.Count;
            for (int i=0; i<4; i++) draws.Add(default);
            var instances = draws.ToArray();
            var center = new Vector3(0,1.55f,0);
            var group=new Vector3[3];
            var glass=optics ? new PathSurface(Vector2.One,Transmission:(float)script.Run(15,0),
                Ior:(float)script.Run(14,0)) : null;
            double lead = 0;
            SceneFrame Frame(double tick)
            {
                if (afterglow)
                {
                    eye.X=(float)script.Run(10,tick/60);
                    vp=SceneCamera.Perspective(eye,new(0,1.35f,0),.6f,16f/9);
                }
                var whole = (ulong)tick;
                if (afterglow && live && !history.TryPlayPlanarGroup([0,1,2],group,whole,tick-whole,2) &&
                    !history.TryPlayPlanarGroup([0,1,2],group,whole,tick-whole,0,0))
                    throw new InvalidDataException("Missing a complete pose group.");
                Vector3 PoseAt(int id)
                {
                    if (photon && live)
                    {
                        if (afterglow) return group[id];
                        if (history.TryPredictPlanar(id,lead,out var predicted) ||
                            history.TryPredictPlanar(id,0,out predicted)) return predicted;
                    }
                    else if (history.TrySampleSmoothPlanar(id,whole,tick-whole,out var p)) return p;
                    throw new InvalidDataException("Missing playback sample.");
                }
                var rotation = Matrix4x4.CreateRotationX(1.28f)*Matrix4x4.CreateRotationY(.62f*MathF.Sin(PoseAt(2).Z));
                instances[ring] = new(2,3,Matrix4x4.CreateScale(1.36f)*rotation*Matrix4x4.CreateTranslation(center))
                    { Material=new(.12f,.9f), Visibility=MeshVisibility.All, ReflectionColor=palette[3],
                          PathMaterial=afterglow ? new(new(12,1),coat,true) : null };
                var spheres = new LitSphere[3];
                var lights = new StudioLight[3];
                for (int i=0; i<2; i++)
                {
                    var p = PoseAt(i);
                    var at = new Vector3(p.X,.56f+.18f*MathF.Sin(p.Z*4),1.1f+p.Y);
                    spheres[i] = new(at,.41f,palette[i+1],.22f,.38f);
                    lights[i] = new(new(i==0 ? -3.5f : 3.5f,2.35f+p.Y,1),palette[i+1]*48,.44f);
                }
                lights[2] = new(new(0,5,-1.7f),new(65,70,90),.6f);
                spheres[2] = new(center,.87f,palette[3],.07f,.94f);
                for (int i=0; i<3; i++)
                {
                    var s = spheres[i];
                    instances[ring+1+i] = new(1,i+1,Matrix4x4.CreateScale(s.Radius)*Matrix4x4.CreateTranslation(s.Center))
                        { Material=new(s.Roughness,s.Metal,0,i+1) };
                }
                if (optics)
                    instances[ring+3]=new(1,7,Matrix4x4.CreateScale(.87f)*Matrix4x4.CreateTranslation(center))
                    {
                        Material=new(.05f,0), PathMaterial=glass,
                        Visibility=MeshVisibility.Camera|MeshVisibility.Reflection
                    };
                return new(vp,default,0,instances) { Lighting=new SceneLighting(eye,new(.018f),1.25f,lights,spheres.AsSpan(0,optics ? 2 : 3)),
                    CameraPaths=camera, EnvironmentTexture=5, PathDepth=(int)depth, ReflectionBounces=3, ShadowSamples=live || bench ? 1 : 6,
                    IndirectSamples=live || bench ? 2 : 16, IndirectStrength=(float)script.Run(3,tick/60) };
            }
            if (live)
            {
                using var stream = photon ? new LivePoses(history,Step) : null;
                var clock = Stopwatch.StartNew();
                int presented = 0;
                while ((frameLimit == 0 || presented < frameLimit) && !window!.ShouldClose && !window.IsKeyDown(256))
                {
                    window.PollEvents();
                    double tick = stream?.Advance(clock.Elapsed.TotalSeconds) ??
                        118-Math.Abs(clock.Elapsed.TotalSeconds*60%236-118);
                    lead = stream?.Lead ?? 0;
                    var result = renderer.PresentFrame(Frame(tick));
                    if (result.Status is VulkanPresentStatus.Failed or VulkanPresentStatus.Unavailable)
                        throw new InvalidOperationException(result.Error);
                    if (result.Status == VulkanPresentStatus.Presented) presented++;
                    if (result.Status == VulkanPresentStatus.RecreateRequired) Thread.Sleep(16);
                }
                Console.WriteLine($"Presented {presented} frames.");
                stream?.Drain();
                if (stream != null) Console.WriteLine($"Received {stream.Received} of {stream.Sent} live UDP updates.");
            }
            else if (bench)
            {
                byte[] rgba = new byte[width*height*4];
                renderer.CollectInto(renderer.SubmitFrame(Frame(0)),rgba);
                var clock = Stopwatch.StartNew();
                for (int i=0; i<60; i++)
                    renderer.CollectInto(renderer.SubmitFrame(Frame(2*i+.5)),rgba);
                clock.Stop();
                Console.WriteLine($"640x360, 60 frames, {60000/clock.Elapsed.TotalMilliseconds:F1} fps including readback, " +
                    (renderer.HardwareQueries ? $"{renderer.BottomLevelBuilds} mesh builds, {renderer.TopLevelBuilds} instance builds." :
                    $"{renderer.TreeBuilds} BVH build(s), {renderer.TreeRefits} refits."));
            }
            else
            {
                var shot=Frame(85.5);
                var image = camera==null ? renderer.Render(shot) :
                    renderer.RenderAccumulated(shot,Math.Min(camera.HistoryFrames,32));
                var linear = new TextureData(width,height,image.Rgba.Span);
                if (!afterglow) linear=linear.WithMipmaps().GetMipLevel(1);
                using var stream = File.Open(output,FileMode.CreateNew,FileAccess.Write);
                SceneAssetLoader.WritePng(stream,linear.ToSrgb());
            }
            if (afterglow) Console.WriteLine($"Camera paths: {renderer.CameraFrames} frames.");
            if (photon && live) Console.WriteLine($"{title} on {renderer.DeviceName}.");
            else Console.WriteLine($"{title} on {renderer.DeviceName}: {history.Count} snapshots, {sent-history.Count} retries.");
        }
    }
}
