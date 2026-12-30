using System.Numerics;
using System.Runtime.InteropServices;
using OpenBrutal.Core;
using OpenBrutal.Memory;
using OpenBrutal.Collections;
using OpenBrutal.Interop;
using OpenBrutal.Mathematics;
using OpenBrutal.Concurrency;
using OpenBrutal.ECS;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan;
using OpenBrutal.Scripting;
using OpenBrutal.Text;
using OpenBrutal.Platform;
using OpenBrutal.Audio;
using OpenBrutal.Diagnostics;
using OpenBrutal.Networking;
using OpenBrutal.Physics;

var tests = new (string Name, Func<Task> Run)[]
{
    ("KTX 1 RGBA8 loading", Sync(KtxTests.Run)),
    ("script optics, gloss and cosine oscillation have defined limits", Sync(()=>{
        Near(.04f,(float)BrutalScript.Parse("return reflectance(1.5);").Run());
        Eq(1d,BrutalScript.Parse("return iorFresnel(0,1.5);").Run());
        Near(.04f,(float)BrutalScript.Parse("return iorFresnel(1,1.5);").Run());
        Eq(.04d,BrutalScript.Parse("return roughness(1);").Run());
        Eq(1d,BrutalScript.Parse("return roughness(0);").Run());
        Eq(7d,BrutalScript.Parse("return oscillate(2,7,-1,2);").Run());
        Eq(2d,BrutalScript.Parse("return oscillate(2,7,4,2);").Run());
        foreach(var expr in new[]{"roughness(2)","reflectance(0)","iorFresnel(-1,1)","oscillate(0,1,2,0)"})
            Throws<ArgumentException>(()=>BrutalScript.Parse("return "+expr+";").Run());
    })),
    ("implicit spring control converges and resists stiff timesteps", Sync(()=>{
        var w=new RigidWorld2D();
        int id=w.AddCircle(new(default),.4f);
        var target=new Vector2(2,1);
        for(int i=0;i<120;i++)
        {
            w.ApplySpring(id,target,2,1,1f/60);
            w.Step(1f/60,default);
            True(w[id].Position.X<=2.00001f);
        }
        Near(0,Vector2.Distance(target,w[id].Position));
        w.ApplySpring(id,default,10000,1,.5f);
        w.Step(.5f,default);
        True(w[id].Position.Length()<.001f);
        var before=w[id];
        Throws<ArgumentException>(()=>w.ApplySpring(id,new(float.NaN,0),1,1,1));
        Throws<ArgumentOutOfRangeException>(()=>w.ApplySpring(id,default,1,-1,1));
        Eq(before,w[id]);
        int wall=w.AddBox(new(new(5,5)),Vector2.One,0);
        Throws<ArgumentException>(()=>w.ApplySpring(wall,default,1,1,1));
    })),
    ("OBQ1 encodes the full compact pose range and rejects malformed updates", Sync(()=>{
        var poses=Enumerable.Range(0,74).Select(i=>new Pose(i-37,new(-32,31.9990234375f,i/17f))).ToArray();
        var bytes=CompactSnapshot.Encode(ulong.MaxValue,poses);
        Eq(752,bytes.Length);
        True(CompactSnapshot.TryDecode(bytes,out var copy));
        Eq(ulong.MaxValue,copy.Tick);
        for(int i=0;i<poses.Length;i++)
        {
            Eq(poses[i].Id,copy.Poses[i].Id);
            True(Vector3.Distance(poses[i].Position,copy.Poses[i].Position)<=CompactSnapshot.Unit/2);
        }
        True(!SnapshotChannel.TryDecode(bytes,out _));
        True(!CompactSnapshot.TryDecode(bytes.AsSpan(1),out _));
        bytes.AsSpan(12,4).CopyTo(bytes.AsSpan(22));
        True(!CompactSnapshot.TryDecode(bytes,out _));
        Throws<ArgumentException>(()=>CompactSnapshot.Encode(1,[poses[0],poses[0]]));
        foreach(float bad in new[]{32f,-32.1f,float.NaN,float.PositiveInfinity})
            Throws<ArgumentOutOfRangeException>(()=>CompactSnapshot.Encode(0,[new(1,new(bad,0,0))]));
    })),
    ("Script refraction normalizes rays and detects total internal reflection",Sync(()=>{
        True(Math.Abs(BrutalScript.Parse("return refractX(3,-4,0,1,0.5);").Run()-.3)<1e-10);
        True(Math.Abs(BrutalScript.Parse("return refractY(3,-4,0,-1,0.5);").Run()+Math.Sqrt(.91))<1e-10);
        Eq(0d,BrutalScript.Parse("return refractX(4,-3,0,1,1.5);").Run());
        Throws<ArgumentException>(()=>BrutalScript.Parse("return refractY(0,0,0,1,1);").Run());
    })),
    ("Angle drive takes the shortest arc with torque and speed limits",Sync(()=>{
        var w=new RigidWorld2D();
        int id=w.AddCircle(new(default,Angle:3),1,2);
        w.ApplyAngleDrive(id,-3,.1f,.5f,1,.1f);
        True(Math.Abs(w[id].AngularVelocity-.1f)<1e-5);
        w.ApplyAngleDrive(id,-3,.1f,.5f,100,.1f);
        Eq(.5f,w[id].AngularVelocity);
        Throws<ArgumentOutOfRangeException>(()=>w.ApplyAngleDrive(id,-3,0,1,1,1));
    })),
    ("Grouped playback holds all actors together and never publishes partial data",Sync(()=>{
        var h=new SnapshotTimeline();
        h.Append(new(1,[new(1,new(1,0,0))]));
        h.Append(new(2,[new(1,new(2,0,0)),new(2,new(7,0,0))]));
        Vector3[] group=new Vector3[2];
        True(h.TryPlayPlanarGroup([1,2],group,5,0,2));
        True(group[0].X==2 && group[1].X==7);
        h.Append(new(3,[new(1,new(3,0,0)),new(2,new(6,0,0))]));
        True(!h.TryPlayPlanarGroup([1,3],group,6,0,2));
        True(group[0].X==2 && group[1].X==7);
        True(h.TryPlayPlanarGroup([1,2],group,6,0,2));
        True(group[0].X==4 && group[1].X==5);
    })),
    ("Tracking drive halves error independently of step size and limits force",Sync(()=>{
        foreach (int steps in new[]{1,10})
        {
            var world=new RigidWorld2D();
            int id=world.AddCircle(new(default),1,2);
            for (int step=0;step<steps;step++)
            {
                world.ApplyTrackingDrive(id,new(4,0),default,.5f,1000,.5f/steps);
                world.Step(.5f/steps,default);
            }
            True(Math.Abs(world[id].Position.X-2)<1e-5);
            var velocity=world[id].Velocity;
            world.ApplyTrackingDrive(id,new(0,200),default,.5f,4,.25f);
            True(Math.Abs(Vector2.Distance(velocity,world[id].Velocity)-.5f)<1e-5);
            Throws<ArgumentOutOfRangeException>(()=>world.ApplyTrackingDrive(id,default,default,0,1,1));
        }
    })),
    ("Texture functions tile across negative coordinates",Sync(()=>{
        Eq(1d,BrutalScript.Parse("return checker2(-0.1,0.3);").Run());
        Eq(0d,BrutalScript.Parse("return checker2(-0.1,1.1);").Run());
        Eq(.125,BrutalScript.Parse("return tileEdge(1.75,-2.125);").Run());
    })),
    ("Afterglow drive caps total force and script sampling handles endpoints",Sync(()=>{
        var w=new RigidWorld2D();
        int id=w.AddCircle(new(default),1,2);
        w.ApplyVelocityDrive(id,new(3,4),4,.5f);
        True(Vector2.Distance(new(.6f,.8f),w[id].Velocity)<1e-6);
        w.ApplyVelocityDrive(id,new(3,4),100,.5f);
        Eq(new Vector2(3,4),w[id].Velocity);
        Throws<ArgumentOutOfRangeException>(()=>w.ApplyVelocityDrive(id,new(float.NaN),1,1));
        Eq(.75,BrutalScript.Parse("return halton(3,2);").Run());
        Throws<ArgumentOutOfRangeException>(()=>BrutalScript.Parse("return halton(3,1);").Run());
        Eq(5d,BrutalScript.Parse("return remapClamped(3,0,2,-5,5);").Run());
        Eq(0d,BrutalScript.Parse("return remapClamped(1,2,0,-5,5);").Run());
    })),
    ("Delayed planar playback bridges short losses, predicts and holds",Sync(()=>{
        var h=new SnapshotTimeline(8);
        foreach (ulong tick in new ulong[]{0,1,3,4})
            h.Append(new(tick,[new(1,new(tick,0,0))]));
        True(h.TryPlayPlanar(1,1,.5,2,out var a) && a.X==0);
        True(h.TryPlayPlanar(1,4,.5,2,out var b) && b.X==2.5f);
        True(h.TryPlayPlanar(1,7,.25,2,out var c) && c.X==5.25f);
        True(h.TryPlayPlanar(1,9,0,2,out var d) && d.X==4);
        True(h.TryPlayPlanar(1,9,0,2,out var frozen,1.5) && frozen.X==5.5f);
        True(h.TryPlayPlanar(1,99,0,2,out var stalled,1.5) && stalled==frozen);
        Throws<ArgumentOutOfRangeException>(()=>h.TryPlayPlanar(1,4,0,2,out _,double.NaN));
        True(!h.TryPlayPlanar(3,4,0,2,out _));
        Throws<ArgumentOutOfRangeException>(()=>h.TryPlayPlanar(1,4,0,8,out _));
    })),
    ("Photon live compact packets predict motion only across consecutive ticks",async ()=>{
        using var a=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        using var b=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        a.Connect(b.LocalEndpoint);
        b.Connect(a.LocalEndpoint);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var timeline=new SnapshotTimeline();
        a.SendCompact(8,[new(1,new(1,3,3.1f))]);
        timeline.Append(await b.ReceiveAsync(stop.Token));
        True(!timeline.TryPredictPlanar(1,.5,out _));
        a.SendCompact(9,[new(1,new(2,5,-3.1f))]);
        timeline.Append(await b.ReceiveAsync(stop.Token));
        True(timeline.TryPredictPlanar(1,.5,out var predicted));
        True(predicted.X==2.5f && predicted.Y==6 && Math.Abs(predicted.Z+3.058)<.002);
        Throws<ArgumentOutOfRangeException>(()=>timeline.TryPredictPlanar(1,2.1,out _));
        timeline.Append(new(11,[new(1,Vector3.Zero)]));
        True(!timeline.TryPredictPlanar(1,.25,out _));
    }),
    ("Photon drag is timestep independent and script ping-pong wraps negative time",Sync(()=>{
        var world=new RigidWorld2D();
        int a=world.AddCircle(new(default,Vector2.One,0,2),1);
        int b=world.AddCircle(new(new(4,0),Vector2.One,0,2),1);
        world.ApplyDrag(a,.3f,.8f,1);
        for(int i=0;i<10;i++) world.ApplyDrag(b,.3f,.8f,.1f);
        True(Vector2.Distance(world[a].Velocity,world[b].Velocity)<1e-5f);
        True(Math.Abs(world[a].AngularVelocity-world[b].AngularVelocity)<1e-5f);
        Throws<ArgumentOutOfRangeException>(()=>world.ApplyDrag(a,float.NaN,0,1));
        Eq(1d,BrutalScript.Parse("return pingPong(-3,2);").Run());
        Eq(Math.Exp(-2),BrutalScript.Parse("return decay(1,4,0.5);").Run());
        Throws<ArgumentException>(()=>BrutalScript.Parse("return decay(1,-1,0.5);").Run());
    })),
    ("compact windows preflight all poses and share the full precision receipt sequence",async ()=>{
        using var a=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        using var b=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        a.Connect(b.LocalEndpoint);
        b.Connect(a.LocalEndpoint);
        var interval=TimeSpan.FromMilliseconds(200);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await ThrowsAsync<ArgumentOutOfRangeException>(()=>a.SendCompactWindowAsync(
            [new(1,[]),new(2,[new(7,new(32,0,0))])],interval,2,stop.Token).AsTask());
        var send=a.SendCompactWindowAsync([new(1,[new(7,new(.1234f,0,0))]),new(2,[])],interval,5,stop.Token);
        var first=(await b.ReceiveWindowAsync(stop.Token)).Update!.Value;
        True(Math.Abs(first.Poses.Single().Position.X-.1234f)<=CompactSnapshot.Unit/2);
        Eq(2UL,(await b.ReceiveWindowAsync(stop.Token)).Update!.Value.Tick);
        await send;
        var last=a.SendConfirmedAsync(new(3,[]),interval,5,stop.Token);
        Eq(3UL,(await b.ReceiveWindowAsync(stop.Token)).Update!.Value.Tick);
        await last;
        True(b.Received.Contains(1));
    }),
    ("sphere triangles face outwards and close their UV seam",Sync(()=>{
        var sphere=MeshData.Sphere(12,6);
        Eq(360,sphere.Indices.Length);
        Eq(sphere.Vertices[13].Position,sphere.Vertices[25].Position);
        for(int i=0;i<sphere.Indices.Length;i+=3)
        {
            var a=sphere.Vertices[(int)sphere.Indices[i]];
            var b=sphere.Vertices[(int)sphere.Indices[i+1]];
            var c=sphere.Vertices[(int)sphere.Indices[i+2]];
            True(Vector3.Dot(a.Normal,Vector3.Cross(b.Position-a.Position,c.Position-a.Position))>0);
        }
        Throws<ArgumentOutOfRangeException>(()=>MeshData.Sphere(2,1));
    })),
    ("display conversion preserves alpha and sublevels",Sync(()=>{
        var linear=new TextureData(2,1,[128,0,255,37,128,0,255,37]).WithMipmaps();
        var display=linear.ToSrgb();
        True(display.IsSrgb && ReferenceEquals(display,display.ToSrgb()));
        Eq(2,display.MipCount);
        Sequence(new byte[]{188,0,255,37},display.GetMipLevel(1).Rgba.ToArray());
        Eq((byte)128,linear.Rgba[0]);
    })),
    ("lighting limits reject invalid inputs before GPU submission",Sync(()=>{
        Throws<ArgumentException>(()=>new SceneLighting(default,default,1,new StudioLight[9],[]));
        Throws<ArgumentException>(()=>new SceneLighting(default,default,1,[],new LitSphere[17]));
        Throws<ArgumentException>(()=>new SceneLighting(default,default,1,[new(default,new(-1))],[]));
        Throws<ArgumentException>(()=>new SceneLighting(default,default,1,[],[new(default,0,default)]));
    })),
    ("Radiance script curves, local thrust and angular momentum",Sync(()=>{
        Eq(.103515625,BrutalScript.Parse("return smootherstep(0,1,0.25);").Run());
        Eq(.625,BrutalScript.Parse("return hermite(0,1,1,0,0.5);").Run());
        var world = new RigidWorld2D();
        int id = world.AddCircle(new(default,Angle:MathF.PI/2),1,2);
        world.ApplyThruster(id,new(4,0),Vector2.UnitY,.5f);
        True(Vector2.Distance(world[id].Velocity,Vector2.UnitY)<1e-5);
        True(Math.Abs(world[id].AngularVelocity+2)<1e-5);
        Throws<ArgumentException>(()=>world.ApplyThruster(id,new(float.NaN,0),default,1));
    })),
    ("Cubic planar playback handles reversals, seams and incomplete windows",Sync(()=>{
        var history = new SnapshotTimeline();
        history.Append(new(0,[new(7,new(0,0,3))]));
        history.Append(new(1,[new(7,new(1,0,3.1f))]));
        history.Append(new(2,[new(7,new(2,0,-3.1f))]));
        True(history.TrySampleSmoothPlanar(7,1,.5,out var edge) && edge.X==1.5f);
        history.Append(new(3,[new(7,new(1,0,-3))]));
        True(history.TrySampleSmoothPlanar(7,1,.5,out var p) && p.X==1.625f && Math.Abs(p.Z)>3.13f);
        True(!history.TrySampleSmoothPlanar(7,3,.5,out _));
    })),
    ("Torus wraps UV seams and preserves outward winding",Sync(()=>{
        var mesh=MeshData.Torus(.1f,24,8);
        Eq(24*8*6,mesh.Indices.Length);
        Eq(mesh.Vertices[0].Position,mesh.Vertices[24*9].Position);
        Eq(mesh.Vertices[0].Position,mesh.Vertices[8].Position);
        var a=mesh.Vertices[0];
        var b=mesh.Vertices[(int)mesh.Indices[1]];
        var c=mesh.Vertices[(int)mesh.Indices[2]];
        True(Vector3.Dot(Vector3.Cross(b.Position-a.Position,c.Position-a.Position),a.Normal)>0);
        Throws<ArgumentOutOfRangeException>(()=>MeshData.Torus(1));
    })),
    ("Torque-limited motors respect inertia and script step bounds",Sync(()=>{
        var w=new RigidWorld2D();
        int rotor=w.AddCircle(new(default),1,2);
        int wall=w.AddCircle(new(new(4,0)),1,0);
        w.ApplyMotor(rotor,10,2,.25f);
        Eq(.5f,w[rotor].AngularVelocity);
        w.ApplyMotor(rotor,-1,10,.25f);
        Eq(-1f,w[rotor].AngularVelocity);
        Throws<ArgumentException>(()=>w.ApplyMotor(wall,1,2,1));
        Throws<ArgumentOutOfRangeException>(()=>w.ApplyMotor(rotor,1,-2,1));
        Eq(3d,BrutalScript.Parse("return brakeSpeed(8,2,3);").Run());
        True(BrutalScript.Parse("return approachAngle(3,-3,0.2);").Run() < -3);
        Throws<ArgumentException>(()=>BrutalScript.Parse("return brakeSpeed(0,1,-1);").Run());
    })),
    ("Reordered snapshots fill holes across ring wrap without replacing duplicates",Sync(()=>{
        var history=new SnapshotTimeline(3);
        Snapshot Make(ulong t)=>new(t,[new(0,new((float)t,0,0))]);
        foreach(ulong t in new ulong[]{5,1,3,4,6}) True(history.TryInsert(Make(t)));
        True(!history.TryInsert(Make(3)) && !history.TryInsert(Make(5)));
        True(history.TrySample(0,4,.5,out var pose) && pose.X==4.5f);
        True(history.TrySample(0,5,.5,out pose) && pose.X==5.5f);
        True(!history.TrySample(0,3,0,out _));
        Throws<ArgumentException>(()=>history.Append(Make(5)));
    })),
    ("Solstice script projects directions and wraps radians",Sync(()=>{
        Eq(5d,BrutalScript.Parse("return meshMask(1,0,1);").Run());
        Eq(.25,BrutalScript.Parse("return panoramaU(0,-1);").Run());
        Eq(0d,BrutalScript.Parse("return panoramaV(1.01);").Run());
        Eq(.5,BrutalScript.Parse("return panoramaV(0);").Run());
        True(Math.Abs(BrutalScript.Parse("return angleWrap(6.38);").Run()-.09681469)<1e-6);
    })),
    ("Angular springs and planar snapshots cross the pi seam",Sync(()=>{
        var w=new RigidWorld2D();
        int id=w.AddBox(new(default,Angle:3.1f),Vector2.One);
        int wall=w.AddBox(new(new(4,4)),Vector2.One,0);
        Throws<ArgumentException>(()=>w.ApplyAngularSpring(wall,0,1,1,.01f));
        Throws<ArgumentOutOfRangeException>(()=>w.ApplyAngularSpring(id,float.NaN,1,1,.01f));
        for(int i=0;i<120;i++)
        {
            w.ApplyAngularSpring(id,-3.1f,2,1,1f/60);
            w.Step(1f/60,default);
            True(Math.Abs(w[id].Angle)>3);
        }
        True(Math.Abs(w[id].Angle+3.1f)<.001f);
        var history=new SnapshotTimeline();
        history.Append(new(7,[new(id,new(1,0,3.1f))]));
        history.Append(new(9,[new(id,new(3,0,-3.1f))]));
        True(!history.TrySamplePlanar(id,8,0,out _));
        True(history.TrySamplePlanar(id,8,0,out var pose,2));
        True(pose.X==2 && Math.Abs(Math.Abs(pose.Z)-Math.PI)<1e-5);
        True(history.TrySample(id,8,0,out var xyz,2) && xyz.Z==0);
    })),
    ("Camera rays accumulate, reject disocclusions and filter noise on both backends",Sync(()=>{
        bool required=Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_RAY_QUERY")=="1";
        foreach(var backend in new[]{RayBackend.Portable,required ? RayBackend.RequireHardware : RayBackend.PreferHardware})
        {
            var textures=Enumerable.Range(0,257).Select(i=>TextureData.Solid((byte)i,0,0)).ToArray();
            textures[1]=new TextureData(2,1,[255,0,0,45,0,255,0,240]);
            textures[2]=TextureData.Solid(255,128,136);
            textures[3]=new TextureData(1,1,[128,128,255,255],true);
            textures[4]=new TextureData(2,1,[255,0,0,255,0,0,0,255]).WithMipmaps();
            textures[256]=TextureData.Solid(255,255,255);
            var status=VulkanRuntime.SceneRenderer.TryCreate(65,65,[MeshData.Quad(),MeshData.Cube()],textures,
                TextureFilter.Nearest,out var renderer,out var error,backend:backend);
            if(status==VulkanSmokeStatus.Unavailable && !required &&
                Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1")return;
            if (renderer==null) throw new Exception(error);
            using(renderer)
            {
                var eye=new Vector3(0,0,3);
                var vp=SceneCamera.Perspective(eye,Vector3.Zero,.7f,1);
                SceneFrame Frame(float x)=>new(vp,default,0,Array.Empty<MeshDraw>()){
                    Lighting=new SceneLighting(eye,default,1,[],[new(new(x,0,0),.4f,Vector3.Zero,.3f,0,Vector3.UnitX)]),
                    EnvironmentTexture=0, CameraPaths=new(1,16,0) };
                int Red(SceneImage image,int x=32,int y=32)=>image.Rgba.Span[(y*65+x)*4];
                var panel=new MeshDraw(0,1,Matrix4x4.CreateScale(2)){
                    Material=new(.5f,.3f,1), PathMaterial=new(Vector2.One,.8f,true) };
                SceneFrame Wall(MeshDraw draw)=>Frame(0) with {
                    Draws=new[]{draw}, Lighting=new SceneLighting(eye,default,1,[],[]),PathDepth=1 };
                var textured=renderer.Render(Wall(panel));
                True(Red(textured,18)>=126 && Red(textured,46)==0 && textured.Rgba.Span[(32*65+46)*4+1]>=126);
                var shifted=renderer.Render(Wall(panel with {Model=panel.Model*Matrix4x4.CreateTranslation(.65f,0,0)}));
                True(Red(shifted,46)>=126 && Red(shifted,18)==0);
                var tiled=renderer.Render(Wall(panel with {PathMaterial=new(new(2,1))}));
                True(Red(tiled,18)==0 && Red(tiled,46)>=126);
                Throws<ArgumentException>(()=>renderer.Render(Wall(panel with {PathMaterial=new(Vector2.Zero)})));
                var white=panel with {Texture=256,PathMaterial=new(Vector2.One)};
                int tagged=Red(renderer.Render(Wall(white with {Texture=3})));
                True(tagged is >=43 and <=47);
                var mip=white with {Texture=4,PathMaterial=new(Vector2.One,LodBias:1)};
                True(Red(renderer.Render(Wall(mip))) is >=83 and <=87);
                var many=Enumerable.Range(0,12).Select(i=>white with {
                    Texture=i,Model=Matrix4x4.CreateTranslation(10+i,0,0)}).Append(white).ToArray();
                True(Red(renderer.Render(Wall(white) with {Draws=many}))>=126);
                var lit=Wall(white with {Material=new(1,0)}) with {
                    Lighting=new SceneLighting(eye,default,1,[new(eye,new Vector3(30))],[]) };
                int flat=Red(renderer.Render(lit));
                var bump=lit.Draws.Span[0] with {PathMaterial=new(Vector2.One,NormalTexture:2)};
                True(flat>100 && Red(renderer.Render(lit with {Draws=new[]{bump}}))<40);
                Throws<ArgumentException>(()=>renderer.Render(Wall(white with {PathMaterial=new(Vector2.One,NormalTexture:3)})));
                var glass=new MeshDraw(1,256,Matrix4x4.Identity) {
                    Visibility=MeshVisibility.All,PathMaterial=new(Vector2.One,Transmission:1,Ior:1) };
                var behind=white with {Model=Matrix4x4.CreateTranslation(0,0,-1),Visibility=MeshVisibility.Reflection};
                var through=Wall(glass) with {Draws=new[]{glass,behind},PathDepth=3};
                True(Red(renderer.Render(through))>=126);
                True(Red(renderer.Render(through with {PathDepth=2}))==0);
                // A slab bends the ray at x=43 onto the narrow emitter behind its right edge.
                var edge=behind with {Model=Matrix4x4.CreateTranslation(-.035f,0,-1)};
                var dense=glass with {PathMaterial=new(Vector2.One,Transmission:1,Ior:2)};
                True(Red(renderer.Render(through with {Draws=new[]{glass,edge}}),43)==0);
                True(Red(renderer.RenderAccumulated(through with {Draws=new[]{dense,edge}},16),43)>65);
                Throws<ArgumentException>(()=>renderer.Render(Wall(glass with {PathMaterial=new(Vector2.One,Ior:.5f)})));
                var first=renderer.SubmitFrame(Frame(0));
                var next=renderer.SubmitFrame(Frame(1));
                True(Red(renderer.Collect(next))==0);
                True(Red(renderer.Collect(first))>=126);
                Throws<ArgumentOutOfRangeException>(()=>renderer.Render(Frame(0) with { CameraPaths=new(1,257,0) }));
                Throws<ArgumentException>(()=>renderer.Render(Frame(0) with { ViewProjection=default }));
                var surface=new MeshDraw(0,0,Matrix4x4.CreateScale(6)) { Material=new(1,0) };
                var emitter=new MeshDraw(0,0,Matrix4x4.CreateScale(2)*Matrix4x4.CreateTranslation(0,0,1))
                    { Material=new(1,0,1),Visibility=MeshVisibility.Reflection };
                var noisy=Frame(0) with { Lighting=new SceneLighting(eye,default,1,[],[]),
                    Draws=new[]{surface,emitter},PathDepth=2 };
                var mirror=surface with {Material=new(.04f,1)};
                var striped=emitter with {Texture=1,PathMaterial=new(Vector2.One)};
                var reflected=renderer.RenderAccumulated(noisy with {Draws=new[]{mirror,striped}},16);
                True(Red(reflected,18)>100 && Red(reflected,46)<35);
                double Variation(SceneImage image)
                {
                    double sum=0;
                    for(int y=16;y<48;y++) for(int x=16;x<48;x++)
                        sum+=Math.Abs(Red(image,x,y)-Red(image,x+1,y));
                    return sum/1024;
                }
                double raw=Variation(renderer.Render(noisy));
                double accumulated=Variation(renderer.RenderAccumulated(noisy,16));
                double filtered=Variation(renderer.Render(noisy with { CameraPaths=new(1,1,2,true) }));
                Console.WriteLine($"  {backend} adjacent-pixel differences: raw {raw:F2}, accumulated {accumulated:F2}, filtered {filtered:F2}.");
                True(raw>20 && accumulated<raw*.55 && filtered<raw*.7);
                var black=noisy with { Draws=new[]{surface,emitter with {Material=new(1,0)}} };
                True(Red(renderer.Render(black))==0);
                Throws<ArgumentOutOfRangeException>(()=>renderer.RenderAccumulated(noisy,17));
                True(renderer.CameraFrames>=21);
            }
        }
    })),
    ("Photon second bounce reaches a hidden emitter on portable and available KHR devices",Sync(()=>{
        bool required=Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_RAY_QUERY")=="1";
        foreach(var backend in new[]{RayBackend.Portable,required ? RayBackend.RequireHardware : RayBackend.PreferHardware})
        {
            var status=VulkanRuntime.SceneRenderer.TryCreate(64,64,[MeshData.Quad()],
                [TextureData.Solid(255,255,255),TextureData.Solid(0,0,0)],TextureFilter.Nearest,
                out var renderer,out var error,backend:backend);
            if(status==VulkanSmokeStatus.Unavailable && !required &&
                Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1") return;
            if(renderer==null)throw new Exception(error);
            using(renderer)
            {
                if (backend==RayBackend.RequireHardware) True(renderer.HardwareQueries);
                MeshDraw Panel(float z, Vector3 color,float glow=0) =>
                    new(0,0,Matrix4x4.CreateScale(40)*Matrix4x4.CreateTranslation(0,0,z))
                    { Material=new(.9f,0,glow),Visibility=MeshVisibility.Reflection,ReflectionColor=color };
                MeshDraw[] draws=[new(0,0,Matrix4x4.CreateTranslation(0,0,.25f)){Material=new(1,0)},
                    Panel(.75f,Vector3.One),Panel(-.1f,Vector3.UnitY,2)];
                var frame=new SceneFrame(Matrix4x4.Identity,default,0,draws){
                    Lighting=new SceneLighting(new(0,0,2),default,1,[],[]), EnvironmentTexture=1,
                    IndirectSamples=8, PathDepth=2, SampleSeed=42 };
                int Value(SceneImage image,int channel)=>image.Rgba.Span[(32*64+32)*4+channel];
                Throws<ArgumentException>(()=>renderer.Render(frame with {PathDepth=9}));
                var single=renderer.SubmitFrame(frame with {PathDepth=1});
                var twice=renderer.SubmitFrame(frame);
                True(Value(renderer.Collect(twice),1)>120);
                True(Value(renderer.Collect(single),1)==0);
                draws[2]=Panel(-.1f,Vector3.UnitX,2);
                True(Value(renderer.Render(frame),0)>120);
                if(renderer.HardwareQueries)
                {
                    Eq(1,renderer.BottomLevelBuilds);
                    Eq(2,renderer.TopLevelBuilds);
                }
                draws[1]=draws[1] with {Model=Matrix4x4.CreateTranslation(12,0,.75f)};
                True(Value(renderer.Render(frame),0)==0);
                draws[1]=draws[2]=draws[2] with {Visibility=MeshVisibility.None};
                True(Value(renderer.Render(frame),0)==0);
            }
        }
    })),
    ("Vulkan trace flags, transforms, panorama slots, BVH growth and mirror paths",Sync(()=>{
        var tri=new MeshData([
            new(new(-.3f,-.3f,0),Vector3.UnitZ,default),
            new(new(.3f,-.3f,0),Vector3.UnitZ,default),
            new(new(0,.3f,0),Vector3.UnitZ,default)],[0,1,2]);
        var status=VulkanRuntime.SceneRenderer.TryCreate(96,96,[MeshData.Quad(),tri,MeshData.Sphere()],
            [TextureData.Solid(255,255,255),TextureData.Solid(255,0,0),TextureData.Solid(0,255,0)],
            out var renderer,out var error);
        if(status==VulkanSmokeStatus.Unavailable && Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1")return;
        if(renderer==null)throw new Exception(error);
        using(renderer)
        {
            SceneFrame Frame(MeshVisibility flags,int env=1,float x=0,int mesh=1,bool mirror=false) =>
                new(Matrix4x4.Identity,default,0,new MeshDraw[]{
                    new(0,0,Matrix4x4.CreateTranslation(0,0,.25f)){ Material=mirror ? new(.05f,1) : new(.85f,0) },
                    new(mesh,0,Matrix4x4.CreateTranslation(x,0,.75f)){ Visibility=flags,ReflectionColor=Vector3.UnitZ }})
                { Lighting=new SceneLighting(new(0,0,2),default,1,mirror ? [] : [new(new(0,0,1.25f),new(3),.1f)],[]),
                  EnvironmentTexture=env };
            int Pixel(SceneImage image,int c=0)=>image.Rgba.Span[(48*96+48)*4+c];
            Throws<ArgumentException>(()=>renderer.SubmitFrame(Frame(MeshVisibility.All) with { ReflectionBounces=9 }));
            Throws<ArgumentException>(()=>renderer.SubmitFrame(Frame(MeshVisibility.All) with { ShadowSamples=0 }));
            var diffuse = Frame(MeshVisibility.None) with {
                Lighting=new SceneLighting(new(0,0,2),default,1,[],[]), IndirectSamples=4 };
            Throws<ArgumentException>(()=>renderer.SubmitFrame(diffuse with { IndirectSamples=17 }));
            var ambient=renderer.Render(diffuse);
            var unlit=renderer.Render(diffuse with { IndirectStrength=0 });
            True(Pixel(ambient)>Pixel(unlit)+80 && renderer.TreeReuses>0);
            var panel = diffuse.Draws.ToArray();
            panel[1]=new(0,0,Matrix4x4.CreateScale(8)*Matrix4x4.CreateTranslation(0,0,.75f))
                { Material=new(.8f,0,2), Visibility=MeshVisibility.Reflection, ReflectionColor=Vector3.UnitY };
            var bounce = renderer.Render(diffuse with { Draws=panel });
            True(Pixel(bounce,1)>120 && Pixel(bounce)<20);
            // A non-emissive green wall transfers light from a point source behind the receiver.
            panel[1] = panel[1] with { Material=new(.8f,0) };
            var transfer = diffuse with { Draws=panel,
                Lighting=new SceneLighting(new(0,0,2),default,1,[new(new(0,0,-1),new(24))],[]) };
            var reflectedLight = renderer.Render(transfer);
            True(Pixel(reflectedLight,1)>50 && Pixel(reflectedLight)<20);
            var dense=Frame(MeshVisibility.Reflection,mesh:2,mirror:true);
            var instances=dense.Draws.ToArray().ToList();
            instances[1]=instances[1] with { Model=Matrix4x4.CreateScale(.2f)*Matrix4x4.CreateTranslation(0,0,.75f) };
            for(int i=0;i<48;i++)
                instances.Add(new(1,0,Matrix4x4.CreateTranslation(3+i,0,0)){Visibility=MeshVisibility.All});
            var large=renderer.SubmitFrame(dense with { Draws=instances.ToArray() });
            var empty=renderer.SubmitFrame(Frame(MeshVisibility.None,mirror:true));
            True(Pixel(renderer.Collect(empty))>100);
            True(Pixel(renderer.Collect(large),2)>100);
            var moving = instances.ToArray();
            var animated = dense with { Draws=moving };
            renderer.Render(animated);
            var builds = renderer.TreeBuilds;
            moving[1] = moving[1] with { Model=Matrix4x4.CreateTranslation(10,0,0) };
            var ticket = renderer.SubmitFrame(animated);
            Throws<ArgumentException>(()=>renderer.CollectInto(ticket,new byte[1]));
            var pixels = new byte[96*96*4];
            renderer.CollectInto(ticket,pixels);
            True(pixels[(48*96+48)*4]>100 && renderer.TreeRefits>0 && renderer.TreeBuilds==builds);

            var path=Frame(MeshVisibility.Reflection,mirror:true);
            var surfaces=path.Draws.ToArray().ToList();
            surfaces[1]=surfaces[1] with { Model=Matrix4x4.CreateRotationY(-MathF.PI/4)*Matrix4x4.CreateTranslation(0,0,.75f),
                Material=new(.05f,1) };
            surfaces.Add(new(0,0,Matrix4x4.CreateRotationY(MathF.PI/2)*Matrix4x4.CreateTranslation(.7f,0,.75f))
                { Visibility=MeshVisibility.Reflection, ReflectionColor=Vector3.UnitY });
            path=path with { Draws=surfaces.ToArray() };
            True(Pixel(renderer.Render(path),2)>100);
            True(Pixel(renderer.Render(path with { ReflectionBounces=2 }),1)>100);
            Throws<ArgumentException>(()=>renderer.SubmitFrame(Frame(MeshVisibility.None,3)));
            var a=renderer.SubmitFrame(Frame(MeshVisibility.None,1,mirror:true));
            var b=renderer.SubmitFrame(Frame(MeshVisibility.None,2,mirror:true));
            var green=renderer.Collect(b);
            var red=renderer.Collect(a);
            True(Pixel(red)>100 && Pixel(green,1)>100 && Pixel(red,1)==0 && Pixel(green)==0);
            var blue=renderer.Render(Frame(MeshVisibility.Reflection,2,mirror:true));
            True(Pixel(blue,2)>100 && Pixel(blue,1)<10);
            var dark=renderer.Render(Frame(MeshVisibility.Shadow));
            var moved=renderer.Render(Frame(MeshVisibility.Shadow,x:1.5f));
            var soft=renderer.Render(Frame(MeshVisibility.Shadow,x:.145f) with { ShadowSamples=16 });
            True(Pixel(soft)>Pixel(dark) && Pixel(soft)<Pixel(moved));
            var hidden=renderer.Render(Frame(MeshVisibility.None));
            // Inside the blocker bounds but beyond its sloping edge.
            var edge=renderer.Render(Frame(MeshVisibility.Shadow,x:.23f));
            True(Pixel(edge)==Pixel(hidden));
            var beyond=Frame(MeshVisibility.Shadow);
            var shifted=beyond.Draws.ToArray();
            shifted[1]=shifted[1] with { Model=Matrix4x4.CreateTranslation(0,0,1.5f) };
            True(Pixel(renderer.Render(beyond with { Draws=shifted }))==Pixel(hidden));
            True(Pixel(dark)+60<Pixel(moved) && Pixel(moved)==Pixel(hidden));
        }
    })),
    ("Vulkan lit draws isolate in-flight lights and resolve proxy shadows and reflections",Sync(()=>{
        var status=VulkanRuntime.SceneRenderer.TryCreate(96,96,[MeshData.Quad()],[TextureData.Solid(200,200,200)],
            out var renderer,out var error);
        if(status==VulkanSmokeStatus.Unavailable && Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1")return;
        if(renderer==null)throw new Exception(error);
        using(renderer)
        {
            Eq(1,renderer.Stats.Textures);
            SceneFrame Frame(Vector3 power, LitSphere[] proxies, SurfaceMaterial material) =>
                new(Matrix4x4.Identity,default,0,new MeshDraw[]{
                    new(0,0,Matrix4x4.CreateTranslation(0,0,.25f)){ Material=material }})
                { Lighting=new SceneLighting(new(0,0,2),default,1,[new(new(0,0,1.25f),power,.1f)],proxies) };
            int Value(SceneImage image,int channel=0)=>image.Rgba.Span[(48*96+48)*4+channel];
            var matte=new SurfaceMaterial(.8f,0);
            Throws<ArgumentException>(()=>renderer.SubmitFrame(Frame(Vector3.One,[],new(.1f,1,0,1))));
            Throws<ArgumentException>(()=>renderer.SubmitFrame(Frame(Vector3.One,[],new(0,0))));
            var red=renderer.SubmitFrame(Frame(4*Vector3.UnitX,[],matte));
            var green=renderer.SubmitFrame(Frame(4*Vector3.UnitY,[],matte));
            var g=renderer.Collect(green);
            var r=renderer.Collect(red);
            True(Value(g,1)>Value(g)+60 && Value(r)>Value(r,1)+60);
            var occluder=new LitSphere(new(0,0,.75f),.22f,Vector3.Zero);
            var dark=renderer.Render(Frame(4*Vector3.UnitX,[occluder],matte));
            True(Value(dark)<Value(r)-50);
            var mirror=new SurfaceMaterial(.1f,1);
            var emissive=occluder with { Emission=new Vector3(0,0,4) };
            var reflected=renderer.Render(Frame(default,[emissive],mirror));
            var plain=renderer.Render(Frame(default,[],mirror));
            True(Value(reflected,2)>Value(plain,2)+80);
            var self=renderer.Render(Frame(default,[emissive],mirror with { Proxy=1 }));
            Eq(Value(plain,2),Value(self,2));
        }
    })),
    ("light script functions use degree hue, linear exposure and bounded inputs", Sync(()=>{
        Eq(0xff0000ffu,(uint)BrutalScript.Parse("return hsv(360,1,1);").Run());
        Eq(0x00ff00ffu,(uint)BrutalScript.Parse("return hsv(120,1,1);").Run());
        Eq(0x0000ffffu,(uint)BrutalScript.Parse("return hsv(-120,1,1);").Run());
        Eq(0x808080ffu,(uint)BrutalScript.Parse("return hsv(42,0,0.5);").Run());
        Eq(0xbcbcbc80u,(uint)BrutalScript.Parse("return expose(0xffffff80,-1);").Run());
        Eq(0xffff00ffu,(uint)BrutalScript.Parse("return addLight(0xff0000ff,0x00ff00ff);").Run());
        Eq(.04d,BrutalScript.Parse("return fresnel(1,0.04);").Run());
        Eq(1d,BrutalScript.Parse("return fresnel(0,0.04);").Run());
        Eq(.5d,BrutalScript.Parse("return falloff(3,3);").Run());
        foreach(string expr in new[]{"hsv(0,-1,0)","expose(0,33)","falloff(-1,1)","falloff(1,0)","fresnel(0,2)"})
            Throws<ArgumentException>(()=>BrutalScript.Parse("return "+expr+";").Run());
    })),
    ("continuous dynamic disks exchange momentum at the common time of impact", Sync(()=>{
        foreach(bool reverse in new[]{false,true})
        {
            var world=new RigidWorld2D();
            int Light()=>world.AddCircle(new(new(-5,0),new(60,0)),.5f,1,0,1);
            int a=reverse ? -1 : Light();
            int b=world.AddCircle(new(new(5,0),new(-30,0)),.5f,2,0,1);
            if(reverse) a=Light();
            world.SetContinuous(a);
            world.SetContinuous(b);
            world.Step(.2f,default);
            var hit=world.Impacts.Single();
            Near(.1f,hit.Time);
            Near(120,hit.NormalImpulse);
            Near(-60,world[a].Velocity.X);
            Near(30,world[b].Velocity.X);
            Near(-5,world[a].Position.X);
            Near(5,world[b].Position.X);
        }
    })),
    ("disk chains propagate impacts before wall rebounds in the same step", Sync(()=>{
        var world=new RigidWorld2D();
        for(int i=0;i<3;i++)
            world.SetContinuous(world.AddCircle(new(new(i*3,0),new(i==0?10:0,0)),.5f,1,0,1));
        world.AddBox(new(new(9,0)),new(1,5),0,0,1);
        world.Step(.7f,default);
        Eq(3,world.Impacts.Count);
        Near(.2f,world.Impacts[0].Time);
        Near(.4f,world.Impacts[1].Time);
        Near(.6f,world.Impacts[2].Time);
        Near(-10,world[2].Velocity.X);
        Near(7,world[2].Position.X);
        True(!world.SweepLimitReached);
    })),
    ("glancing elastic disk collisions preserve kinetic energy and linear momentum", Sync(()=>{
        var w=new RigidWorld2D();
        w.SetContinuous(w.AddCircle(new(new(-2,.6f),new(8,0)),.5f,1,0,1));
        w.SetContinuous(w.AddCircle(new(new(2,0),new(-2,0)),.5f,1,0,1));
        w.Step(.5f,default);
        Eq(1,w.Impacts.Count);
        var a=w[0].Velocity;
        var b=w[1].Velocity;
        Near(68,a.LengthSquared()+b.LengthSquared());
        Near(6,a.X+b.X);
        Near(0,a.Y+b.Y);
        True(a.Y>0 && b.Y<0);
    })),
    ("window receiver returns late arrivals once and ignores ticks beyond its mask", async ()=>{
        using var a=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        using var b=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        a.Connect(b.LocalEndpoint);
        b.Connect(a.LocalEndpoint);
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        foreach(ulong tick in new ulong[]{64,1,1,0,65}) a.Send(tick,[]);
        foreach(ulong tick in new ulong[]{64,1,65})
            Eq(tick,(await b.ReceiveWindowAsync(limit.Token)).Update!.Value.Tick);
        True(!b.Received.Contains(1));
    }),
    ("selective retransmission retains immutable bytes and fills only the missing tick", async ()=>{
        using var peer=new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,0));
        using var sender=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        sender.Connect((System.Net.IPEndPoint)peer.Client.LocalEndPoint!);
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Pose[] poses=[new(3,Vector3.One)];
        var batch=new Snapshot[]{new(6,[]),new(7,poses),new(8,[])};
        var task=sender.SendWindowAsync(batch,TimeSpan.FromMilliseconds(300),5,limit.Token);
        poses[0]=new(4,Vector3.Zero);
        var received=new Dictionary<ulong,byte[]>();
        for(int i=0;i<3;i++)
        {
            var packet=await peer.ReceiveAsync(limit.Token);
            True(SnapshotChannel.TryDecode(packet.Buffer,out var snapshot));
            received.Add(snapshot.Tick,packet.Buffer);
        }
        var receipt=new SnapshotReceipt().Record(6).Record(8);
        peer.Send(receipt.Encode(),sender.LocalEndpoint);
        var retry=await peer.ReceiveAsync(limit.Token);
        Sequence(received[7],retry.Buffer);
        True(SnapshotChannel.TryDecode(retry.Buffer,out var recovered));
        Eq(3,recovered.Poses[0].Id);
        peer.Send(receipt.Record(7).Encode(),sender.LocalEndpoint);
        Eq(4,await task);
    }),
    ("window validation precedes transmission and supports 64 ticks ending at ulong max", async ()=>{
        using var a=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        using var b=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        a.Connect(b.LocalEndpoint);
        b.Connect(a.LocalEndpoint);
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var interval=TimeSpan.FromMilliseconds(300);
        await ThrowsAsync<ArgumentException>(()=>a.SendWindowAsync([new(3,[]),new(5,[])],interval,1).AsTask());
        await ThrowsAsync<ArgumentException>(()=>a.SendWindowAsync([new(ulong.MaxValue,[]),new(0,[])],interval,1).AsTask());
        await ThrowsAsync<ArgumentOutOfRangeException>(()=>a.SendWindowAsync(new Snapshot[65],interval,1).AsTask());
        var batch=Enumerable.Range(0,64).Select(i=>new Snapshot(ulong.MaxValue-63+(ulong)i,[])).ToArray();
        var send=a.SendWindowAsync(batch,interval,5,limit.Token);
        for(int i=0;i<64;i++) await b.ReceiveWindowAsync(limit.Token);
        True(await send>=64);
        Eq(ulong.MaxValue,b.Received.Mask);
    }),
    ("studio rendering is deterministic across workers with emissive bloom and sRGB output", Sync(()=>{
        var studio=new LightStudio([new(new(0,1,0),1,new(1,0,0),Emission:new(4,0,0))],
            [new(new(2,4,3),new(6),.5f)]);
        TextureData Draw(int workers,float glow)=>studio.Render(64,40,new(0,2,5),new(0,1,0),.8f,workers,1,glow);
        var a=Draw(1,.5f);
        True(a.IsSrgb);
        True(a.Rgba[(20*64+32)*4]>210);
        Sequence(a.Rgba.ToArray(),Draw(4,.5f).Rgba.ToArray());
        True(!a.Rgba.SequenceEqual(Draw(1,0).Rgba));
        Throws<OperationCanceledException>(()=>studio.Render(32,32,new(0,2,3),default,1,token:new(true)));
    })),
    ("a blocker between a floor sample and a point light reduces direct illumination", Sync(()=>{
        var key = new StudioLight(new(4,4,0),new(100),.25f);
        var clear = new LightStudio([], [key]);
        var blocked = new LightStudio([new(new(2,2,0),.8f,Vector3.Zero)],[key]);
        int Center(LightStudio scene) => scene.Render(51,51,new(0,4,4),default,.5f,bloom:0).Rgba[(25*51+25)*4];
        True(Center(clear) > Center(blocked)+20);
        Eq(Vector3.UnitX,LightStudio.LinearRgb(0xff0000ff));
    })),
    ("studio rejects invalid materials, lighting and degenerate camera frames", Sync(()=>{
        Throws<ArgumentException>(()=>new LightStudio([new(default,-1,Vector3.One)],[]));
        Throws<ArgumentException>(()=>new LightStudio([],[new(default,new(float.NaN))]));
        Throws<ArgumentException>(()=>new LightStudio([new(default,1,Vector3.One,0)],[]));
        var studio=new LightStudio([],[]);
        Throws<ArgumentException>(()=>studio.Render(10,10,Vector3.UnitY,default,1));
        Throws<ArgumentException>(()=>studio.Render(4096,4096,new(0,1,1),default,1));
    })),
    ("signed distances, pulse edges and reflection use explicit domains", Sync(()=>{
        Eq(-2d,BrutalScript.Parse("return circleSdf(0,0,2);").Run());
        Eq(0d,BrutalScript.Parse("return circleSdf(3,4,5);").Run());
        Eq(5d,BrutalScript.Parse("return boxSdf(4,6,1,2);").Run());
        Eq(-1d,BrutalScript.Parse("return boxSdf(0,0,1,2);").Run());
        Eq(25d,BrutalScript.Parse("return lengthSq2(3,-4);").Run());
        Eq(1d,BrutalScript.Parse("return pulse(-4,4,0.5);").Run());
        Eq(0d,BrutalScript.Parse("return pulse(2,4,0.5);").Run());
        Eq(3d,BrutalScript.Parse("return reflectX(3,-4,0,2);").Run());
        Eq(4d,BrutalScript.Parse("return reflectY(3,-4,0,2);").Run());
        Eq(-2d,BrutalScript.Parse("return reflectX(3,2,1,1);").Run());
        foreach (string invalid in new[]{"circleSdf(1,1,0)", "boxSdf(1,1,-1,1)", "pulse(1,2,2)", "reflectY(1,1,0,0)"})
            Throws<ArgumentException>(()=>BrutalScript.Parse("return "+invalid+";").Run());
    })),
    ("translating boxes and circles sweep stationary disks in either creation order", Sync(()=>{
        foreach(bool round in new[]{false,true})
        foreach(bool first in new[]{false,true})
        {
            var w=new RigidWorld2D();
            int Disk()=>w.AddCircle(new(Vector2.Zero),.5f,1,0,1);
            int disk=first?Disk():-1;
            var motion=new Motion2D(new(-5,0));
            int obstacle=round?w.AddCircle(motion,.5f,0,0,1):w.AddBox(motion,new(1,2),0,0,1);
            if(!first) disk=Disk();
            w.SetContinuous(disk);
            w.SetKinematicVelocity(obstacle,new(10,0));
            w.Step(.6f,default);
            var impact=w.Impacts.Single();
            True(Math.Abs(impact.Time-.4f)<1e-5f);
            True(Math.Abs(impact.Point.X+.5f)<1e-5f);
            True(Math.Abs(w[disk].Position.X-4)<1e-4f);
            Eq(20f,w[disk].Velocity.X);
            Eq(1f,w[obstacle].Position.X);
            w.SetKinematicVelocity(obstacle,default);
            w.Step(.1f,default);
            Eq(1f,w[obstacle].Position.X);
            Throws<ArgumentException>(()=>w.SetKinematicVelocity(disk,default));
            Throws<ArgumentException>(()=>w.SetKinematicVelocity(obstacle,new(float.NaN,0)));
        }
    })),
    ("sweeps account for elapsed obstacle motion after the first rebound", Sync(()=>{
        var w=new RigidWorld2D();
        int disk=w.AddCircle(new(default,new(10,0)),.5f,1,0,1);
        w.SetContinuous(disk);
        w.AddBox(new(new(3,0)),new(1,4),0,0,1);
        int left=w.AddBox(new(new(-4,0)),new(1,4),0,0,1);
        w.SetKinematicVelocity(left,new(2,0));
        w.Step(.65f,default);
        Eq(2,w.Impacts.Count);
        True(Math.Abs(w.Impacts[1].Time-7f/12)<1e-5f);
        Eq(14f,w[disk].Velocity.X);
    })),
    ("equal velocity motion avoids false swept collisions", Sync(()=>{
        var w=new RigidWorld2D();
        int disk=w.AddCircle(new(default,new(10,0)),.5f);
        int target=w.AddCircle(new(new(2,0)),.5f,0);
        w.SetKinematicVelocity(target,new(10,0));
        w.SetContinuous(disk);
        w.Step(1,default);
        Eq(0,w.Impacts.Count);
        Eq(10f,w[disk].Position.X);
    })),
    ("timeline matches IDs across reordered arrays and preserves precision near the tick limit", Sync(()=>{
        var history=new SnapshotTimeline(2);
        Pose[] first=[new(7,Vector3.Zero),new(9,Vector3.One)];
        history.Append(new(ulong.MaxValue-2,first));
        first[0]=new(7,Vector3.One);
        history.Append(new(ulong.MaxValue,[new(9,Vector3.Zero),new(7,new Vector3(4))]));
        True(!history.TrySample(7,ulong.MaxValue-1,0,out _));
        True(history.TrySample(7,ulong.MaxValue-2,.5,out var v,2));
        Eq(Vector3.One,v);
        True(history.TrySample(7,ulong.MaxValue-1,0,out v,2));
        Eq(new Vector3(2),v);
        True(history.TrySample(9,ulong.MaxValue,0,out v));
        Eq(Vector3.Zero,v);
        True(!history.TrySample(9,ulong.MaxValue,.1,out _));
    })),
    ("timeline evicts history and refuses to interpolate across despawns", Sync(()=>{
        var history=new SnapshotTimeline(2);
        history.Append(new(3,[new(1,default)]));
        history.Append(new(4,[]));
        True(!history.TrySample(1,3,.5,out _));
        history.Append(new(5,[new(1,Vector3.One)]));
        Eq(2,history.Count);
        True(!history.TrySample(1,3,0,out _));
        True(!history.TrySample(1,4,.5,out _));
        Throws<ArgumentException>(()=>history.Append(new(5,[])));
        Throws<ArgumentException>(()=>history.Append(new(6,[new(1,default),new(1,default)])));
        Throws<ArgumentException>(()=>history.Append(new(6,[new(1,new(float.NaN,0,0))])));
        Throws<ArgumentOutOfRangeException>(()=>history.TrySample(1,5,double.NaN,out _));
        True(history.TrySample(1,5,0,out _));
    })),
    ("confirmed UDP retries immutable bytes after loss and ignores unrelated receipts", async ()=>{
        using var peer=new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,0));
        using var sender=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        sender.Connect((System.Net.IPEndPoint)peer.Client.LocalEndPoint!);
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Pose[] poses=[new(7,Vector3.One)];
        var send=sender.SendConfirmedAsync(new(12,poses),TimeSpan.FromMilliseconds(100),10,limit.Token);
        var lost=await peer.ReceiveAsync(limit.Token);
        poses[0]=new(8,Vector3.Zero);
        peer.Send(new SnapshotReceipt().Record(13).Encode(),lost.RemoteEndPoint);
        var retry=await peer.ReceiveAsync(limit.Token);
        Sequence(lost.Buffer,retry.Buffer);
        peer.Send(new SnapshotReceipt().Record(12).Record(13).Encode(),retry.RemoteEndPoint);
        True(await send>=2);
        await ThrowsAsync<ArgumentException>(()=>sender.SendConfirmedAsync(new(12,poses),TimeSpan.FromMilliseconds(10),1).AsTask());
    }),
    ("confirmed UDP enforces timeout, cancellation and attempt bounds", async ()=>{
        using var a=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        using var b=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        a.Connect(b.LocalEndpoint);
        b.Connect(a.LocalEndpoint);
        var interval=TimeSpan.FromMilliseconds(10);
        await ThrowsAsync<ArgumentOutOfRangeException>(()=>a.SendConfirmedAsync(new(1,[]),interval,0).AsTask());
        await ThrowsAsync<OperationCanceledException>(()=>a.SendConfirmedAsync(new(1,[]),interval,1,new(true)).AsTask());
        await ThrowsAsync<TimeoutException>(()=>a.SendConfirmedAsync(new(1,[]),interval,2).AsTask());
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(3));
        Eq(1UL,(await b.ReceiveAsync(limit.Token)).Tick);
        var next=b.ReceiveEventAsync(true,limit.Token);
        await a.SendConfirmedAsync(new(2,[]),TimeSpan.FromMilliseconds(100),5,limit.Token);
        Eq(2UL,(await next).Update!.Value.Tick);
    }),
    ("cylinder has a closed UV seam and outward facing nondegenerate triangles", Sync(()=>{
        var mesh=MeshData.Cylinder(12);
        Eq(144,mesh.Indices.Length);
        Eq(mesh.Vertices[2].Position,mesh.Vertices[^4].Position);
        Eq(1f,mesh.Vertices[^4].UV.X);
        for(int i=0;i<mesh.Indices.Length;i+=3)
        {
            var a=mesh.Vertices[(int)mesh.Indices[i]];
            var b=mesh.Vertices[(int)mesh.Indices[i+1]];
            var c=mesh.Vertices[(int)mesh.Indices[i+2]];
            True(Vector3.Dot(Vector3.Cross(b.Position-a.Position,c.Position-a.Position),a.Normal)>0);
        }
        Throws<ArgumentOutOfRangeException>(()=>MeshData.Cylinder(2));
    })),
    ("Vulkan linear texels and fractional mip selection differ from nearest", Sync(()=>{
        var quad=MeshData.Quad();
        var texture=new TextureData(2,2,[0,0,0,255,255,255,255,255,255,255,255,255,0,0,0,255]).WithMipmaps();
        // One screen pixel covers sqrt(2) texels, LOD 0.5. Center on a black texel.
        float span=32*MathF.Sqrt(2);
        var vertices=quad.Vertices.ToArray();
        for(int i=0;i<vertices.Length;i++)
            vertices[i]=vertices[i] with { UV=(vertices[i].UV-new Vector2(32.5f/64))*span+new Vector2(.25f) };
        var minified=new MeshData(vertices,quad.Indices);
        foreach(var filter in new[]{TextureFilter.Bilinear,TextureFilter.Trilinear})
        {
            var status=VulkanRuntime.SceneRenderer.TryCreate(128,128,[quad,minified],[texture],filter,out var renderer,out var error);
            if(status==VulkanSmokeStatus.Unavailable && Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1")return;
            if(renderer==null)throw new Exception(error);
            using(renderer)
            {
                Eq(filter,renderer.Filter);
                byte Red(int mesh)=>renderer.Render(new(Matrix4x4.Identity,Vector3.UnitZ,1,
                    new MeshDraw[]{new(mesh,0,Matrix4x4.CreateTranslation(0,0,.2f))})).Rgba.Span[(64*128+64)*4];
                True(Red(0) is >=120 and <=136);
                if(filter==TextureFilter.Trilinear) True(Red(1) is >=42 and <=86);
            }
        }
    })),
    ("motion helpers wrap negative time, ease endpoints and interpolate angles", Sync(()=>{
        Eq(3d, BrutalScript.Parse("return wrap(-5,4);").Run());
        Eq(0.5d, BrutalScript.Parse("return triangle(-0.25);").Run());
        Eq(1.5d, BrutalScript.Parse("return ease(-1)+ease(0.5)+ease(2);").Run());
        Eq(3d, BrutalScript.Parse("return bezier(0,4,4,0.5);").Run());
        Eq(-1d, BrutalScript.Parse("return inverseLerp(5,2,8);").Run());
        Eq(0.5d, BrutalScript.Parse("return inverseLerp(-1e308,1e308,0);").Run());
        True(Math.Abs(BrutalScript.Parse("return degrees(deltaAngle(radians(350),radians(10)));").Run()-20)<1e-10);
        True(Math.Abs(BrutalScript.Parse("return degrees(mixAngle(radians(10),radians(350),0.5));").Run())<1e-10);
        Eq(-Math.PI, BrutalScript.Parse("return deltaAngle(0,radians(180));").Run());
    })),
    ("damping composes across ticks and rejects invalid domains", Sync(()=>{
        Eq(7.5d,BrutalScript.Parse("return damp(damp(0,10,2,2),10,2,2);").Run());
        Eq(7.5d,BrutalScript.Parse("return damp(0,10,2,4);").Run());
        Eq(0d,BrutalScript.Parse("return damp(0,10,1,0);").Run());
        foreach (var bad in new[]{"wrap(3,0)","wrap(1,-2)","damp(1,1,0,1)","damp(1,2,1,-1)"})
            Throws<ArgumentOutOfRangeException>(()=>BrutalScript.Parse($"return {bad};").Run());
        Throws<ArgumentException>(()=>BrutalScript.Parse("return inverseLerp(2,2,1);").Run());
        Throws<FormatException>(()=>BrutalScript.Parse("return bezier(0,1,2);"));
    })),
    ("system waves respect read and write conflicts across differently sized worlds", Sync(()=>{
        var plan = new ArchetypeWorld.SystemPipeline()
            .Update<int>("move",(_,n)=>n+1)
            .Update<long>("age",(_,n)=>n+2)
            .Update<long,int>("score",(_,age,position)=>age+position)
            .Update<double,int>("sample",(_,_,position)=>position)
            .Update<int>("reset",(_,_)=>0);
        Eq("move,age|score,sample|reset",string.Join("|",plan.Waves.Select(w=>string.Join(",",w))));
        foreach(int workers in new[]{1,4})
        {
            var world = new ArchetypeWorld(2);
            for(int i=0;i<9;i++)
            {
                var e=world.Create();
                if(i%2==0) world.Set(e,i);
                world.Set(e,10L);
                world.Set(e,-1d);
            }
            plan.Run(world,workers);
            world.VisitOrdered<long>((ArchetypeWorld.Entity e, ref long value)=>{
                bool paired=e.Slot%2==0;
                Eq(paired ? 13L+e.Slot : 12L,value);
                True(world.TryGet(e,out double sampled));
                Eq(paired ? e.Slot+1d : -1d,sampled);
                if(paired) True(world.TryGet(e,out int n) && n==0);
            });
        }
    })),
    ("pipeline rolls back multiple writes on a later script failure and can retry", Sync(()=>{
        var world=new ArchetypeWorld();
        var e=world.Create();
        world.Set(e,7);
        world.Set(e,4d);
        bool fail=true;
        var rule=BrutalScript.Parse("input x;return wrap(12,x);");
        var plan=new ArchetypeWorld.SystemPipeline()
            .Update<int>("one",(_,v)=>v+1)
            .Update<int>("two",(_,v)=>v+1)
            .Update<double,int>("three",(_,_,x)=>rule.Run(fail?0:x));
        Throws<AggregateException>(()=>plan.Run(world,2));
        True(world.TryGet(e,out int i) && i==7);
        True(world.TryGet(e,out double d) && d==4);
        fail=false;
        plan.Run(world,2);
        True(world.TryGet(e,out i) && i==9);
        True(world.TryGet(e,out d) && d==3);
    })),
    ("pipeline cancellation restores prior waves and guards structural edits", Sync(()=>{
        var world=new ArchetypeWorld();
        var e=world.Create();
        world.Set(e,2);
        using var cancel=new CancellationTokenSource();
        var plan=new ArchetypeWorld.SystemPipeline()
            .Update<int>("first",(_,v)=>v*2)
            .Update<int>("cancel",(_,v)=>{cancel.Cancel();return v;});
        Throws<OperationCanceledException>(()=>plan.Run(world,1,cancel.Token));
        True(world.TryGet(e,out int n) && n==2);
        Throws<ArgumentException>(()=>plan.Update<long>("first",(_,v)=>v));
        Throws<ArgumentOutOfRangeException>(()=>plan.Run(world,0));
        var invalid=new ArchetypeWorld.SystemPipeline()
            .Update<int>("illegal",(_,v)=>{world.Set(e,9);return v;});
        Throws<AggregateException>(()=>invalid.Run(world,2));
        world.Destroy(e);
    })),
    ("pipeline retains the highest reader wave and honors filters", Sync(()=>{
        var world=new ArchetypeWorld();
        var entity=world.Create();
        world.Set(entity,3);
        world.Set(entity,1L);
        var plan=new ArchetypeWorld.SystemPipeline()
            .Update<long>("prepare",(_,v)=>v+1)
            .Update<long,int>("late",(_,v,x)=>v+x)
            .Update<float,int>("early",(_,v,x)=>v+x)
            .Update<int>("finish",(_,v)=>v*2,ComponentFilter.All.Without<long>());
        Eq("prepare,early|late|finish",string.Join("|",plan.Waves.Select(w=>string.Join(",",w))));
        plan.Run(world,2);
        True(world.TryGet(entity,out long result) && result==5);
        True(world.TryGet(entity,out int original) && original==3);
    })),
    ("array queries short circuit, preserve order and return numeric predicates", Sync(()=>{
        var script = BrutalScript.Parse("""
            let a = [4,2,0];
            assert(any(a, x: 1/x));
            assert(!all(a, x: x == 2 ? 1/0 : x < 4));
            assert(findIndex(a, x: 1/x > 0.3) == 1);
            assert(findIndex(a, x: x < 0) == -1);
            assert(!any(a, x: x < 0));
            assert(all(a, x: x >= 0));
            assert(countWhere(a, x: x) == 2);
            return fold(a, 1, total, x: total*10 + x);
            """);
        Eq(1420d, script.Run());
    })),
    ("nested queries isolate bindings and evaluate the seed once", Sync(()=>{
        int calls = 0;
        var script = BrutalScript.Parse("""
            let a = [1,2,3];
            let b = [for x in a: countWhere(a, y: y <= x)];
            return fold(b, seed(), s, x: s + fold(a, 0, t, y: t + x*y));
            """, new HostFunction("seed", 0, _ => ++calls));
        Eq(37d, script.Run());
        Eq(1, calls);
        Eq(7d, BrutalScript.Parse("fn any(x)=x;return any(7);").Run());
    })),
    ("query grammar rejects duplicate, missing and leaked bindings", Sync(()=>{
        foreach (var bad in new[] { "any(a,a:a)", "fold(a,0,x,x:x)", "all(a,x:x)+x",
            "fold(a,0,s,v:v)+s", "findIndex(missing,x:x)", "countWhere(a,x x)", "any(1,x:x)" })
            Throws<FormatException>(()=>BrutalScript.Parse($"let a=[1];return {bad};"));
        Throws<InvalidOperationException>(()=>BrutalScript.Parse(
            "let a=[for i in range(101):i];return countWhere(a,x:countWhere(a,y:y>x));").Run());
    })),
    ("query initializers persist real state instead of scratch slots", Sync(()=>{
        const string source = """
            let a = [2,3];
            state n = fold(a, 1, s, v: s*v);
            state b = [countWhere(a, x: x>1),findIndex(a, x: x==3)];
            n += b[0];
            b[1] += n;
            return b[1];
            """;
        var first = BrutalScript.Parse(source).CreateSession();
        Eq(9d,first.Step([]));
        Eq(8d,first.GetState("n"));
        var next = BrutalScript.ParseStepping(source,_=>{}).CreateSession();
        next.Restore(first.Save());
        Eq(19d,next.Step([]));
        Eq(19d,next.GetState("b",1));
    })),
    ("multi-line probes reject missing sites and coalesce repeated lines", Sync(()=>{
        const string source = "let a=2;\n# note\na+=3;\nreturn a;";
        var hits = new List<ScriptPause>();
        Eq(5d,BrutalScript.ParseBreakpoints(source,[4,3,3],hits.Add).Run());
        Eq(2,hits.Count);
        Eq(3,hits[0].Location.Line);
        Eq(5d,hits[1].Variables["a"][0]);
        Throws<ArgumentException>(()=>BrutalScript.ParseBreakpoints(source,[1,2],hits.Add));
        Throws<ArgumentException>(()=>BrutalScript.ParseBreakpoints(source,[],hits.Add));
        Throws<ArgumentOutOfRangeException>(()=>BrutalScript.ParseBreakpoints(source,[0,1],hits.Add));
    })),
    ("statement stepping crosses function frames and skips untaken branches", Sync(()=>{
        var hits = new List<ScriptPause>();
        var script = BrutalScript.ParseStepping("fn inc(x)=x+1;\nlet a=inc(2);\nif(0){a=9;}\nreturn a;",hits.Add);
        Eq(3d,script.Run());
        Eq("2,1,3,4",string.Join(",",hits.Select(h=>h.Location.Line)));
        Eq(2d,hits[1].Variables["x"][0]);
    })),
    ("native priority queue matches a stable reference over mixed operations", Sync(()=>{
        using var q = new NativePriorityQueue<int>(63);
        var expected = new PriorityQueue<int,(long,int)>();
        var random = new Random(183);
        for (int i=0;i<10000;i++)
        {
            if (random.Next(2)==0)
            {
                long priority = random.Next(-3,4);
                bool room = expected.Count < q.Capacity;
                Eq(room,q.TryEnqueue(i,priority));
                if (room) expected.Enqueue(i,(priority,i));
            }
            else
            {
                bool found = expected.TryDequeue(out int item,out var key);
                Eq(found,q.TryPeek(out int peek,out long priority));
                Eq(item,peek);
                Eq(key.Item1,priority);
                Eq(found,q.TryDequeue(out int value,out long removed));
                Eq(item,value);
                Eq(priority,removed);
            }
            Eq(expected.Count,q.Count);
        }
    })),
    ("native priority queue handles extremes, capacity and disposal", Sync(()=>{
        Throws<ArgumentOutOfRangeException>(()=>new NativePriorityQueue<int>(0));
        using var q = new NativePriorityQueue<int>(2);
        True(q.TryEnqueue(1,long.MaxValue));
        True(q.TryEnqueue(2,long.MinValue));
        True(!q.TryEnqueue(3,0));
        True(q.TryDequeue(out int value,out _) && value==2);
        True(q.TryDequeue(out value,out _) && value==1);
        True(!q.TryDequeue(out _,out _));
        q.Dispose();
        Throws<ObjectDisposedException>(()=>q.TryEnqueue(1,0));
        Throws<ObjectDisposedException>(()=>q.TryDequeue(out _,out _));
    })),
    ("else-if evaluates only the selected arm and bounds deep chains", Sync(()=>{
        var p=BrutalScript.Parse("""
            input x;
            if(x<0){ return -1; }
            else if(x==0){return 0;}
            else if(1/x>0){return 1;}
            else {return 2;}
            return 3;
            """);
        Eq(-1d,p.Run(-1));Eq(0d,p.Run(0));Eq(1d,p.Run(2));
        Throws<FormatException>(()=>BrutalScript.Parse(string.Concat(Enumerable.Repeat("if(0){}else ",40))+"{}return 0;"));
        Throws<FormatException>(()=>BrutalScript.Parse("if(0){}else repeat(1){}return 0;"));
    })),
    ("post-test loops run once and handle continue, break and return", Sync(()=>{
        Eq(1d,BrutalScript.Parse("let n=0;do{n+=1;}while(false);return n;").Run());
        Eq(3d,BrutalScript.Parse("let n=0;do{n+=1;continue;}while(n<3);return n;").Run());
        Eq(4d,BrutalScript.Parse("do{break;}while(1/0);return 4;").Run());
        Eq(5d,BrutalScript.Parse("do{return 5;}while(true);return 0;").Run());
        Eq(7d,BrutalScript.Parse("let do=6;do+=1;return do;").Run());
        Throws<InvalidOperationException>(()=>BrutalScript.Parse("do{}while(1);return 0;").Run());
        foreach(string bad in new[]{"do{}while(1)","do{}if(1);","do{let x=1;}while(x);","do{}while(0);state x=1;"})
            Throws<FormatException>(()=>BrutalScript.Parse(bad+"return 0;"));
    })),
    ("line probes snapshot visible state, arrays and loop locals before execution", Sync(()=>{
        var events=new List<ScriptPause>();
        var s=BrutalScript.ParseDebug("""
            input delta;
            state values=[1,2];
            for(i,v in values){
                let n=delta+v;
                values[i]=n;
            }
            return sum(values);
            """,5,pause=>{
                events.Add(pause);
                pause.Variables["values"][0]=999;
            }).CreateSession();
        Eq(5d,s.Step([1]));Eq(9d,s.Step([2]));Eq(4,events.Count);
        Eq(new ScriptLocation("<main>",5,5),events[0].Location);
        Eq(1L,events[2].Tick);Eq(2d,events[0].Variables["n"][0]);
        Eq(1d,events[1].Variables["i"][0]);Eq(2d,events[0].Variables["values"][1]);
        Eq(4d,s.GetState("values"));
    })),
    ("debug sites distinguish expression parameters and same-line statements", Sync(()=>{
        var hits=new List<ScriptPause>();
        var p=BrutalScript.ParseDebug("fn add(x,y=1)=x+y;\nlet a=add(3); return a;",1,hits.Add);
        Eq(4d,p.Run()); Eq("add",hits.Single().Location.Function);
        Eq(3d,hits[0].Variables["x"][0]); Eq(1d,hits[0].Variables["y"][0]);
        True(!hits[0].Variables.ContainsKey("a"));
        hits.Clear();
        Eq(4d,BrutalScript.ParseDebug("let a=4; return a;",1,hits.Add).Run());
        Eq(2,hits.Count);Eq(0,hits[0].Variables.Count);Eq(10,hits[1].Location.Column);
        Throws<ArgumentException>(()=>BrutalScript.ParseDebug("# comment\nreturn 0;",1,hits.Add));
    })),
    ("debug faults retain the original cause, tick and caller statements", Sync(()=>{
        var s=BrutalScript.ParseDebug("""
            input x;
            state n=0;
            fn divide(v)=1/v;
            fn adjust(v){
                if(v==0){return divide(v);}
                return v;
            }
            n+=1;
            return adjust(x);
            """).CreateSession();
        Eq(1d,s.Step([1]));
        try {s.Step([0]);}
        catch(ScriptRuntimeException fault)
        {
            True(fault.InnerException is ArithmeticException);
            Eq(1L,fault.Tick);
            Sequence(new[]{"divide","adjust","<main>"},fault.Frames.Select(f=>f.Function));
            Sequence(new[]{3,5,9},fault.Frames.Select(f=>f.Line));
            Eq(1L,s.Steps);Eq(1d,s.GetState("n"));
            return;
        }
        throw new Exception("Expected a runtime fault.");
    })),
    ("breakpoint failures roll back and checkpoints work across debug modes", Sync(()=>{
        const string source="state n=0;\nn+=1;\nreturn n;";
        var normal=BrutalScript.Parse(source).CreateSession();normal.Step([]);
        bool stop=true;
        var debug=BrutalScript.ParseDebug(source,3,_=>{if(stop)throw new IOException();}).CreateSession();
        debug.Restore(normal.Save());
        Throws<ScriptRuntimeException>(()=>debug.Step([]));
        Eq(1d,debug.GetState("n"));stop=false;Eq(2d,debug.Step([]));
        normal.Restore(debug.Save());Eq(3d,normal.Step([]));
    })),
    ("session clock and random streams advance only on successful steps", Sync(()=>{
        var script=BrutalScript.Parse("""
            input ok;
            fn clock()=tick();
            assert(clock()==tick() && random(7)==random(7));
            assert(chance(1,7) && !chance(0,7));
            assert(every(2)==(tick()%2==0));
            assert(ok);
            return random(7);
            """);
        var s=script.CreateSession();
        double a=s.Step([1]); Eq(script.Run(1),a);
        Throws<InvalidOperationException>(()=>s.Step([0])); Eq(1L,s.Steps);
        double b=s.Step([1]); True(a!=b && b>=0 && b<1);
        s.Reset(); Eq(0L,s.Steps); Eq(a,s.Step([1])); Eq(b,s.Step([1]));
        Eq(4d,BrutalScript.Parse("fn tick()=4;return tick();").Run());
        Eq(7d,BrutalScript.Parse("input tick;return tick+tick();").Run(7));
    })),
    ("clock helpers validate periods, seeds and probabilities", Sync(()=>{
        foreach(string bad in new[]{"every(0)","every(1.5)","random(2.3)","random(2147483648)","chance(-1,0)","chance(1.2,0)"})
            Throws<ArgumentOutOfRangeException>(()=>BrutalScript.Parse("return "+bad+";").Run());
        Throws<FormatException>(()=>BrutalScript.Parse("return tick(1);"));
        True(BrutalScript.Parse("return random(-1);").Run()!=BrutalScript.Parse("return random(1);").Run());
    })),
    ("checkpoints restore state arrays, clock and random values on a new program", Sync(()=>{
        const string source="input x;state a=[for i in range(3): x+i];state n=0;n+=1;a[1]+=random(4);return a[1]+n+tick();";
        var s=BrutalScript.Parse(source).CreateSession();
        Throws<InvalidOperationException>(()=>s.Save());
        s.Step([2]); s.Step([4]); byte[] saved=s.Save();
        var other=BrutalScript.Parse(source).CreateSession();
        other.Restore(saved); Eq(2L,other.Steps); Eq(4d,other.GetState("a",2));
        Sequence(saved,other.Save());
        for(int i=0;i<30;i++) Eq(s.Step([0]),other.Step([0]));
        Sequence(s.Save(),other.Save());
        other.Restore(saved); Eq(2L,other.Steps);
        var clock=BrutalScript.Parse("return tick();").CreateSession();
        clock.Step([]);var bytes=clock.Save();clock.Reset();clock.Restore(bytes);Eq(1d,clock.Step([]));
    })),
    ("checkpoint rejection preserves prior committed state and blocks reentry", Sync(()=>{
        const string source="state a=[0,1];a[0]+=1;return a[0];";
        var s=BrutalScript.Parse(source).CreateSession();s.Step([]);byte[] data=s.Save();s.Step([]);
        var before=s.Save();
        Throws<InvalidDataException>(()=>s.Restore(data[..^1]));
        Throws<InvalidDataException>(()=>BrutalScript.Parse(source+" ").CreateSession().Restore(data));
        Throws<InvalidDataException>(()=>BrutalScript.Parse(source,new HostFunction("ext",0,_=>0)).CreateSession().Restore(data));
        foreach(int offset in new[]{36,52})
        {
            var bad=data.ToArray();bad.AsSpan(offset,8).Fill(255);
            System.Security.Cryptography.SHA256.HashData(bad.AsSpan(0,bad.Length-32),bad.AsSpan(bad.Length-32));
            Throws<InvalidDataException>(()=>s.Restore(bad));
        }
        data[44]^=1;Throws<InvalidDataException>(()=>s.Restore(data)); Sequence(before,s.Save());
        Eq(3d,s.Step([]));
        BrutalScript.Session? nested=null;
        nested=BrutalScript.Parse("return call();",new HostFunction("call",0,_=>nested!.Save().Length)).CreateSession();
        Throws<InvalidOperationException>(()=>nested.Step([]));
    })),
    ("snapshot receipt window handles gaps, old ticks and malformed packets", Sync(()=>{
        var empty=new SnapshotReceipt(); True(!empty.Contains(0));
        Throws<InvalidOperationException>(()=>empty.Encode());
        var r=empty.Record(0).Record(63).Record(4).Record(4);
        True(r.Contains(0)&&r.Contains(4)&&!r.Contains(5)&&!r.Contains(64));
        True(SnapshotReceipt.TryDecode(r.Encode(),out var decoded));Eq(r,decoded);
        r=r.Record(64).Record(0);True(!r.Contains(0)&&r.Contains(4));
        r=r.Record(ulong.MaxValue);Eq(1UL,r.Mask);
        var bytes=empty.Record(0).Encode(); bytes[12]=3;
        True(!SnapshotReceipt.TryDecode(bytes,out _));
        bytes[12]=0;True(!SnapshotReceipt.TryDecode(bytes,out _));
        True(!SnapshotReceipt.TryDecode(bytes[..19],out _));
    })),
    ("loopback receipts acknowledge duplicates and reordered snapshots without redelivery", async ()=>{
        using var a=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        using var b=new SnapshotChannel(new(System.Net.IPAddress.Loopback,0));
        a.Connect(b.LocalEndpoint); b.Connect(a.LocalEndpoint);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        foreach(ulong tick in new ulong[]{8,8,7,10})a.Send(tick,[]);
        Eq(8UL,(await b.ReceiveEventAsync(true,timeout.Token)).Update!.Value.Tick);
        Eq(10UL,(await b.ReceiveEventAsync(true,timeout.Token)).Update!.Value.Tick);
        for(int i=0;i<4;i++)
        {
            var ack=(await a.ReceiveEventAsync(true,timeout.Token)).Receipt!.Value;
            True(ack.Contains(8));Eq(i>=2,ack.Contains(7));Eq(i==3,ack.Contains(10));True(!ack.Contains(9));
        }
        b.Connect(a.LocalEndpoint);Eq(0UL,b.Received.Mask);
    }),
    ("array comprehensions map values, bind locally and preserve state boundaries", Sync(()=>{
        var s=BrutalScript.Parse("""
            input x;
            state first=[for i in range(4): x+i];
            let copy=[for item in first: item*2];
            let i=0;
            for(k in range(len(copy))){i+=copy[k];}
            return i;
            """).CreateSession();
        Eq(20d,s.Step([1])); Eq(20d,s.Step([99])); Eq(4d,s.GetState("first",3));
        Throws<ArgumentOutOfRangeException>(()=>s.GetState("first",4));
        s.Reset(); Eq(28d,s.Step([2]));
        Eq(14d,BrutalScript.Parse("fn f(x){const a=[for i in range(3): (i+x)*(i+x)];return sum(a);}return f(1);").Run());
        Eq(3d,BrutalScript.Parse("let a=[floor(3.5)];return a[0];").Run());
    })),
    ("comprehensions enforce lengths, binding rules and shared loop budget", Sync(()=>{
        foreach(string bad in new[]{"range(0)","range(1.5)","range(10001)","range(n)","missing"})
            Throws<FormatException>(()=>BrutalScript.Parse("let a=[for i in "+bad+": i];return 0;"));
        Throws<FormatException>(()=>BrutalScript.Parse("let a=[for i in range(2): i];return i;"));
        Throws<FormatException>(()=>BrutalScript.Parse("const a=[for i in range(2): i];a[0]=3;return 0;"));
        Throws<InvalidOperationException>(()=>BrutalScript.Parse("repeat(2){let a=[for i in range(5000): i];}return 0;").Run());
    })),
    ("normalized sampling clamps, wraps and interpolates in linear light", Sync(()=>{
        var sample=BrutalScript.Parse("input t;let a=[0,10,30];return sample(a,t);");
        Eq(0d,sample.Run(-1)); Eq(5d,sample.Run(.25)); Eq(20d,sample.Run(.75)); Eq(30d,sample.Run(2));
        var loop=BrutalScript.Parse("input t;let a=[0,10,20,30];return sampleLoop(a,t);");
        Eq(15d,loop.Run(-.125)); Eq(15d,loop.Run(.875)); Eq(0d,loop.Run(1));
        Eq(7d,BrutalScript.Parse("let a=[7];return sampleLoop(a,-.34);").Run());
        Eq((double)0xBCBCBCFFu,BrutalScript.Parse("let a=[0xFF,0xFFFFFFFF];return gradient(a,.5);").Run());
        Eq((double)0xFF000080u,BrutalScript.Parse("let a=[0xFF0000FF,0x0000FF00];return gradient(a,.5);").Run());
        Eq(8d,BrutalScript.Parse("fn sample(x)=x;return sample(8);").Run());
    })),
    ("OBT preserves every mip, encoding, build key and stream position", Sync(()=>{
        byte[] pixels=new byte[7*5*4];new Random(93).NextBytes(pixels);
        byte[] key=new byte[32];key[0]=5;
        foreach(var image in new[]{new TextureData(7,5,pixels,true).WithMipmaps(),new TextureData(7,5,pixels),TextureData.Solid(1,2,3)})
        {
            using var data=new MemoryStream();
            string digest=TextureArchive.Write(data,image,key);
            Eq(image.ByteLength+80L,data.Length);
            TextureArchive.Write(data,image); data.Position=0;
            var restored=TextureArchive.Read(data,key);
            Eq(image.MipCount,restored.MipCount); Eq(image.ByteLength+80L,data.Position);
            for(int i=0;i<image.MipCount;i++)
            {
                var a=image.GetMipLevel(i);var b=restored.GetMipLevel(i);
                Eq(a.Width,b.Width);Eq(a.Height,b.Height);Eq(a.IsSrgb,b.IsSrgb);
                Sequence(a.Rgba.ToArray(),b.Rgba.ToArray());
            }
            Eq(image.Width,TextureArchive.Read(data).Width);
            using var second=new MemoryStream();
            Eq(digest,TextureArchive.Write(second,restored,key));
        }
    })),
    ("OBT rejects malformed headers, stale keys and damaged payloads", Sync(()=>{
        using var stream=new MemoryStream();
        TextureArchive.Write(stream,TextureData.Checker(8,1).WithMipmaps());
        byte[] encoded=stream.ToArray();
        foreach(int index in new[]{0,4,9,12,13,14,15,32,48,encoded.Length-1})
        {
            byte[] bad=encoded.ToArray();bad[index]^=128;
            Throws<InvalidDataException>(()=>TextureArchive.Read(new MemoryStream(bad)));
        }
        byte[] key=new byte[32];key[0]=1;
        Throws<InvalidDataException>(()=>TextureArchive.Read(new MemoryStream(encoded),key));
        Throws<ArgumentException>(()=>TextureArchive.Read(new MemoryStream(encoded),new byte[4]));
        Throws<EndOfStreamException>(()=>TextureArchive.Read(new MemoryStream(encoded[..^1])));
    })),
    ("script defaults and named arguments work in both function forms", Sync(()=>{
        var p=BrutalScript.Parse("""
            fn blend(a,b=2,c=-1e1) = a+b+c;
            fn choose(flag=true, color=0xFF) {
                if(flag){ return color; }
                return 0;
            }
            assert(blend(1)==-7);
            assert(blend(1,c:4)==7);
            assert(blend(c:2,b:4,a:1)==7);
            assert(choose()==255 && choose(flag:false)==0);
            return choose(color:blend(2,3,c:5));
            """);
        Eq(10d,p.Run());
        Eq(2d,BrutalScript.Parse("fn f(x,y=1)=x+y;let a=1;return f(a ? a : 0);").Run());
    })),
    ("named calls preserve expression order and optional slots across runs", Sync(()=>{
        int calls=0;
        var p=BrutalScript.Parse("fn f(x,y,z=5)=100*x+10*y+z;return f(y:next(),x:next());",
            new HostFunction("next",0,_=>++calls));
        Eq(215d,p.Run()); Eq(435d,p.Run()); Eq(4,calls);
        Eq(10d,BrutalScript.Parse("fn f(a,b,c,d,e,f0,g,h,i=9)=a+i;return f(1,2,3,4,5,6,7,8);").Run());
    })),
    ("script call errors are caught at parse time", Sync(()=>{
        foreach(string call in new[]{"f()","f(1,2,3)","f(1,x:2)","f(x:1,x:2)","f(y:2,1)","f(1,z:2)","f(y:2)","f(X:1)"})
            Throws<FormatException>(()=>BrutalScript.Parse("fn f(x,y=2)=x+y;return "+call+";"));
        foreach(string invalid in new[]{"fn f(x=1,y)=x;","fn f(x=unknown)=x;","fn f(x=1+2)=x;","fn f(x=1e999)=x;"})
            Throws<FormatException>(()=>BrutalScript.Parse(invalid+"return 0;"));
        Throws<FormatException>(()=>BrutalScript.Parse("return abs(x:1);"));
    })),
    ("height fields sample endpoints, orient faces upward and reject invalid heights", Sync(()=>{
        int calls=0;
        var mesh=HeightField.Build(3,2,(u,v)=>{calls++;return u+2*v;});
        Eq(6,calls); Eq(12,mesh.Indices.Length);
        Eq(new Vector3(-1,0,-1),mesh.Vertices[0].Position);
        Eq(new Vector3(1,3,1),mesh.Vertices[^1].Position);
        Eq(Vector2.One,mesh.Vertices[^1].UV);
        foreach(var vertex in mesh.Vertices)
            Near(1,Vector3.Dot(Vector3.Normalize(new(-.5f,1,-1)),vertex.Normal));
        Throws<ArgumentOutOfRangeException>(()=>HeightField.Build(1,4,(_,_)=>0));
        Throws<ArgumentException>(()=>HeightField.Build(2,2,(_,_)=>float.NaN));
    })),
    ("OBM round trips exactly and leaves consecutive archives readable", Sync(()=>{
        var mesh=HeightField.Build(6,9,(u,v)=>MathF.Sin(u*2)*v);
        using var data=new MemoryStream();
        string digest=MeshArchive.Write(data,mesh);
        long size=data.Length;
        Eq(48L+32*mesh.Vertices.Length+4*mesh.Indices.Length,size);
        MeshArchive.Write(data,MeshData.Cube()); data.Position=0;
        var copy=MeshArchive.Read(data);
        Eq(size,data.Position); Eq(24,MeshArchive.Read(data).Vertices.Length);
        Sequence(mesh.Vertices.ToArray(),copy.Vertices.ToArray());
        Sequence(mesh.Indices.ToArray(),copy.Indices.ToArray());
        using var second=new MemoryStream();
        Eq(digest,MeshArchive.Write(second,copy));
        Sequence(data.ToArray().Take((int)size),second.ToArray());
    })),
    ("OBM rejects bad versions, lengths, digests and rehashed invalid geometry", Sync(()=>{
        using var data=new MemoryStream();
        MeshArchive.Write(data,MeshData.Quad());
        byte[] bytes=data.ToArray();
        foreach(int i in new[]{0,4,11,18,bytes.Length-1})
        {
            var bad=bytes.ToArray(); bad[i]^=128;
            Throws<InvalidDataException>(()=>MeshArchive.Read(new MemoryStream(bad)));
        }
        Throws<EndOfStreamException>(()=>MeshArchive.Read(new MemoryStream(bytes[..^1])));
        foreach(int offset in new[]{16,28,bytes.Length-36})
        {
            var bad=bytes.ToArray();
            bad.AsSpan(offset,4).Fill(255);
            System.Security.Cryptography.SHA256.HashData(bad.AsSpan(0,bad.Length-32),bad.AsSpan(bad.Length-32));
            Throws<InvalidDataException>(()=>MeshArchive.Read(new MemoryStream(bad)));
        }
    })),
    ("array loops read live values, scope bindings and support control flow", Sync(()=>{
        var p=BrutalScript.Parse("""
            let values=[2,3,4,5];
            let total=0;
            for (i, v in values) {
                if (i==0) { values[1]=7; continue; }
                if (i==3) { break; }
                total+=i*v;
            }
            for (v in values) { total+=v; }
            return total;
            """);
        Eq(33d,p.Run());
        Eq(6d,BrutalScript.Parse("fn f(){let a=[1,6];for(v in a){if(v>3){return v;}}return 0;}return f();").Run());
        Eq(9d,BrutalScript.Parse("let range=[9];for(v in range){return v;}return 0;").Run());
    })),
    ("array loops reject invalid bindings and share the iteration budget", Sync(()=>{
        foreach(string statement in new[]{"for(i,i in a){}","for(i,v in range(0,2)){}",
            "for(i,v in a){i=2;}","for(v in a){v+=1;}","for(v in a){}let b=v;",
            "for(a in a){}","for(v in missing){}","let n=1;for(v in n){}"})
            Throws<FormatException>(()=>BrutalScript.Parse("let a=[1];"+statement+"return 0;"));
        Throws<InvalidOperationException>(()=>BrutalScript.Parse("let a=[1,2];repeat(3334){for(v in a){}}return 0;").Run());
    })),
    ("array searches evaluate targets once and preserve host overrides", Sync(()=>{
        int calls=0;
        var p=BrutalScript.Parse("""
            const a=[-1,2,2,0];
            assert(contains(a,2) && !contains(a,4));
            assert(indexOf(a,2)==1 && indexOf(a,8)==-1);
            assert(countOf(a,9)==0);
            return countOf(a,target());
            """,new HostFunction("target",0,_=>{calls++;return 2;}));
        Eq(2d,p.Run()); Eq(1,calls);
        Eq(3d,BrutalScript.Parse("return contains(3);",new HostFunction("contains",1,a=>a[0])).Run());
        Throws<FormatException>(()=>BrutalScript.Parse("let a=[0];return countOf(a);"));
    })),
    ("ordered ECS iteration survives migration, filtering and slot recycling", Sync(()=>{
        var w=new ArchetypeWorld(2);
        var ids=Enumerable.Range(0,8).Select(_=>w.Create()).ToArray();
        foreach(var e in ids.Reverse()) w.Set(e,e.Slot);
        w.Set(ids[2],true); w.Set(ids[6],true); w.Set(ids[1],1f);
        w.Destroy(ids[3]); var replacement=w.Create(); w.Set(replacement,30);
        var seen=new List<ArchetypeWorld.Entity>();
        w.VisitOrdered<int>((ArchetypeWorld.Entity e,ref int n)=>{
            seen.Add(e); n+=1; Throws<InvalidOperationException>(()=>w.Destroy(e));
        }, ComponentFilter.All.Without<bool>());
        Sequence(new[]{0,1,3,4,5,7},seen.Select(e=>e.Slot).ToArray());
        Eq(replacement,seen[2]); True(w.TryGet<int>(replacement,out int n)&&n==31);
        Throws<IOException>(()=>w.VisitOrdered<int>((ArchetypeWorld.Entity e,ref int value)=>throw new IOException()));
        w.Destroy(replacement);
    })),
    ("parallel transforms read old values and match across worker limits", Sync(()=>{
        foreach(int workers in new[]{1,4})
        {
            var w=new ArchetypeWorld(3);
            var ids=Enumerable.Range(0,100).Select(_=>w.Create()).ToArray();
            foreach(var e in ids){w.Set(e,e.Slot);if(e.Slot%3==0)w.Set(e,true);}
            int changed=w.TransformParallel<int>((e,n)=>{
                True(w.TryGet<int>(ids[(e.Slot+99)%100],out int previous));
                return previous+n;
            },workers,ComponentFilter.All.With<bool>());
            Eq(34,changed);
            foreach(var e in ids)
            {
                True(w.TryGet<int>(e,out int n));
                Eq(e.Slot+(e.Slot%3==0?(e.Slot+99)%100:0),n);
            }
            Eq(0,w.TransformParallel<double>((_,n)=>n,workers));
        }
    })),
    ("parallel failures and cancellation discard staged writes and unlock world", Sync(()=>{
        var w=new ArchetypeWorld(2);
        var ids=Enumerable.Range(0,32).Select(_=>w.Create()).ToArray();
        foreach(var e in ids)w.Set(e,7);
        Throws<ArgumentOutOfRangeException>(()=>w.TransformParallel<int>((_,n)=>n,0));
        Throws<AggregateException>(()=>w.TransformParallel<int>((e,n)=>e.Slot==15?throw new IOException():8,4));
        Throws<AggregateException>(()=>w.TransformParallel<int>((e,n)=>{w.Set(e,3);return 1;},2));
        Throws<AggregateException>(()=>w.TransformParallel<int>((e,n)=>{w.Destroy(e);return 1;},2));
        using var cts=new CancellationTokenSource();
        Throws<OperationCanceledException>(()=>w.TransformParallel<int>((e,n)=>{cts.Cancel();return 1;},2,cancellationToken:cts.Token));
        foreach(var e in ids)True(w.TryGet<int>(e,out int v)&&v==7);
        Eq(32,w.TransformParallel<int>((e,n)=>n+1,2)); w.Destroy(ids[0]);
    })),
    ("hex literals and RGBA channels round trip through numeric scripts", Sync(()=>{
        Eq((double)uint.MaxValue,BrutalScript.Parse("return 0Xffffffff;").Run());
        Eq(1d,BrutalScript.Parse("return match(0xAF){175:1,_:0};").Run());
        Eq(1d,BrutalScript.Parse("return match(-15){-0xf:1,_:0};").Run());
        Eq(1d,BrutalScript.Parse("""
            let c=0x12Ab34CD;
            assert(rgb(18,171,52)==0x12AB34FF);
            return rgba(red(c),green(c),blue(c),alpha(c))==c;
            """).Run());
        Eq(9d,BrutalScript.Parse("fn red(x)=x;return red(9);").Run());
        foreach(string literal in new[]{"0x","0xzz","0x123456789","0xAB.1"})
            Throws<FormatException>(()=>BrutalScript.Parse("return "+literal+";"));
    })),
    ("linear light blends handle alpha and reject invalid inputs", Sync(()=>{
        Eq((double)0xBCBCBCFFu,BrutalScript.Parse("return mixColor(0x000000FF,0xFFFFFFFF,.5);").Run());
        Eq((double)0xFF000080u,BrutalScript.Parse("return mixColor(0xFF0000FF,0x0000FF00,.5);").Run());
        Eq((double)0xBCBCBCFFu,BrutalScript.Parse("return over(0xFFFFFF80,0x000000FF);").Run());
        Eq(0d,BrutalScript.Parse("return over(0xFF000000,0x12345600);").Run());
        Near(.21586f,(float)BrutalScript.Parse("return luminance(0x808080FF);").Run());
        foreach(string bad in new[]{"rgb(1,2,256)","rgba(1,2,3,.5)","red(-1)","alpha(4294967296)","mixColor(0,0,2)"})
            Throws<ArgumentOutOfRangeException>(()=>BrutalScript.Parse("return "+bad+";").Run());
    })),
    ("sRGB mipmaps agree with script interpolation and preserve PNG color space", Sync(()=>{
        byte[] pixels=[0,0,0,255,255,255,255,255];
        var original=new TextureData(2,1,pixels,true).WithMipmaps();
        var reduced=original.GetMipLevel(1);
        True(reduced.IsSrgb);
        Sequence(new byte[]{188,188,188,255},reduced.Rgba.ToArray());
        Eq((byte)128,new TextureData(2,1,pixels).WithMipmaps().GetMipLevel(1).Rgba[0]);
        var mix=BrutalScript.Parse("input a;input b;return mixColor(a,b,.5);");
        var random=new Random(27);
        for(int i=0;i<128;i++)
        {
            random.NextBytes(pixels);
            var level=new TextureData(2,1,pixels,true).WithMipmaps().GetMipLevel(1);
            double result=mix.Run(System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(pixels),
                System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(pixels.AsSpan(4)));
            Eq(result,(double)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(level.Rgba));
        }
        foreach(var texture in new[]{original,reduced,TextureData.Solid(42,0,1)})
        {
            using var stream=new MemoryStream();
            SceneAssetLoader.WritePng(stream,texture); stream.Position=0;
            var copy=SceneAssetLoader.ReadPng(stream);
            Eq(texture.IsSrgb,copy.IsSrgb);
            Sequence(texture.Rgba.ToArray(),copy.Rgba.ToArray());
        }
    })),
    ("PNG rejects duplicate and misplaced sRGB declarations with valid CRCs", Sync(()=>{
        using var stream=new MemoryStream();
        SceneAssetLoader.WritePng(stream,new TextureData(1,1,[128,0,255,255],true));
        byte[] png=stream.ToArray();
        // Signature + IHDR occupy 33 bytes. The one-byte sRGB chunk occupies 13.
        byte[] tag=png[33..46];
        True(tag.AsSpan(4,4).SequenceEqual("sRGB"u8));
        byte[] duplicate=[..png[..33],..tag,..png[33..]];
        byte[] late=[..png[..33],..png[46..^12],..tag,..png[^12..]];
        Throws<FormatException>(()=>SceneAssetLoader.ReadPng(new MemoryStream(duplicate)));
        Throws<FormatException>(()=>SceneAssetLoader.ReadPng(new MemoryStream(late)));
    })),
    ("pattern functions clamp, interpolate and respect existing declarations", Sync(()=>{
        Eq(.75,BrutalScript.Parse("return fract(-1.25);").Run());
        Eq(1d,BrutalScript.Parse("return saturate(-1)+saturate(4);").Run());
        Eq(1d,BrutalScript.Parse("return step(1,1)+step(1,.5);").Run());
        Eq(.15625,BrutalScript.Parse("return smoothstep(2,6,3);").Run());
        Eq(.5,BrutalScript.Parse("return smoothstep(-1e308,1e308,0);").Run());
        Throws<ArgumentException>(()=>BrutalScript.Parse("return smoothstep(1,1,1);").Run());
        Eq(7d,BrutalScript.Parse("fn step(x)=x+1;return step(6);").Run());
    })),
    ("value noise is bounded, smooth at lattice edges and periodic", Sync(()=>{
        var p=BrutalScript.Parse("input x;input y;return noise2(x,y);");
        Eq(p.Run(-.25,3.5),p.Run(65535.75,3.5));
        Eq(p.Run(1,-4),p.Run(1,65532));
        True(Math.Abs(p.Run(1-1e-6,4)-p.Run(1+1e-6,4))<1e-9);
        True(p.Run(0,0)!=p.Run(1,0));
        for(int i=-100;i<=100;i++) True(p.Run(i*.13,i*.03) is >=0 and <=1);
    })),
    ("mips include odd edges and retain immutable source pixels", Sync(()=>{
        var input=new TextureData(5,1,[0,0,0,255,0,0,0,255,100,0,0,255,200,0,0,255,200,0,0,255]);
        var image=input.WithMipmaps();
        Eq(1,input.MipCount); Eq(3,image.MipCount); Eq(32,image.ByteLength);
        Eq(2,image.GetMipLevel(1).Width); Eq(1,image.GetMipLevel(1).Height);
        Sequence(new byte[]{20,0,0,255,180,0,0,255},image.GetMipLevel(1).Rgba.ToArray());
        Eq((byte)100,image.GetMipLevel(2).Rgba[0]);
        True(ReferenceEquals(image,image.WithMipmaps()));
        Throws<ArgumentOutOfRangeException>(()=>image.GetMipLevel(3));
        Throws<ArgumentOutOfRangeException>(()=>image.GetMipLevel(-1));
    })),
    ("mip filters weight color by alpha and handle one-pixel columns", Sync(()=>{
        var image=new TextureData(1,3,[255,0,0,0,0,255,0,255,0,0,255,0]).WithMipmaps();
        Sequence(new byte[]{0,255,0,85},image.GetMipLevel(1).Rgba.ToArray());
        var blank=new TextureData(2,1,[1,2,3,0,4,5,6,0]).WithMipmaps();
        Sequence(new byte[4],blank.GetMipLevel(1).Rgba.ToArray());
    })),
    ("array reductions read live state and choose the first tied index", Sync(()=>{
        var s=BrutalScript.Parse("""
            input x;
            state a=[-4,2,2,-4];
            a[0]=x;
            assert(minOf(a)==-4);
            assert(maxOf(a)==2);
            assert(mean(a)==sum(a)/len(a));
            return 10*argmin(a)+argmax(a);
            """).CreateSession();
        Eq(1d,s.Step([-4])); Eq(30d,s.Step([2]));
        Eq(-2d,BrutalScript.Parse("const a=[-2]; return mean(a)+argmax(a);").Run());
        Eq(6d,BrutalScript.Parse("fn f(x){let a=[x,2];return sum(a);} return f(4);").Run());
    })),
    ("reductions validate arrays, preserve old bindings and limit calls", Sync(()=>{
        foreach(string bad in new[]{"let a=1;return sum(a);","return mean(missing);",
            "let a=[1];return argmax(a[0]);","let a=[1];fn f(a)=sum(a);return f(2);"})
            Throws<FormatException>(()=>BrutalScript.Parse(bad));
        Eq(3d,BrutalScript.Parse("fn sum(x)=x+1;return sum(2);").Run());
        Throws<ArithmeticException>(()=>BrutalScript.Parse("let a=[1e308,1e308];return sum(a);").Run());
        Throws<InvalidOperationException>(()=>BrutalScript.Parse("let a=[1];repeat(5001){let x=sum(a)+mean(a);}return 0;").Run());
    })),
    ("paragraph wrapping preserves hard breaks and Unicode scalars", Sync(()=>{
        var set=new GlyphSet(new(){
            [new('A')]=new(1,1,0,1,3,[255]), [new(' ')]=new(0,0,0,0,1,[]),
            [new(0x1F331)]=new(1,1,0,1,4,[255])
        },8);
        var layout=set.Layout("  A   A A\r\n\n\U0001F331\U0001F331\r",7,9,TextAlignment.Right);
        Eq(6,layout.Lines.Count); Eq(54,layout.Height);
        Eq(new TextLine("A A",7,0,0),layout.Lines[0]);
        Eq(new TextLine("A",3,4,9),layout.Lines[1]);
        Eq("",layout.Lines[2].Text); Eq("\U0001F331",layout.Lines[3].Text);
        Eq("",layout.Lines[5].Text);
        Eq(4,set.Layout("\U0001F331",1,8).Lines.Single().Width);
        Throws<ArgumentOutOfRangeException>(()=>set.Layout("A",0,8));
        Throws<ArgumentException>(()=>set.Layout("B",8,8));
    })),
    ("pair adjustments agree across measure, wrap and pixel placement", Sync(()=>{
        var set=new GlyphSet(new(){[new('A')]=new(1,1,0,1,4,[255]),[new('V')]=new(1,1,0,1,4,[255])},
            8,new(){[(new('A'),new('V'))]=-2});
        Eq(6,set.Measure("AV")); Eq(8,set.Measure("VA"));
        Eq(2,set.Layout("AV",5,4).Lines.Count);
        var layout=set.Layout("AV\nA",8,4,TextAlignment.Center);
        Eq(new TextLine("AV",6,1,0),layout.Lines[0]);
        byte[] pixels=new byte[8*5*4];
        layout.Draw(pixels,8,5,0,1,0xffffffff);
        foreach(int i in new[]{1,3,34}) Eq((byte)255,pixels[i*4+3]);
        Eq(12,pixels.Count(v=>v==255));
    })),
    ("geometry helpers rotate vectors and preserve signed orientation", Sync(()=>{
        Eq(11d,BrutalScript.Parse("return dot2(1,2,3,4);").Run());
        Eq(-2d,BrutalScript.Parse("return cross2(1,2,3,4);").Run());
        Eq(5d,BrutalScript.Parse("return distance2(2,-1,5,3);").Run());
        Near(-3,(float)BrutalScript.Parse("return rotateX(2,3,radians(90));").Run());
        Near(2,(float)BrutalScript.Parse("return rotateY(2,3,radians(90));").Run());
        Near(45,(float)BrutalScript.Parse("return degrees(atan2(1,1));").Run());
    })),
    ("geometry arguments run once in order and allow legacy overrides", Sync(()=>{
        int count=0;
        var p=BrutalScript.Parse("return dot2(next(),next(),next(),next());",new HostFunction("next",0,_=>++count));
        Eq(11d,p.Run()); Eq(4,count);
        Eq(7d,BrutalScript.Parse("fn dot2(x)=x; return dot2(7);").Run());
        Eq(8d,BrutalScript.Parse("return radians();",new HostFunction("radians",0,_=>8)).Run());
        Throws<FormatException>(()=>BrutalScript.Parse("return dot2(1,2,3);"));
        Throws<ArithmeticException>(()=>BrutalScript.Parse("return cross2(1e308,0,0,2);").Run());
    })),
    ("circle casts choose closest static obstacle and ignore separating contacts", Sync(()=>{
        var w=new RigidWorld2D();
        w.AddCircle(new(new(1,0)),.1f);
        w.AddBox(new(new(6,0)),new(.1f,3),0);
        int near=w.AddCircle(new(new(4,0)),1,0);
        var hit=w.CastCircle(default,.5f,new(10,0))!.Value;
        Eq(near,hit.Obstacle); Near(.25f,hit.Fraction); Near(-1,hit.Normal.X);
        True(w.CastCircle(hit.Center,.5f,new(-1,0)) is null);
        True(w.CastCircle(default,.5f,default) is null);
        Near(0,w.CastCircle(hit.Center,.5f,new(1,0))!.Value.Fraction);
        Near(1,w.CastCircle(default,.5f,new(2.5f,0))!.Value.Fraction);
    })),
    ("circle casts resolve rounded corners and rotated faces", Sync(()=>{
        var w=new RigidWorld2D();
        w.AddBox(default,new(2),0);
        True(w.CastCircle(new(-3,1.4f),.5f,new(1.6f,0)) is null);
        var hit=w.CastCircle(new(-3,1.4f),.5f,new(4,0))!.Value;
        Near(-1.3f,hit.Center.X); Near(-.6f,hit.Normal.X); Near(.8f,hit.Normal.Y);
        var tilted=new RigidWorld2D();
        tilted.AddBox(new(default,default,MathF.PI/4),new(.2f,6),0);
        var n=Vector2.Normalize(Vector2.One);
        var face=tilted.CastCircle(-3*n,.4f,5*n)!.Value;
        Near(.5f,face.Fraction); Near(-1,Vector2.Dot(face.Normal,n));
    })),
    ("continuous disk crosses a full wall width between samples and rebounds", Sync(()=>{
        var w=new RigidWorld2D();
        int disk=w.AddCircle(new(default,new(100,0)),.25f,1,0,1);
        int wall=w.AddBox(new(new(5,0)),new(.1f,6),0,0,1);
        w.SetContinuous(disk);
        w.Step(.1f,default);
        var hit=w.Impacts.Single();
        Eq(wall,hit.Obstacle); Near(.047f,hit.Time); Near(4.95f,hit.Point.X);
        Near(-100,w[disk].Velocity.X); Near(-.6f,w[disk].Position.X); Near(200,hit.NormalImpulse);
        w.Step(.1f,default); Eq(0,w.Impacts.Count);
    })),
    ("continuous contacts handle repeated hits and bound extreme traversal", Sync(()=>{
        var w=new RigidWorld2D();
        w.AddBox(new(new(-1.5f,0)),new(1,4),0,0,1);
        w.AddBox(new(new(1.5f,0)),new(1,4),0,0,1);
        int disk=w.AddCircle(new(default,new(10,0)),.25f,1,0,1);
        w.SetContinuous(disk); w.Step(.3f,default);
        Eq(2,w.Impacts.Count); Near(0,w[disk].Position.X); True(!w.SweepLimitReached);
        w.Step(5,default); True(w.SweepLimitReached); Eq(16,w.Impacts.Count);
        True(Math.Abs(w[disk].Position.X)<=.751f);
        w.SetContinuous(disk,false); w.Step(.5f,default);
        True(!w.SweepLimitReached); Eq(0,w.Impacts.Count);
    })),
    ("inelastic swept contacts slide along tilted walls without stalling", Sync(()=>{
        for(int i=1;i<45;i++)
        {
            float angle=i*.03f;
            var n=new Vector2(MathF.Cos(angle),MathF.Sin(angle));
            var tangent=new Vector2(-n.Y,n.X);
            var w=new RigidWorld2D();
            w.AddBox(new(default,default,angle),new(.1f,20),0,0);
            int disk=w.AddCircle(new(-2*n,30*n+5*tangent),.2f,1,0);
            w.SetContinuous(disk); w.Step(.2f,default);
            True(!w.SweepLimitReached); Eq(1,w.Impacts.Count);
            Near(1,Vector2.Dot(w[disk].Position,tangent));
            Near(0,Vector2.Dot(w[disk].Velocity,n));
        }
    })),
    ("sweep validation rejects unsupported bodies and invalid vectors", Sync(()=>{
        var w=new RigidWorld2D();
        Throws<ArgumentException>(()=>w.SetContinuous(w.AddBox(default,new(1))));
        Throws<ArgumentException>(()=>w.SetContinuous(w.AddCircle(default,1,0)));
        Throws<ArgumentOutOfRangeException>(()=>w.CastCircle(default,0,new(1)));
        Throws<ArgumentException>(()=>w.CastCircle(default,1,new(float.NaN,0)));
    })),
    ("match selects once and evaluates only the chosen expression", Sync(()=>{
        int calls=0;
        var p=BrutalScript.Parse("""
            input x;
            return match(read(x)) { -1e1: 4, +.5: match(x) { .5: 9, _: 1/0 }, _: 1/x };
            """,new HostFunction("read",1,a=>{calls++;return a[0];}));
        Eq(4d,p.Run(-10)); Eq(9d,p.Run(.5)); Eq(.25,p.Run(4)); Eq(3,calls);
        Throws<ArithmeticException>(()=>p.Run(0));
        Eq(2d,BrutalScript.Parse("fn match(x)=x+1; return match(1);").Run());
    })),
    ("match rejects duplicate numeric keys and incomplete arms", Sync(()=>{
        foreach(string arms in new[]{"0:2,-0:3,_:0","1:2","x:2,_:0","_:0,1:2","1e999:2,_:0"})
            Throws<FormatException>(()=>BrutalScript.Parse("return match(0){"+arms+"};"));
    })),
    ("traces preserve source lines and rollback on callback failure", Sync(()=>{
        var s=BrutalScript.Parse("""
            state n=0;
            n+=1;
            trace("tick \"A\" #1",n);
            return n;
            """).CreateSession();
        var log=new List<ScriptTrace>();
        Eq(1d,s.Step([],log.Add)); Eq(new ScriptTrace(3,"tick \"A\" #1",1),log.Single());
        Throws<IOException>(()=>s.Step([],_=>throw new IOException()));
        Eq(1d,s.GetState("n")); Eq(2d,s.Step([]));
    })),
    ("diagnostics validate strings, values and per-run trace budget", Sync(()=>{
        foreach(string label in new[]{"bad\\t","unclosed\"","two\nlines",new string('x',257)})
            Throws<FormatException>(()=>BrutalScript.Parse("trace(\""+label+"\",1); return 0;"));
        Throws<ArithmeticException>(()=>BrutalScript.Parse("trace(\"x\",1/0); return 0;").Run());
        var p=BrutalScript.Parse("repeat(5001){trace(\"a\",1);trace(\"b\",2);} return 0;");
        int count=0;
        Throws<InvalidOperationException>(()=>p.RunTraced([],_=>count++));
        Eq(10000,count);
        try { BrutalScript.Parse("\nassert(0,\"bad tick\"); return 0;").Run(); }
        catch(InvalidOperationException e){ Eq("Assertion failed at line 2: bad tick",e.Message); return; }
        throw new Exception("Expected assertion failure.");
    })),
    ("fixed distance stays bounded under gravity and releases", Sync(()=>{
        var w=new RigidWorld2D();
        int a=w.AddCircle(default,.1f,0), b=w.AddCircle(new(new(0,-2),new(3,0)),.1f);
        int id=w.AddDistanceJoint(a,b,2);
        for(int i=0;i<720;i++){w.Step(1f/120,new(0,-9.81f)); Near(0,w.GetDistanceJoint(id).Error);}
        Eq(Vector2.Zero,w[a].Position);
        True(w.RemoveDistanceJoint(id)); True(!w.RemoveDistanceJoint(id));
        Throws<KeyNotFoundException>(()=>w.GetDistanceJoint(id));
        w.ApplyImpulse(b,new(10,0)); w.Step(1,default);
        True(w[b].Position.Length()>3);
    })),
    ("distance constraints conserve linear momentum and separate coincident anchors", Sync(()=>{
        var w=new RigidWorld2D();
        int a=w.AddCircle(default,.1f), b=w.AddCircle(new(new(2,0),new(4,0)),.1f,3);
        int id=w.AddDistanceJoint(a,b,2);
        w.Step(.1f,default);
        Near(3,w[a].Velocity.X); Near(3,w[b].Velocity.X); Near(0,w.GetDistanceJoint(id).Error);
        w.RemoveDistanceJoint(id);
        int next=w.AddDistanceJoint(a,b,1,new(2,0));
        True(next!=id); w.Step(.1f,default); Near(0,w.GetDistanceJoint(next).Error);
    })),
    ("rotated anchors drive angular velocity and reject invalid joints", Sync(()=>{
        var w=new RigidWorld2D();
        int a=w.AddCircle(default,.1f,0), b=w.AddBox(new(new(2,-1),new(1,0),MathF.PI/2),new(1));
        int id=w.AddDistanceJoint(a,b,2,default,Vector2.UnitX);
        Near(0,w.GetDistanceJoint(id).Error);
        w.Step(.01f,default);
        True(w[b].AngularVelocity>0); Near(0,w.GetDistanceJoint(id).Error);
        Throws<ArgumentException>(()=>w.AddDistanceJoint(b,b,1));
        Throws<ArgumentException>(()=>w.AddDistanceJoint(a,w.AddCircle(default,.1f,0),1));
        Throws<ArgumentOutOfRangeException>(()=>w.AddDistanceJoint(a,b,float.NaN));
        Throws<ArgumentException>(()=>w.AddDistanceJoint(a,b,2,new(float.PositiveInfinity,0)));
    })),
    ("stateful inputs and arrays persist per session only", Sync(()=>{
        var program=BrutalScript.Parse("""
            input x;
            state seed=x;
            state sums=[seed,0];
            let increment=1;
            sums[0]+=x;
            sums[1]+=increment;
            increment+=10;
            return sums[0]+sums[1];
            """);
        var a=program.CreateSession();
        var b=program.CreateSession();
        Throws<InvalidOperationException>(()=>a.GetState("seed"));
        Eq(7d,a.Step([3]));
        Eq(10d,a.StepNamed(new Dictionary<string,double>{{"x",2}}));
        Eq(3d,a.GetState("seed"));
        Eq(2d,a.GetState("sums",1));
        Eq(5d,b.Step([2]));
        Eq(5d,program.Run(2));
        Eq(5d,program.Run(2));
        Throws<KeyNotFoundException>(()=>a.GetState("x"));
        Throws<ArgumentOutOfRangeException>(()=>a.GetState("sums",2));
        a.Reset();
        True(!a.IsInitialized);
        Eq(5d,a.Step([2]));
    })),
    ("state commits only after successful completion or early return", Sync(()=>{
        int calls=0;
        var s=BrutalScript.Parse("""
            input n;
            state values=[init(),0];
            values[0]+=n;
            values[1]+=1;
            assert(n>=0);
            if(n==2){return values[0];}
            return values[0]/n;
            """,new HostFunction("init",0,_=>++calls)).CreateSession();
        Throws<InvalidOperationException>(()=>s.Step([-1]));
        True(!s.IsInitialized);
        Eq(4d,s.Step([2]));
        Eq(2,calls);
        Throws<ArithmeticException>(()=>s.Step([0]));
        Throws<InvalidOperationException>(()=>s.Step([-2]));
        Eq(1d,s.GetState("values",1));
        Eq(5d,s.Step([1]));
        Eq(2,calls);
    })),
    ("independent sessions reject reentry and isolate parallel work", Sync(()=>{
        BrutalScript.Session? s=null;
        s=BrutalScript.Parse("state n=0;n+=1;return again();",
            new HostFunction("again",0,_=>s!.Step([]))).CreateSession();
        Throws<InvalidOperationException>(()=>s.Step([]));
        True(!s.IsInitialized);
        var program=BrutalScript.Parse("state n=0;n+=1;return n;");
        Parallel.For(0,32,_=>{
            var instance=program.CreateSession();
            for(int i=1;i<=120;i++)Eq((double)i,instance.Step([]));
        });
    })),
    ("state declarations reject conditional initialization and keep existing variable names", Sync(()=>{
        Eq(3d,BrutalScript.Parse("let state=2;state+=1;return state;").Run());
        foreach(string bad in new[]{"if(1){state y=1;}return 0;", "repeat(0){}state x=0;return x;",
            "fn f(){state x=1;return x;}return f();","state x=x;return x;","state x=1;state x=2;return x;"})
            Throws<FormatException>(()=>BrutalScript.Parse(bad));
    })),
    ("motion builtins clamp without overshoot and validate step", Sync(()=>{
        Eq(5d,BrutalScript.Parse("return hypot(3,4);").Run());
        Eq(2d,BrutalScript.Parse("return round(2.5);").Run());
        Eq(0d,BrutalScript.Parse("return sign(-7)+sign(3);").Run());
        Eq(2d,BrutalScript.Parse("return approach(1,2,4);").Run());
        Eq(3d,BrutalScript.Parse("return approach(5,1,2);").Run());
        Throws<ArgumentOutOfRangeException>(()=>BrutalScript.Parse("return approach(0,1,-1);").Run());
    })),
    ("steering rule accelerates, brakes and bounces within bounds", Sync(()=>{
        var script=BrutalScript.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"steering.obr")));
        var s=script.CreateSession();
        Eq(12d,s.Step([1,0,0]));
        Eq(0d,s.Step([0,0,1]));
        bool bounced=false;
        for(int i=0;i<240;i++)
        {
            s.Step([1,-1,0]);
            True(s.GetState("position",0) is >=58 and <=902);
            True(s.GetState("position",1) is >=136 and <=478);
            if(s.GetState("velocity",0)<0)bounced=true;
        }
        True(bounced);
        double previous=s.GetState("distance");
        Throws<InvalidOperationException>(()=>s.Step([2,0,0]));
        Eq(previous,s.GetState("distance"));
    })),
    ("SDL2 event translation preserves coordinates and scancodes", Sync(()=>{
        Eq(56,Marshal.SizeOf<SdlVideo.RawEvent>());
        Eq(new InputEvent(InputKind.KeyDown,2,79,Repeat:true),SdlVideo.Translate(new(){Type=0x300,Window=2,Code=79,Repeat=1})!.Value);
        Eq(new InputEvent(InputKind.PointerMove,3,X:-2,Y:400),SdlVideo.Translate(new(){Type=0x400,Window=3,X=-2,Y=400})!.Value);
        Eq(new InputEvent(InputKind.Size,4,X:90,Y:60),SdlVideo.Translate(new(){Type=0x200,Window=4,Detail=6,Code=90,X=60})!.Value);
        True(SdlVideo.Translate(new(){Type=0xff}) is null);
    })),
    ("SDL2 dual windows, queued input, readback and video teardown", Sync(()=>{
        var library=Environment.GetEnvironmentVariable("OPENBRUTAL_SDL2_TEST");
        if(library is null){Console.WriteLine("  SDL2 integration opt-in.");return;}
        using(var video=new SdlVideo(library))
        {
            Throws<InvalidOperationException>(()=>new SdlVideo(library));
            using var first=video.CreateWindow("First",64,48,true);
            using var second=video.CreateWindow("Second",64,48,true);
            True(first.Id!=second.Id);
            byte[] pixels=new byte[64*48*4], readback=new byte[pixels.Length];
            new Random(72).NextBytes(pixels);
            for(int i=3;i<pixels.Length;i+=4)pixels[i]=255;
            first.Draw(pixels,readback);
            True(pixels.SequenceEqual(readback));
            Throws<ArgumentException>(()=>first.Present([1]));
            while(video.TryPoll(out _)){}
            video.EnqueueForTest(new(){Type=0x300,Window=second.Id,Code=80});
            video.EnqueueForTest(new(){Type=0x301,Window=first.Id,Code=80});
            var keys=new List<InputEvent>();
            while(video.TryPoll(out var e))if(e.Kind is InputKind.KeyDown or InputKind.KeyUp)keys.Add(e);
            Eq(2,keys.Count);Eq(second.Id,keys[0].Window);Eq(first.Id,keys[1].Window);
            Eq(InputKind.KeyUp,keys[1].Kind);
            first.Dispose();
            Throws<ObjectDisposedException>(()=>first.Present(pixels));
            second.Present(pixels);
            video.Dispose();
            Throws<ObjectDisposedException>(()=>second.Present(pixels));
        }
        using var reopened=new SdlVideo(library);
        using var third=reopened.CreateWindow("Reopened",32,32,true);
        Console.WriteLine("  SDL2 verified two windows, 3072 RGBA pixels, input order and teardown.");
    })),
    ("range loops support positive and negative strides and exclusive ends", Sync(()=>{
        Eq(9d, BrutalScript.Parse("let n=0;for(i in range(1,7,2)){n+=i;}return n;").Run());
        Eq(12d, BrutalScript.Parse("let n=0;for(i in range(6,0,-2)){n+=i;}return n;").Run());
        Eq(1d, BrutalScript.Parse("for(i in range(4,0)){return 0;}return 1;").Run());
        Eq(3d, BrutalScript.Parse("let n=3;for(i in range(0,n)){n-=1;}let i=3;return i+n;").Run());
        Eq(1d, BrutalScript.Parse("let n=0;for(i in range(2147483646,2147483647,2)){n+=1;}return n;").Run());
        Throws<ArgumentOutOfRangeException>(()=>BrutalScript.Parse("for(i in range(0,3,0)){}return 1;").Run());
        Throws<ArgumentOutOfRangeException>(()=>BrutalScript.Parse("for(i in range(0,1.2)){}return 1;").Run());
        Throws<InvalidOperationException>(()=>BrutalScript.Parse("for(i in range(0,10001)){}return 0;").Run());
    })),
    ("break and continue affect only the nearest enclosing loop", Sync(()=>{
        var rule=BrutalScript.Parse("""
            let n=0;
            for(i in range(0,5)) {
                if(i==2){continue;}
                repeat(8){n+=1;break;}
                if(i==3){break;}
            }
            while(true){n+=1;if(n<6){continue;}break;}
            return n;
            """);
        Eq(6d,rule.Run());
        Eq(2d,BrutalScript.Parse("fn f(){for(i in range(0,5)){if(i==2){return i;}}return 9;}return f();").Run());
        foreach(string bad in new[]{"break;return 1;","if(true){continue;}return 1;",
            "for(i in range(0,3)){i+=1;}return 0;", "for(i in range(0,1)){}return i;",
            "fn f(){break;return 0;}return f();"})
            Throws<FormatException>(()=>BrutalScript.Parse(bad));
    })),
    ("scientific literals parse invariantly and reject overflow", Sync(()=>{
        Eq(125.25,BrutalScript.Parse("return 1.25E+2 + 25e-2;").Run());
        foreach(var invalid in new[]{"1e", "1e+", "3E999", "1.2.3e0"})
            Throws<FormatException>(()=>BrutalScript.Parse($"return {invalid};"));
    })),
    ("host callbacks are explicit, checked and short-circuited", Sync(()=>{
        int calls=0;
        var host=new HostFunction("dot",2,a=>{calls++;return a[0]*a[1];});
        var rule=BrutalScript.Parse("input x; return x>0 ? dot(x,2) : 0;",host);
        Eq(0d,rule.Run(-1)); Eq(0,calls);
        Eq(6d,rule.Run(3)); Eq(1,calls);
        Throws<FormatException>(()=>BrutalScript.Parse("return dot(3,4);"));
        Throws<FormatException>(()=>BrutalScript.Parse("return dot(3);",host));
        Throws<FormatException>(()=>BrutalScript.Parse("let dot=1;return dot;",host));
        Throws<ArgumentException>(()=>BrutalScript.Parse("return 1;",host,host));
        Throws<ArgumentException>(()=>BrutalScript.Parse("return 1;",host with {Name="sqrt"}));
        Throws<ArgumentOutOfRangeException>(()=>BrutalScript.Parse("return 1;",host with {Arity=65}));
        Throws<ArithmeticException>(()=>BrutalScript.Parse("return bad();",new HostFunction("bad",0,_=>double.NaN)).Run());
        Eq(12d,BrutalScript.Parse("return dot(dot(2,3),2);",host).Run());
    })),
    ("scripted lettering centers glyphs and isolates host bindings", Sync(()=>{
        var source=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"lettering.obr"));
        var rule=BrutalScript.Parse(source,new HostFunction("advance",1,a=>10+a[0]));
        Eq(11d,rule.Run(0,3,60,2));
        Eq(23d,rule.Run(1,3,60,2));
        Eq(36d,rule.Run(2,3,60,2));
    })),
    ("glyph masks blend, measure, clip and reject missing characters", Sync(()=>{
        var glyphs=new GlyphSet(new(){[new System.Text.Rune('A')]=new(2,1,-1,1,3,[255,128])},12);
        byte[] pixels=new byte[8];
        Eq(6,glyphs.Measure("AA"));
        Eq(3,glyphs.Draw(pixels,2,1,0,1,"A",0xff0000ff));
        True(pixels.AsSpan().SequenceEqual(new byte[]{255,0,0,128,0,0,0,0}));
        glyphs.Draw(pixels,2,1,0,1,"A",0x0000ffff);
        True(pixels.AsSpan(0,4).SequenceEqual(new byte[]{85,0,170,192}));
        glyphs.Draw(pixels,2,1,int.MaxValue,int.MinValue,"A",0xffffffff);
        Throws<ArgumentException>(()=>glyphs.Draw(pixels,2,1,0,0,"B",0));
        Throws<ArgumentException>(()=>glyphs.Draw(pixels,2,2,0,0,"A",0));
    })),
    ("FreeType native structure offsets and scalable grayscale rendering", Sync(()=>{
        string? fixture=Environment.GetEnvironmentVariable("OPENBRUTAL_FREETYPE_ABI");
        if(fixture is null){Console.WriteLine("  FreeType ABI and font test opt-in.");return;}
        var types = new[]{typeof(FreeType.Face),typeof(FreeType.Slot),typeof(FreeType.Bitmap),typeof(FreeType.Vector)};
        var seen=new HashSet<string>();
        foreach(string line in File.ReadLines(fixture))
        {
            var parts=line.Split(' ');
            var field=parts[0].Split('.');
            True(seen.Add(parts[0]));
            Eq(int.Parse(parts[1]),Marshal.OffsetOf(types.Single(t=>t.Name==field[0]),field[1]).ToInt32());
        }
        Eq(14,seen.Count);
        var lib=Environment.GetEnvironmentVariable("OPENBRUTAL_FREETYPE")!;
        var bytes=File.ReadAllBytes(Environment.GetEnvironmentVariable("OPENBRUTAL_FONT")!);
        Throws<InvalidDataException>(()=>FreeType.Rasterize(lib,new byte[]{1,2,3},"A",20));
        var face=FreeType.Rasterize(lib,bytes,"AZA é",48);
        Eq(4,face.Count);True(face.Measure("A")>10);True(face.Measure(" ")>0);
        var pixels=new byte[256*96*4];
        face.Draw(pixels,256,96,4,60,"AZ é",0xffffffff);
        True(pixels.Any(b=>b>0 && b<255));True(pixels.Any(b=>b==255));
        True(FreeType.Rasterize(lib,bytes,"A",24).Measure("A")<face.Measure("A"));
        var pairs=FreeType.Rasterize(lib,bytes,"AV AV",72,kerning:true);
        int adjustment=pairs.Kerning(new('A'),new('V'));
        Eq(pairs.Measure("A")+pairs.Measure("V")+adjustment,pairs.Measure("AV"));
        Eq(2,pairs.Layout("AV AV",pairs.Measure("AV"),80).Lines.Count);
        Console.WriteLine($"  AV adjustment {adjustment} pixels.");
        Console.WriteLine("  Verified 14 FreeType offsets, two pixel sizes and grayscale output.");
    })),
    ("PNG export preserves random RGBA bytes across multiple chunks", Sync(()=>{
        byte[] pixels = new byte[256*192*4];
        new Random(1024).NextBytes(pixels);
        using var output = new MemoryStream();
        SceneAssetLoader.WritePng(output, new TextureData(256,192,pixels));
        True(output.Length > 65536);
        output.Position = 0;
        var decoded = SceneAssetLoader.ReadPng(output);
        Eq(256,decoded.Width); Eq(192,decoded.Height);
        True(decoded.Rgba.SequenceEqual(pixels));
    })),
    ("pixel font clips glyphs and preserves neighboring bytes", Sync(()=>{
        byte[] rgba = new byte[8];
        PixelFont.Draw(rgba,1,1,-1,0,"a",0xAABBCCDD);
        True(rgba.AsSpan().SequenceEqual(new byte[]{170,187,204,221,0,0,0,0}));
        PixelFont.Draw(rgba,1,1,int.MinValue,int.MaxValue,"?",0xFFFFFFFF,32);
        Eq((byte)170,rgba[0]);
        Throws<ArgumentException>(()=>PixelFont.Draw(rgba,3,1,0,0,"!",0));
        Throws<ArgumentOutOfRangeException>(()=>PixelFont.Draw(rgba,1,1,0,0,"A",0,0));
    })),
    ("trace plot handles flat data and preserves a single dense peak", Sync(()=>{
        var flat=TracePlot.Render([1f,1f],"constant");
        Eq(1200,flat.Width);Eq(600,flat.Height);
        float[] samples=new float[65536];
        samples[32768]=1;
        var plot=TracePlot.Render(samples,"spike");
        True(plot.Rgba.Slice((160*1200+646)*4,4).SequenceEqual(new byte[]{99,228,210,255}));
        Throws<ArgumentException>(()=>TracePlot.Render([0,float.NaN],"invalid"));
        Throws<ArgumentOutOfRangeException>(()=>TracePlot.Render([1],"short"));
    })),
    ("snapshot stream rejects overlapping receives and faults on mid-frame cancellation", async ()=>{
        using var raw=new PausedReadStream();
        var channel=new SnapshotStream(raw);
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var first=channel.ReceiveAsync(cancel.Token).AsTask();
        await ThrowsAsync<InvalidOperationException>(async()=>await channel.ReceiveAsync(cancel.Token));
        cancel.Cancel();
        await ThrowsAsync<OperationCanceledException>(async()=>await first);
        await ThrowsAsync<InvalidOperationException>(async()=>await channel.ReceiveAsync());
    }),
    ("route sample interpolates named inputs in any order", Sync(()=>{
        var route=BrutalScript.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"route.obr")));
        var inputs=new Dictionary<string,double>{{"duration",120},{"tick",15}};
        Eq(1d,route.RunNamed(inputs));
        Eq(5d,route.Run(60,120));
        Eq(0d,route.Run(120,120));
        Eq(0d,route.Run(3,0));
        Throws<ArgumentException>(()=>route.RunNamed(new Dictionary<string,double>{{"tick",0}}));
        Throws<ArgumentException>(()=>route.RunNamed(new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase)
            {{"Tick",0},{"duration",120}}));
        inputs["tick"]=double.PositiveInfinity;
        Throws<ArgumentException>(()=>route.RunNamed(inputs));
    })),
    ("block functions have independent slots, nested calls and local returns", Sync(()=>{
        var script=BrutalScript.Parse("""
            input start;
            const factors = [1, 2, 3];
            fn scale(v) {
                let total = 0;
                let i = 0;
                while (i < len(factors)) {
                    if (v < 0) { return 0; }
                    total += v * factors[i];
                    i += 1;
                }
                return total;
            }
            fn twice(x) { let total = scale(x); return scale(total); }
            return twice(start) + scale(scale(start));
            """);
        Eq(0d,script.Run(-1));
        Parallel.For(0,100,i=>Eq(72d*i,script.Run(i)));
    })),
    ("array slots, compound writes and block reinitialization", Sync(()=>{
        var script=BrutalScript.Parse("""
            input x;
            let a=[x, x+1, 0];
            let indexes=[1,0];
            a[indexes[0]]*=2;
            repeat(3) { let tmp=[1]; tmp[0]+=2; a[2]+=tmp[0]; }
            return a[0]+a[1]+a[2];
            """);
        Eq(17d,script.Run(2));
        Eq(14d,script.Run(1));
        Eq(3d,BrutalScript.Parse("let len=3;return len;").Run());
        Eq(6d,BrutalScript.Parse("fn len(x)=2*x;return len(3);").Run());
        Eq(69d,BrutalScript.Parse("let a=["+string.Join(",",Enumerable.Range(0,70))+"];return a[69];").Run());
    })),
    ("invalid array access cannot read adjacent variables", Sync(()=>{
        var read=BrutalScript.Parse("input i;let a=[1,2];let after=3;return a[i];");
        var write=BrutalScript.Parse("input i;let a=[1,2];let after=3;a[i]+=2;return after;");
        foreach(double i in new double[]{-1,.1,2,double.MaxValue})
        {
            Throws<ArgumentOutOfRangeException>(()=>read.Run(i));
            Throws<ArgumentOutOfRangeException>(()=>write.Run(i));
        }
        Eq(3d,write.Run(1));
        Eq(1d,BrutalScript.Parse("let a=[1];return true ? a[0] : a[9];").Run());
    })),
    ("array and function declaration diagnostics", Sync(()=>{
        foreach(string bad in new[]{
            "let a=[];return 0;", "let a=[1];return a;", "let a=2;return len(a);",
            "let a=1;return a[0];", "const a=[0];a[0]=1;return 1;", "let a=[0];a=1;return 1;",
            "fn f(x){let x=1;return x;}return 0;", "fn f(){let x=1;}return 1;",
            "fn f(){return f();}return 1;", "let a=[2];fn f(){a[0]+=1;return 1;}return f();",
            "fn f(){let a=[1];return a[0];}return a[0];", "let v=3;fn f(){v=4;return v;}return f();"})
            Throws<FormatException>(()=>BrutalScript.Parse(bad));
    })),
    ("stream receives split headers, repeated ticks and clean EOF", async ()=>{
        using var bytes=new FragmentedStream();
        var stream=new SnapshotStream(bytes);
        foreach(ulong tick in new ulong[]{5,5,1})
            await stream.SendAsync(tick,new Pose[]{new(3,Vector3.One)});
        bytes.Position=0;
        foreach(ulong tick in new ulong[]{5,5,1})
        {
            var s=await stream.ReceiveAsync() ?? throw new Exception("Unexpected EOF");
            Eq(tick,s.Tick);Eq(Vector3.One,s.Poses.Single().Position);
        }
        True(await stream.ReceiveAsync() is null);
        True(await stream.ReceiveAsync() is null);
        True(bytes.CanRead);
    }),
    ("stream rejects truncated and invalid frames before reuse", async ()=>{
        foreach(byte[] packet in new byte[][]{[1,2],[12,0,0,0,1,2,3]})
        {
            var stream=new SnapshotStream(new MemoryStream(packet));
            await ThrowsAsync<EndOfStreamException>(async()=>await stream.ReceiveAsync());
            await ThrowsAsync<InvalidOperationException>(async()=>await stream.ReceiveAsync());
        }
        foreach(byte[] packet in new byte[][]{[255,255,255,127],[13,0,0,0],[12,0,0,0,..new byte[12]]})
        {
            var stream=new SnapshotStream(new MemoryStream(packet));
            await ThrowsAsync<InvalidDataException>(async()=>await stream.ReceiveAsync());
            await ThrowsAsync<InvalidOperationException>(async()=>await stream.ReceiveAsync());
        }
    }),
    ("stream validates before writing and allows pre-cancelled retries", async ()=>{
        using var bytes=new MemoryStream();
        var stream=new SnapshotStream(bytes);
        await ThrowsAsync<ArgumentException>(async()=>await stream.SendAsync(0,new Pose[]{new(0,default),new(0,default)}));
        Eq(0L,bytes.Length);
        await ThrowsAsync<OperationCanceledException>(async()=>await stream.ReceiveAsync(new CancellationToken(true)));
        await stream.SendAsync(0,Array.Empty<Pose>());
        bytes.Position=0;
        Eq(0UL,(await stream.ReceiveAsync())!.Value.Tick);
    }),
    ("WAVE reads stereo PCM16 and downmixes for the mixer", Sync(()=>{
        using var stream=new MemoryStream();
        StereoMixer.WriteWave(stream,[-1, .5f, .25f, .75f],44100);
        var clip=PcmClip.ReadWave(stream.ToArray());
        Eq(44100,clip.SampleRate); Eq(2,clip.FrameCount);
        True(clip.Stereo.SequenceEqual(new float[]{-1,.5f,.25f,.75f}));
        True(clip.ToMono().SequenceEqual(new float[]{-.25f,.5f}));
        var mixer=new StereoMixer();
        mixer.Play(clip.ToMono());
        float[] output=new float[4]; mixer.Mix(output);
        True(output.SequenceEqual(new float[]{-.25f,-.25f,.5f,.5f}));
    })),
    ("WAVE handles padded unknown chunks and unsigned mono PCM8", Sync(()=>{
        byte[] wave = [
            .. "RIFF"u8, 50,0,0,0, .. "WAVEJUNK"u8, 1,0,0,0, 45,0,
            .. "fmt "u8,16,0,0,0,1,0,1,0,64,31,0,0,64,31,0,0,1,0,8,0,
            .. "data"u8,3,0,0,0,0,128,255,0];
        var clip=PcmClip.ReadWave(wave);
        Eq(8000,clip.SampleRate);
        True(clip.Stereo.SequenceEqual(new float[]{-1,-1,0,0,127f/128,127f/128}));
        wave[4]=49;
        Throws<InvalidDataException>(()=>PcmClip.ReadWave(wave[..^1]));
    })),
    ("WAVE rejects invalid lengths, rates, formats and partial frames", Sync(()=>{
        using var stream=new MemoryStream();
        StereoMixer.WriteWave(stream,[0,0],48000);
        foreach(int offset in new[]{0,4,16,20,22,24,28,32,34,40})
        {
            byte[] bytes=stream.ToArray();
            bytes[offset]^=1;
            Throws<InvalidDataException>(()=>PcmClip.ReadWave(bytes));
        }
        byte[] partial=stream.ToArray();
        partial[40]=3;
        Throws<InvalidDataException>(()=>PcmClip.ReadWave(partial));
    })),
    ("Windows PCM support query is silent and optional", Sync(()=>{
        Throws<ArgumentOutOfRangeException>(()=>WindowsAudio.Supports(0));
        Throws<ArgumentException>(()=>WindowsAudio.TryPlay([],48000));
        bool supported=WindowsAudio.Supports(48000);
        if(!OperatingSystem.IsWindows()) True(!supported);
        Console.WriteLine($"  Windows PCM16 stereo query at 48000 Hz: {supported}");
    })),
    ("script sample checks names, branch scope and early return", Sync(()=>{
        var rule = BrutalScript.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"regeneration.obr")));
        True(rule.InputNames.SequenceEqual(new[] { "health", "pulses", "poisoned" }));
        Eq(60d, rule.Run(42,3,1));
        Eq(100d, rule.Run(85,3,0));
        Eq(0d, rule.Run(-10,5,1));
        Eq(80d, rule.Run(80,0,1));
        Parallel.For(0, 64, i => Eq(i % 2 == 0 ? 60d : 72d, rule.Run(42, 3, 1 - i % 2)));
    })),
    ("script logical short circuit, precedence and normalization", Sync(()=>{
        foreach (var expression in new[]{"false && 1/0", "!true", "!(3 != 4)", "true && false || false"})
            Eq(0d, BrutalScript.Parse($"return {expression};").Run());
        foreach (var expression in new[]{"true || sqrt(-1)", "!!-2", "true || false && false", "2 && 8"})
            Eq(1d, BrutalScript.Parse($"return {expression};").Run());
        Eq(-1d, BrutalScript.Parse("return -!0;").Run());
        Eq(5d, BrutalScript.Parse("if (false) { return 1/0; } else { return 5; } return 0;").Run());
        Throws<ArithmeticException>(()=>BrutalScript.Parse("return 1 && 1/0;").Run());
    })),
    ("repeat uses initial count, while retests and blocks reinitialize locals", Sync(()=>{
        Eq(6d, BrutalScript.Parse("let n=3; let s=0; repeat(n){let tmp=n; s+=tmp; n-=1;} return s;").Run());
        Eq(120d, BrutalScript.Parse("input n; let s=1; while(n>1){s*=n; n-=1;} return s;").Run(5));
        Eq(2d, BrutalScript.Parse("let a=14; a%=4; if(a){const b=10; a*=b;} let b=10; return a/b;").Run());
        Eq(7d, BrutalScript.Parse("repeat(5){while(true){if(1){return 7;}}}return 9;").Run());
        Throws<ArithmeticException>(()=>BrutalScript.Parse("let n=1;n/=0;return n;").Run());
    })),
    ("shared loop budget rejects runaway programs and resets after failure", Sync(()=>{
        var rule=BrutalScript.Parse("input n; let s=0; repeat(n){repeat(9){s+=1;}}return s;");
        Throws<InvalidOperationException>(()=>rule.Run(1001));
        Eq(9000d,rule.Run(1000));
        Throws<ArgumentOutOfRangeException>(()=>rule.Run(-1));
        Throws<ArgumentOutOfRangeException>(()=>rule.Run(.5));
        Throws<InvalidOperationException>(()=>BrutalScript.Parse("while(true){} return 1;").Run());
        Throws<FormatException>(()=>BrutalScript.Parse(string.Concat(Enumerable.Repeat("if(true){",33))+"return 1;"));
    })),
    ("script rejects out-of-scope names, invalid assignments and malformed blocks", Sync(()=>{
        foreach (string invalid in new[]{"if(1){let n=2;}return n;", "const n=2;n+=3;return n;",
            "let a=1;if(0){let a=3;}return a;", "if(0){fn f(x)=x;}return 1;", "repeat(0){input x;}return 0;",
            "return 1 & 2;", "return 3 | 0;", "if(1){return 2;", "let true=1;return true;", "if(1){}else return 3;"})
            Throws<FormatException>(()=>BrutalScript.Parse(invalid));
    })),
    ("ECS filters check required and excluded tags before visiting chunks", Sync(()=>{
        var world = new ArchetypeWorld(2);
        var filter = ComponentFilter.All.With<byte>().Without<long>();
        for (int i=0;i<8;i++)
        {
            var e=world.Create();
            world.Set(e,i); world.Set(e,1f);
            if (i<7) world.Set(e,(byte)1);
            if (i==1) world.Set(e,2L);
        }
        int count=0;
        world.Visit<int,float>(filter,(ids,x,y)=>{count+=ids.Length; x.Fill(42);});
        Eq(6,count);
        world.Visit<int>(filter,(_,x)=>{ foreach(var value in x) Eq(42,value); });
        world.Visit<int>(filter.With<short>(),(_,_)=>throw new Exception("Unknown tag matched."));
        Throws<ArgumentException>(()=>filter.With<long>());
    })),
    ("ECS playback preserves command order across migrations", Sync(()=>{
        var world=new ArchetypeWorld(1);
        var commands=world.CreateCommandBuffer();
        var a=world.Create();var b=world.Create();
        world.Set(a,1);world.Set(b,2);
        world.Visit<int>((ids,values)=>{
            foreach(var id in ids)
            {
                commands.Set(id,3f);commands.Remove<int>(id);commands.Set(id,9f);
            }
            Throws<InvalidOperationException>(commands.Playback);
        });
        Eq(6,commands.Count);
        commands.Destroy(b);
        Throws<InvalidOperationException>(()=>commands.Set(b,0));
        commands.Playback();
        Eq(0,commands.Count);
        True(world.TryGet<float>(a,out var f));Eq(9f,f);
        True(!world.TryGet<int>(a,out _));True(!world.IsAlive(b));
    })),
    ("ECS rejects stale batches before any changes", Sync(()=>{
        var world=new ArchetypeWorld();
        var commands=world.CreateCommandBuffer();
        var a=world.Create();var b=world.Create();
        commands.Set(a,5);commands.Set(b,6);
        world.Destroy(b);var reused=world.Create();
        Throws<InvalidOperationException>(commands.Playback);
        True(!world.TryGet<int>(a,out _));True(!world.TryGet<int>(reused,out _));
        Eq(2,commands.Count);
        commands.Clear();
        Throws<InvalidOperationException>(()=>commands.Destroy(new ArchetypeWorld().Create()));
    })),
    ("JSON catalog validates resources and falls back through culture parents", Sync(()=>{
        static MemoryStream Json(string s)=>new(System.Text.Encoding.UTF8.GetBytes(s));
        using var stream=Json("""{"":{"fallback":"ok"},"fr":{"points":"Score {0}"}}""");
        var catalog=MessageCatalog.ReadJson(stream);
        var culture=System.Globalization.CultureInfo.GetCultureInfo("fr-CA");
        True(stream.CanRead);
        Eq("Score 3",catalog.Format(culture,"points",3));
        Eq("ok",catalog.Format(culture,"fallback"));
        Throws<System.Text.Json.JsonException>(()=>MessageCatalog.ReadJson(Json("""{"fr":{},"FR":{}}""")));
        Throws<System.Text.Json.JsonException>(()=>MessageCatalog.ReadJson(Json("""{"fr":{"x":3}}""")));
        Throws<ArgumentException>(()=>MessageCatalog.ReadJson(Json("""{"fr":{"x":"a","x":"b"}}""")));
    })),
    ("JSON lines logs filter, escape and serialize concurrent events", Sync(()=>{
        using var stream=new MemoryStream();
        var log=EventLog.JsonLines(stream,LogLevel.Warning);
        log.Write(LogLevel.Information,"test","hidden");
        Parallel.For(0,50,i=>log.Write(LogLevel.Warning,"test","first\nsecond",new IOException("private detail")));
        var lines=System.Text.Encoding.UTF8.GetString(stream.ToArray()).Split('\n',StringSplitOptions.RemoveEmptyEntries);
        Eq(50,lines.Length);
        foreach(var line in lines)
        {
            using var doc=System.Text.Json.JsonDocument.Parse(line);
            Eq("first\nsecond",doc.RootElement.GetProperty("message").GetString());
            True(!line.Contains("private detail"));
        }
    })),
    ("rigid disk elasticity and unequal mass momentum", Sync(()=>{
        var w = new RigidWorld2D();
        w.AddCircle(new(new(-1,0), new(2,0)), .5f, mass: 1, restitution: 1);
        w.AddCircle(new(new(.5f,0)), .5f, mass: 3, restitution: 1);
        w.Step(.25f, Vector2.Zero);
        Eq(-1f, w[0].Velocity.X);
        Eq(1f, w[1].Velocity.X);
        Eq(3f, w.Contacts.Single().NormalImpulse);
        Eq(2f, w[0].Velocity.X + 3 * w[1].Velocity.X);
    })),
    ("rigid impulse uses moment of inertia and world application point", Sync(()=>{
        var w = new RigidWorld2D();
        int box = w.AddBox(new(new(3,4)), new(2,2), mass: 3);
        w.ApplyImpulse(box, new(6,0), new(3,5));
        Eq(2f, w[box].Velocity.X);
        Eq(-3f, w[box].AngularVelocity);
        w.Step(.25f, Vector2.Zero);
        Eq(-.75f, w[box].Angle);
    })),
    ("rigid glancing disk hit rotates a box in either insertion order", Sync(()=>{
        foreach (bool reverse in new[]{true, false})
        {
            var w = new RigidWorld2D();
            if (reverse) w.AddBox(new(Vector2.Zero), new(1,2));
            int disk = w.AddCircle(new(new(-1.1f,.75f), new(2,0)), .5f, friction: 0);
            if (!reverse) w.AddBox(new(Vector2.Zero), new(1,2));
            w.Step(.06f, Vector2.Zero);
            True(w[1-disk].AngularVelocity < -.1f);
            True(MathF.Abs(w[disk].Velocity.X + w[1-disk].Velocity.X - 2) < .00001f);
            Eq(0, w.Contacts.Single().First);
        }
    })),
    ("rigid disk rolls with friction and slides without it", Sync(()=>{
        foreach (float friction in new[]{0f,1f})
        {
            var w = new RigidWorld2D();
            w.AddBox(new(new(0,-.5f)), new(30,1), mass: 0, friction: friction);
            w.AddCircle(new(new(0,.5f), new(2,0)), .5f, friction: friction);
            for (int i=0;i<120;i++) w.Step(1f/120, new(0,-10));
            if (friction == 0) Eq(2f, w[1].Velocity.X);
            else
            {
                True(w[1].Velocity.X is > 1.2f and < 1.5f);
                True(w[1].AngularVelocity < -2);
            }
            Eq(new Vector2(0,-.5f), w[0].Position);
        }
    })),
    ("rigid boxes settle on a flat surface with two point contacts", Sync(()=>{
        var w = new RigidWorld2D();
        w.AddBox(new(new(0,-.5f)), new(20,1), mass: 0);
        w.AddBox(new(new(0,1)), Vector2.One);
        w.AddBox(new(new(0,2.1f)), Vector2.One);
        for (int i=0;i<600;i++) w.Step(1f/120, new(0,-9.81f), 20);
        True(MathF.Abs(w[1].Position.Y - .5f) < .02f);
        True(MathF.Abs(w[2].Position.Y - 1.5f) < .02f);
        True(w[2].Velocity.Length() < .01f);
        True(w.Contacts.Count >= 3);
    })),
    ("rigid rotated narrow phase rejects overlapping bounds", Sync(()=>{
        var w = new RigidWorld2D();
        w.AddBox(new(Vector2.Zero, Angle: MathF.PI/4), new(4,.2f));
        w.AddBox(new(Vector2.UnitY, Angle: MathF.PI/4), new(4,.2f));
        w.Step(.01f, Vector2.Zero);
        Eq(1, w.CandidatePairs);
        Eq(0, w.Contacts.Count);
    })),
    ("rigid slope contact, contained disk and separated sweep", Sync(()=>{
        var w = new RigidWorld2D();
        w.AddBox(new(Vector2.Zero, Angle: MathF.PI/4), new(4,.2f), mass: 0);
        w.AddCircle(new(Vector2.Zero), .1f);
        for (int i = 0; i < 200; i++) w.AddCircle(new(new(10 + i*2,0)), .1f);
        w.Step(.01f, Vector2.Zero);
        Eq(1, w.CandidatePairs);
        True(w[1].Position.Length() > .1f);
        True(MathF.Abs(w.Contacts.Single().Normal.Y - .7071f) < .001f);
    })),
    ("rigid input validation and static obstacles", Sync(()=>{
        var w = new RigidWorld2D();
        Throws<ArgumentOutOfRangeException>(() => w.AddBox(default, Vector2.Zero));
        Throws<ArgumentOutOfRangeException>(() => w.AddCircle(default, float.NaN));
        Throws<ArgumentOutOfRangeException>(() => w.AddCircle(default, 1, friction: -1));
        Throws<ArgumentException>(() => w.AddCircle(new(Vector2.Zero, Vector2.One), 1, mass:0));
        Throws<ArgumentOutOfRangeException>(() => w.Step(1, Vector2.Zero, 0));
        int obstacle = w.AddBox(default, Vector2.One, mass:0);
        w.ApplyImpulse(obstacle, Vector2.One);
        Eq(default(Motion2D), w[obstacle]);
    })),
    ("script indexed storage handles interleaved inputs, wide frames and concurrent runs", Sync(()=>{
        var source = string.Concat(Enumerable.Range(0, 70).Select(i => $"let v{i}={i};"));
        var script = BrutalScript.Parse(source +
            "input x; let n=x+v69; input y; fn f(a,b,c,d,e,g,h,i,j)=a+j+n; return f(x,0,0,0,0,0,0,0,y);");
        Parallel.For(0, 100, i => Eq(69d + 3 * i, script.Run(i,i)));
        Throws<FormatException>(() => BrutalScript.Parse("let x=x; return x;"));
    })),
    ("overlay click capture, slider drag and clipped RGBA fill", Sync(()=>{
        var ui = new Overlay();
        byte[] pixels = new byte[32];
        var button = new UiRect(-1, -1, 3, 2);
        ui.Begin(Vector2.Zero, true);
        True(!ui.Button(1, button));
        Throws<ArgumentException>(() => ui.Button(1, button));
        ui.Draw(pixels, 4, 2);
        Eq((byte)255, pixels[3]);
        Eq((byte)0, pixels[11]);
        ui.Begin(Vector2.Zero, false);
        True(ui.Button(1, button));
        ui.Draw(pixels, 4, 2);
        var slider = new UiRect(0, 1, 3, 1);
        ui.Begin(Vector2.One, true);
        Eq(.5f, ui.Slider(2, slider, 0));
        ui.Draw(pixels, 4, 2);
        ui.Begin(new(20, 2), true);
        Eq(1f, ui.Slider(2, slider, .5f));
        ui.Draw(pixels, 4, 2);
    })),
    ("GLB interleaved triangle, UVs and index bounds", Sync(()=>{
        var bytes = GlbFixture.Triangle();
        var mesh = GlbMesh.Read(bytes);
        Eq(3, mesh.Vertices.Length);
        Eq(Vector3.UnitX, mesh.Vertices[1].Position);
        Eq(Vector2.UnitY, mesh.Vertices[2].UV);
        True(mesh.Indices.SequenceEqual(new uint[]{0,2,1}));
        bytes[^2] = 3;
        Throws<FormatException>(() => GlbMesh.Read(bytes));
        Throws<FormatException>(() => GlbMesh.Read(bytes[..^1]));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(int.MaxValue)));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(2)));
        var uv8 = GlbMesh.Read(GlbFixture.Triangle(uvComponent: 5121, normalized: true));
        Eq(128f / 255f, uv8.Vertices[1].UV.X);
        Eq(Vector2.UnitY, uv8.Vertices[2].UV);
        var uv16 = GlbMesh.Read(GlbFixture.Triangle(uvComponent: 5123, normalized: true));
        Eq(32768f / 65535f, uv16.Vertices[1].UV.X);
        Eq(Vector2.UnitY, uv16.Vertices[2].UV);
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(uvComponent: 5121)));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(uvComponent: 5123)));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(normalized: true)));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(uvComponent: 5125, normalized: true)));
        var baseGlb = GlbFixture.Triangle();
        var unknown = GlbFixture.WithTail(baseGlb, new byte[] { 4, 0, 0, 0, 0x54, 0x45, 0x53, 0x54, 1, 2, 3, 4 });
        Eq(Vector3.UnitX, GlbMesh.Read(unknown).Vertices[1].Position);
        Eq(Vector3.UnitX, GlbMesh.Read(GlbFixture.WithTail(unknown, new byte[] { 0, 0, 0, 0, 0x50, 0x41, 0x44, 0x21 })).Vertices[1].Position);
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.WithTail(baseGlb, new byte[] { 1, 2, 3, 4 })));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.WithTail(baseGlb, new byte[] { 8, 0, 0, 0, 0x54, 0x45, 0x53, 0x54, 1, 2, 3, 4 })));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.WithTail(baseGlb, new byte[] { 3, 0, 0, 0, 0x54, 0x45, 0x53, 0x54, 1, 2, 3, 4 })));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.WithTail(baseGlb, new byte[] { 0, 0, 0, 0, 0x4a, 0x53, 0x4f, 0x4e })));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.WithTail(baseGlb, new byte[] { 0, 0, 0, 0, 0x42, 0x49, 0x4e, 0 })));
        True(GlbMesh.Read(GlbFixture.Triangle(mode: 5, indexCount: 4)).Indices.SequenceEqual(new uint[] { 0, 2, 1, 1, 2, 0 }));
        True(GlbMesh.Read(GlbFixture.Triangle(mode: 6, indexCount: 4, fourthIndex: 2)).Indices.SequenceEqual(new uint[] { 0, 2, 1, 0, 1, 2 }));
        True(GlbMesh.Read(GlbFixture.Triangle(mode: 5, indexed: false)).Indices.SequenceEqual(new uint[] { 0, 1, 2 }));
        True(GlbMesh.Read(GlbFixture.Triangle(mode: 6, indexed: false)).Indices.SequenceEqual(new uint[] { 0, 1, 2 }));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(mode: 5, indexCount: 2)));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(mode: 6, indexCount: 2)));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(mode: 5, indexCount: 4, fourthIndex: 3)));
        Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Triangle(mode: 1)));
            var flat = GlbMesh.Read(GlbFixture.Triangle(mode: 5, indexCount: 4, includeNormals: false));
            Eq(6, flat.Vertices.Length);
            True(flat.Indices.SequenceEqual(new uint[] { 0, 1, 2, 3, 4, 5 }));
            Eq(-Vector3.UnitZ, flat.Vertices[0].Normal);
            Eq(Vector3.UnitZ, flat.Vertices[3].Normal);
            Eq(flat.Vertices[0].Position, flat.Vertices[5].Position);
            Eq(flat.Vertices[0].UV, flat.Vertices[5].UV);
            var noNormals = GlbMesh.Read(GlbFixture.Triangle(indexed: false, includeNormals: false));
            Eq(Vector3.UnitZ, noNormals.Vertices[0].Normal);
            var degenerate = GlbMesh.Read(GlbFixture.Triangle(mode: 6, indexCount: 4, includeNormals: false));
            Eq(Vector3.UnitZ, degenerate.Vertices[3].Normal);
            Eq(Vector3.UnitZ, GlbMesh.Read(GlbFixture.Triangle(indexed: false, includeNormals: false, scale: 1e30f)).Vertices[0].Normal);
            Eq(Vector3.UnitZ, GlbMesh.Read(GlbFixture.Triangle(indexed: false, includeNormals: false, scale: 1e-30f)).Vertices[0].Normal);
            var sparse = GlbMesh.Read(GlbFixture.Sparse());
            Eq(Vector3.Zero, sparse.Vertices[0].Position);
            Eq(Vector3.UnitX, sparse.Vertices[1].Position);
            Eq(Vector3.UnitY, sparse.Vertices[2].Position);
            Eq(Vector2.Zero, sparse.Vertices[0].UV);
            Eq(Vector2.UnitX, sparse.Vertices[1].UV);
            Eq(Vector2.UnitY, sparse.Vertices[2].UV);
            True(sparse.Indices.SequenceEqual(new uint[] { 0, 1, 2 }));
            Eq(new Vector3(2, 0, 0), GlbMesh.Read(GlbFixture.Sparse(basePosition: true)).Vertices[0].Position);
            Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Sparse(secondIndex: 1)));
            Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Sparse(secondIndex: 3)));
            Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Sparse(jsonFrom: "\"byteOffset\":76", jsonTo: "\"byteOffset\":77")));
            Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Sparse(jsonFrom: "\"byteOffset\":76,\"byteLength\":24", jsonTo: "\"byteOffset\":76,\"byteLength\":20")));
            Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Sparse(jsonFrom: "\"bufferView\":2,\"componentType\":5121", jsonTo: "\"bufferView\":2,\"componentType\":5122")));
            Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Sparse(jsonFrom: "\"count\":2", jsonTo: "\"count\":4")));
            Eq(Vector3.UnitY, GlbMesh.Read(GlbFixture.Sparse(positionIndexType: 5123)).Vertices[2].Position);
            Eq(Vector3.UnitY, GlbMesh.Read(GlbFixture.Sparse(positionIndexType: 5125)).Vertices[2].Position);
            Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Sparse(secondIndex: 1, positionIndexType: 5123)));
            Throws<FormatException>(() => GlbMesh.Read(GlbFixture.Sparse(secondIndex: 3, positionIndexType: 5125)));
    })),
    ("script precedence, lazy branches and built-ins", Sync(()=>{
        Eq(8d, BrutalScript.Parse("return 1+2*3 >= 7 ? pow(2,3) : 1/0;").Run());
        Eq(5d, BrutalScript.Parse("return 0 ? sqrt(-1) : 3 != 4 ? ceil(4.1) : 8;").Run());
        Eq(3d, BrutalScript.Parse("return floor(3.9) + atan2(0,1);").Run());
        Eq(1d, BrutalScript.Parse("return (1==1)*(2>1)*(3<=4)*(0<1);").Run());
        Throws<FormatException>(() => BrutalScript.Parse("return 1 ? 3;"));
        Throws<FormatException>(() => BrutalScript.Parse("return 1 = 2;"));
        Throws<FormatException>(() => BrutalScript.Parse("return 1 ? 1 : unknown;"));
        Throws<FormatException>(() => BrutalScript.Parse("return " + string.Concat(Enumerable.Repeat("0?1:", 60)) + "1;"));
        var rule = BrutalScript.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "impact.obr")));
        Eq(84d, rule.Run(100, 4));
        Eq(100d, rule.Run(100, .5));
    })),
    ("planar solver exchanges velocities and conserves momentum", Sync(()=>{
        var world = new ParticleWorld(planar: true);
        world.Add(new(-Vector3.UnitX, Vector3.UnitX, .5f, 1, 1));
        world.Add(new(Vector3.UnitX, -Vector3.UnitX, .5f, 1, 1));
        world.Step(.5f, Vector3.Zero);
        Eq(-Vector3.UnitX, world[0].Velocity);
        Eq(Vector3.Zero, world[0].Velocity + world[1].Velocity);
        Eq(2f, world.Contacts.Single().Impulse);
        world.Step(.1f, Vector3.Zero);
        Eq(0, world.Contacts.Count);
        Throws<ArgumentException>(() => world.Step(1, Vector3.UnitZ));
        Throws<ArgumentException>(() => world.Add(new(Vector3.Zero, Vector3.Zero, float.NaN)));
    })),
    ("3D solver handles static bodies and coincident centers", Sync(()=>{
        var world = new ParticleWorld();
        world.Add(new(Vector3.Zero, Vector3.Zero, .5f, 0));
        world.Add(new(Vector3.UnitZ * 2, Vector3.Zero, .5f));
        world.Step(1, -Vector3.UnitZ);
        Eq(Vector3.Zero, world[0].Position);
        Eq(.5f, world[1].Velocity.Z);
        world[1] = new(Vector3.Zero, Vector3.Zero, .5f);
        world.Step(1, Vector3.Zero);
        Eq(Vector3.UnitX, world[1].Position);
    })),
    ("stereo mixer preserves cursors, pan, looping and clipping", Sync(()=>{
        var mixer = new StereoMixer();
        mixer.Play([1, .25f], pan: -1);
        long id = mixer.Play([.75f], loop: true);
        float[] frame = new float[2];
        mixer.Mix(frame);
        Eq(1f, frame[0]); Eq(.75f, frame[1]);
        True(mixer.Stop(id));
        mixer.Mix(frame);
        Eq(.25f, frame[0]); Eq(0f, frame[1]);
        Eq(0, mixer.ActiveVoices);
        mixer.Mix(frame);
        Eq(0f, frame[0]);
        Throws<ArgumentException>(() => mixer.Play([float.NaN]));
        Throws<ArgumentException>(() => mixer.Mix(new float[3]));
    })),
    ("PCM wave header and sample conversion", Sync(()=>{
        using var wave = new MemoryStream();
        StereoMixer.WriteWave(wave, [-1, 1], 48000);
        var bytes = wave.ToArray();
        Eq(48, bytes.Length);
        True(bytes.AsSpan(0,4).SequenceEqual("RIFF"u8));
        Eq(48000, System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(24)));
        True(bytes.AsSpan(44).SequenceEqual(new byte[]{0,128,255,127}));
    })),
    ("snapshot rejects duplicate IDs, oversized and malformed packets", Sync(()=>{
        var poses = new Pose[] {new(1, Vector3.UnitX), new(2, Vector3.UnitY)};
        byte[] data = SnapshotChannel.Encode(12, poses);
        True(SnapshotChannel.TryDecode(data, out var decoded));
        True(poses.SequenceEqual(decoded.Poses));
        True(!SnapshotChannel.TryDecode(data.AsSpan(1), out _));
        data.AsSpan(12,4).CopyTo(data.AsSpan(28));
        True(!SnapshotChannel.TryDecode(data, out _));
        Throws<ArgumentException>(() => SnapshotChannel.Encode(1, [poses[0], poses[0]]));
        Throws<ArgumentOutOfRangeException>(() => SnapshotChannel.Encode(1, new Pose[75]));
        Throws<ArgumentException>(() => SnapshotChannel.Encode(1, [new Pose(4, new(float.NaN))]));
    })),
    ("UDP loopback ignores stale ticks and supports cancellation", async ()=>{
        using var a = new SnapshotChannel(new(System.Net.IPAddress.Loopback, 0));
        using var b = new SnapshotChannel(new(System.Net.IPAddress.Loopback, 0));
        a.Connect(b.LocalEndpoint);
        b.Connect(a.LocalEndpoint);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        a.Send(9, []);
        Eq(9UL, (await b.ReceiveAsync(timeout.Token)).Tick);
        a.Send(9, []);
        a.Send(8, []);
        a.Send(10, []);
        Eq(10UL, (await b.ReceiveAsync(timeout.Token)).Tick);
        timeout.Cancel();
        await ThrowsAsync<OperationCanceledException>(async () => await b.ReceiveAsync(timeout.Token));
    }),
    ("frame history evicts oldest and plots in order", Sync(()=>{
        var history = new FrameHistory(3);
        foreach (int ms in new[]{90,0,5,10}) history.Record(TimeSpan.FromMilliseconds(ms));
        Eq(new FrameStats(3,5,10,10), history.Summarize());
        Eq(" =@", history.Plot(10));
        Throws<ArgumentOutOfRangeException>(() => history.Plot(0));
    })),
    ("UTF-8 builder failure preserves the terminator", Sync(()=>{
        var text = new Utf8Builder(stackalloc byte[16]);
        True(text.TryAppend("🚀"));
        True(text.TryAppend(int.MinValue));
        True(!text.TryAppend("!"));
        Eq("🚀-2147483648", Utf8Z.Read(text.Terminated));
        text.Clear();
        Eq(0, text.Length);
        Eq("", Utf8Z.Read(text.Terminated));
    })),
    ("bounded compressed blocks round trip and reject truncation", Sync(()=>{
        byte[] original = new byte[2048];
        new Random(42).NextBytes(original);
        byte[] block = CompressedBlock.Pack(original);
        True(original.SequenceEqual(CompressedBlock.Unpack(block)));
        Eq(0, CompressedBlock.Unpack(CompressedBlock.Pack([])).Length);
        Throws<InvalidDataException>(() => CompressedBlock.Unpack(block, 2047));
        Throws<InvalidDataException>(() => CompressedBlock.Unpack(block[..^1]));
    })),
    ("mesh compaction preserves UV seams and index order", Sync(()=>{
        var v = new MeshVertex(Vector3.Zero, Vector3.UnitZ, Vector2.Zero);
        var seam = v with { UV = Vector2.One };
        var mesh = MeshPacking.Compact(new MeshData([v, seam, v, v with { Position = Vector3.One }], [2,1,0]));
        Eq(2, mesh.Vertices.Length);
        Eq(seam, mesh.Vertices[1]);
        True(mesh.Indices.SequenceEqual(new uint[]{0,1,0}));
    })),
    ("UTF-8 native strings are strict, terminated and bounded", Sync(()=>{
        byte[] buffer = new byte[5];
        Eq(5, Utf8Z.Write("🚀", buffer));
        Eq("🚀", Utf8Z.Read(buffer));
        Throws<ArgumentException>(() => Utf8Z.Write("too long", buffer));
        Throws<ArgumentException>(() => Utf8Z.Write("a\0b", buffer));
        Throws<System.Text.EncoderFallbackException>(() => Utf8Z.Write("\ud800", buffer));
        Eq("🚀", Utf8Z.Read(buffer));
        Throws<FormatException>(() => Utf8Z.Read([65]));
        Throws<System.Text.DecoderFallbackException>(() => Utf8Z.Read([255, 0]));
        Eq("", Utf8Z.Read([0, 65]));
    })),
    ("localization selects parent and invariant templates with caller formatting", Sync(()=>{
        var catalog = new MessageCatalog([new("fr", "speed", "Vitesse {0:F1}"), new("", "speed", "Speed {0:F1}")]);
        Eq("Vitesse 2,5", catalog.Format(System.Globalization.CultureInfo.GetCultureInfo("fr-CA"), "speed", 2.5));
        Eq("Speed 2.5", catalog.Format(System.Globalization.CultureInfo.GetCultureInfo("en-US"), "speed", 2.5));
        Throws<KeyNotFoundException>(() => catalog.Format(System.Globalization.CultureInfo.InvariantCulture, "missing"));
        Throws<FormatException>(() => new MessageCatalog([new("", "bad", "{")]));
        Throws<ArgumentException>(() => new MessageCatalog([new("", "dup", "a"), new("", "dup", "b")]));
    })),
    ("event log filters by severity and preserves exception identity", Sync(()=>{
        var events = new List<LogEvent>();
        var log = new EventLog(events.Add, LogLevel.Warning);
        log.Write(LogLevel.Information, "scene", "loading");
        var error = new IOException();
        log.Write(LogLevel.Warning, "scene", "missing", error);
        Eq("scene", events.Single().Category);
        True(ReferenceEquals(error, events.Single().Exception));
    })),
    ("script precedence, signs, comments and remainder", Sync(()=>{
        Eq(11d, BrutalScript.Parse("# units\nreturn 20 / 2 / 5 + 3 * (4 - .5) - 7 % 2 - -0.5 - 1;").Run());
        Eq(2d, BrutalScript.Parse("return sqrt(abs(-4)) + sin(0) + cos(0) - 1;").Run());
    })),
    ("script calls read current globals and isolate runs", Sync(()=>{
        var script = BrutalScript.Parse("input x; let y = 2; fn f(a) = a * y; fn g(a) = f(a+1); y = y+x; return g(x);");
        Eq(12d, script.Run(2));
        Eq(6d, script.Run(1));
        Throws<ArgumentException>(() => script.Run());
        Throws<ArgumentException>(() => script.Run(double.NaN));
    })),
    ("script samples execute with host inputs", Sync(()=>{
        BrutalScript Load(string name) => BrutalScript.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name)));
        var health = Load("health.obr");
        Eq(70d, health.Run(100, 40, .25));
        Eq(0d, health.Run(10, 40, -1));
        Eq(8d, Load("camera.obr").Run(1, 2));
    })),
    ("script rejects malformed programs and unsafe arithmetic", Sync(()=>{
        foreach (string source in new[] { "return x;", "let x=1; let x=2; return x;", "return min(1);",
            "fn f(a,a)=a; return 0;", "fn f()=f(); return f();", "return 1; junk", "return 2", "return 1.2.3;" })
            Throws<FormatException>(() => BrutalScript.Parse(source));
        Throws<ArithmeticException>(() => BrutalScript.Parse("return 1/0;").Run());
        Throws<ArithmeticException>(() => BrutalScript.Parse("return sqrt(-1);").Run());
        Throws<FormatException>(() => BrutalScript.Parse("return " + new string('(', 60) + "0;"));
        Throws<InvalidOperationException>(() => BrutalScript.Parse("fn f()=1; return " + string.Concat(Enumerable.Repeat("f()+", 10001)) + "0;").Run());
    })),
    ("hash map reuses tombstones at the load limit without allocating", Sync(()=>{
        using var map = new NativeHashMap<CollisionKey,int>(4, size =>
            size == 4 ? new(size) : throw new OutOfMemoryException());
        for (int i = 0; i < 3; i++) True(map.Set(new(i), i));
        True(map.Remove(new(0)));
        True(!map.Set(new(2), 20)); // Search past the tombstone for an existing key.
        for (int i = 3; i < 1000; i++)
        {
            True(map.Set(new(i), i));
            Eq(3, map.Count);
            True(map.Remove(new(i)));
        }
        True(map.TryGetValue(new(2), out int value));
        Eq(20, value);
        Eq(4, map.Capacity);
    })),
    ("hash map preserves entries after failed growth or compaction", Sync(()=>{
        foreach (bool compact in new[] { false, true })
        {
            int calls = 0;
            using var map = new NativeHashMap<int,int>(4, size =>
            {
                if (++calls == 2) throw new OutOfMemoryException();
                return new(size);
            });
            // Keys 0, 1, 2 fill slots 0..2. Key 6 starts in the remaining empty slot.
            for (int i = 0; i < 3; i++) True(map.Set(i, i + 10));
            if (compact) { True(map.Remove(0)); True(map.Remove(1)); }
            Throws<OutOfMemoryException>(() => map.Set(6, 16));
            Eq(4, map.Capacity);
            Eq(compact ? 1 : 3, map.Count);
            True(!map.TryGetValue(6, out _));
            True(map.Set(6, 16));
            Eq(compact ? 4 : 8, map.Capacity);
            Eq(compact ? 2 : 4, map.Count);
            for (int i = 0; i < 3; i++)
            {
                bool present = map.TryGetValue(i, out int value);
                Eq(!compact || i == 2, present);
                if (present) Eq(i + 10, value);
            }
            True(map.TryGetValue(6, out int added));
            Eq(16, added);
        }
    })),
    ("Vulkan compatible memory packing respects alignment and type bits", Sync(()=>{
        var plan=VulkanMemoryPacking.Plan([new(100,64,7),new(20,256,6),new(17,16,14)]);
        Sequence(new ulong[]{0,256,288},plan.Offsets);Eq(305ul,plan.TotalBytes);Eq(6u,plan.CommonMemoryTypeBits);
        Eq(0u,VulkanMemoryPacking.Plan([new(1,1,1),new(1,1,2)]).CommonMemoryTypeBits);
        Throws<ArgumentException>(()=>VulkanMemoryPacking.Plan([new(1,3,1)]));
        Throws<OverflowException>(()=>VulkanMemoryPacking.Plan([new(ulong.MaxValue,1,1),new(1,64,1)]));
    })),
    ("OBJ imports indexed normals, negative references and UVs", Sync(()=>{
        string obj="v 0 0 0\nv 1 0 0\nv 0 1 0\nvt 0 0\nvt 1 0\nvt 0 1\nvn 0 0 1\nf 1/1/1 2/2/1 3/3/1\nf -3/1/1 -2/2/1 -1/3/1";
        var m=SceneAssetLoader.ReadObj(new StringReader(obj));Eq(3,m.Vertices.Length);Sequence(new uint[]{0,1,2,0,1,2},m.Indices.ToArray());Eq(new Vector2(0,1),m.Vertices[0].UV);
        var flat=SceneAssetLoader.ReadObj(new StringReader("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3"));Eq(Vector3.UnitZ,flat.Vertices[0].Normal);
        Throws<FormatException>(()=>SceneAssetLoader.ReadObj(new StringReader(obj+"\nf 1 2 99")));
    })),
    ("PNG decodes pixels, applies sub filter and rejects corrupted CRC", Sync(()=>{
        var bytes=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAFUlEQVR4nGP4z8DwHwQZgTQQMDIAAEbWB/sxQpmtAAAAAElFTkSuQmCC");
        var texture=SceneAssetLoader.ReadPng(new MemoryStream(bytes));Eq(2,texture.Width);Eq(2,texture.Height);
        Sequence(new byte[]{255,0,0,255,0,255,0,255,0,0,255,255,255,255,0,255},texture.Rgba.ToArray());
        bytes[45]^=1;Throws<FormatException>(()=>SceneAssetLoader.ReadPng(new MemoryStream(bytes)));
    })),
    ("general archetype migration preserves components and generation", Sync(()=>{
        var world=new ArchetypeWorld(3);var entities=Enumerable.Range(0,10).Select(i=>{var e=world.Create();world.Set(e,i);world.Set(e,(long)i*10);return e;}).ToArray();
        for(int i=0;i<entities.Length;i+=2)world.Set(entities[i],(float)i);
        world.Remove<long>(entities[2]);True(!world.TryGet<long>(entities[2],out _));True(world.TryGet<float>(entities[2],out float value));Eq(2f,value);
        int count=0;world.Visit<int,long>((e,a,b)=>{count+=e.Length;for(int i=0;i<a.Length;i++)Eq(a[i]*10L,b[i]);});
        Eq(9,count);Eq(10,world.Count);True(world.ArchetypeCount>=4);
        Throws<InvalidOperationException>(()=>world.Visit<int>((_,_)=>world.Create()));
        world.Destroy(entities[1]);True(!world.IsAlive(entities[1]));var newer=world.Create();Eq(entities[1].Slot,newer.Slot);True(newer.Generation!=entities[1].Generation);True(!world.TryGet<int>(newer,out _));
    })),
    ("general archetype randomized migration model", Sync(()=>{
        var world=new ArchetypeWorld(7);var random=new Random(41);var model=new Dictionary<ArchetypeWorld.Entity,(int? I,long? L)>();
        for(int i=0;i<7000;i++)
        {
            if(model.Count==0||model.Count<80&&random.Next(5)==0){model.Add(world.Create(),(null,null));}
            else
            {
                var e=model.Keys.ElementAt(random.Next(model.Count));var m=model[e];switch(random.Next(5)){
                    case 0:world.Set(e,i);m.I=i;model[e]=m;break;
                    case 1:world.Set(e,(long)i*3);m.L=i*3L;model[e]=m;break;
                    case 2:Eq(m.I.HasValue,world.Remove<int>(e));m.I=null;model[e]=m;break;
                    case 3:Eq(m.L.HasValue,world.Remove<long>(e));m.L=null;model[e]=m;break;
                    default:world.Destroy(e);model.Remove(e);True(!world.IsAlive(e));break;
                }
            }
            Eq(model.Count,world.Count);
            foreach(var (e,m) in model){Eq(m.I.HasValue,world.TryGet<int>(e,out int a));Eq(m.I??0,a);Eq(m.L.HasValue,world.TryGet<long>(e,out long b));Eq(m.L??0,b);}
        }
        var found=new HashSet<ArchetypeWorld.Entity>();world.Visit<int,long>((e,a,b)=>{for(int i=0;i<e.Length;i++){True(found.Add(e[i]));Eq(model[e[i]].I,a[i]);Eq(model[e[i]].L,b[i]);}});Eq(model.Count(p=>p.Value.I.HasValue&&p.Value.L.HasValue),found.Count);
    })),
    ("scene mesh and texture immutable validated data", Sync(()=>{
        var cube=MeshData.Cube();Eq(24,cube.Vertices.Length);Eq(36,cube.Indices.Length);True(cube.Indices.ToArray().All(i=>i<24));
        MeshVertex[] v=[new(Vector3.Zero,Vector3.UnitZ,new(0,0)),new(Vector3.UnitX,Vector3.UnitZ,new(1,0)),new(Vector3.UnitY,Vector3.UnitZ,new(0,1))];
        uint[] indices=[0,1,2];var mesh=new MeshData(v,indices);v[0]=default;indices[0]=99;Eq(0u,mesh.Indices[0]);Eq(Vector3.UnitZ,mesh.Vertices[0].Normal);
        Throws<ArgumentException>(()=>new MeshData(cube.Vertices,[0,1,99]));Throws<ArgumentException>(()=>new MeshData(v,[0,1,2]));
        byte[] pixels=[9,8,7,255];var t=new TextureData(1,1,pixels);pixels[0]=0;Eq((byte)9,t.Rgba[0]);Throws<ArgumentException>(()=>new TextureData(2,2,pixels));
        var cam=SceneCamera.Perspective(new(0,0,3),Vector3.Zero,MathF.PI/3,1);True(float.IsFinite(cam.M11));
        Throws<ArgumentException>(()=>SceneCamera.Perspective(Vector3.Zero,Vector3.Zero,1,1));
    })),
    ("persistent Vulkan desktop renders successive frames and rebuilds only on resize", Sync(()=>{
        if(Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_WSI")!="1"){Console.WriteLine("  Persistent WSI opt-in.");return;}
        using var window=GlfwWindow.TryCreate(200,160,"Persistent mesh WSI",out string? error);
        if(window is null)throw new Exception(error);
        window.PollEvents();
        var cursor = window.CursorPosition;
        True(double.IsFinite(cursor.X) && double.IsFinite(cursor.Y));
        _ = window.IsMouseButtonDown(0);
        Throws<ArgumentOutOfRangeException>(() => window.IsMouseButtonDown(8));
        var status=VulkanRuntime.SceneRenderer.TryCreate(128,96,[MeshData.Cube()],[TextureData.Checker(8,2)],out var renderer,out error,window:window);
        if(status!=VulkanSmokeStatus.Succeeded||renderer is null)throw new Exception($"Scene WSI {status}: {error}");
        using(renderer)
        {
            var vp=SceneCamera.Perspective(new(2,1.5f,3),Vector3.Zero,1,128f/96);
            int presented=0;
            for(int i=0;i<8;i++){window.PollEvents();var result=renderer.PresentFrame(new(vp,Vector3.UnitZ,.25f,new MeshDraw[]{new(0,0,Matrix4x4.CreateRotationY(i*.1f))}));if(result.Status!=VulkanPresentStatus.Presented)throw new Exception($"WSI {result.Status}: {result.Error}");presented++;}
            Eq(1ul,renderer.Stats.SwapchainBuilds);Eq(8ul,renderer.Stats.SubmittedFrames);
            window.Resize(256,192);var deadline=System.Diagnostics.Stopwatch.StartNew();
            do{window.PollEvents();if(window.FramebufferSize==(256,192))break;Thread.Sleep(5);}while(deadline.Elapsed<TimeSpan.FromSeconds(3));
            Eq((256,192),window.FramebufferSize);
            for(int i=0;i<4;i++){var frame=renderer.PresentFrame(new(vp,Vector3.UnitZ,.25f,new MeshDraw[]{new(0,0,Matrix4x4.CreateRotationY(i*.1f))}));Eq(VulkanPresentStatus.Presented,frame.Status);Eq(new SurfaceExtent(256,192),frame.Extent);presented++;}
            Eq(2ul,renderer.Stats.SwapchainBuilds);Eq(12ul,renderer.Stats.SubmittedFrames);
            Console.WriteLine($"  Persistent WSI: {presented} frames, {renderer.Stats.SwapchainBuilds} swapchains, one device on {renderer.DeviceName}");
        }
    })),
    ("persistent Vulkan textured indexed mesh, depth and frame tickets", Sync(()=>{
        var status=VulkanRuntime.SceneRenderer.TryCreate(128,128,[MeshData.Quad(),MeshData.Cube()],
            [new TextureData(2,2,[255,0,0,255,0,255,0,255,0,0,255,255,255,255,0,255]),TextureData.Solid(255,0,0),TextureData.Solid(0,255,0),TextureData.Checker(256,1).WithMipmaps(),
             new TextureData(1,1,[128,188,255,255],true)],out var renderer,out var error);
        if(status==VulkanSmokeStatus.Unavailable&&Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1"){Console.WriteLine($"  Scene integration skipped: {error}");return;}
        if(status!=VulkanSmokeStatus.Succeeded||renderer is null)throw new Exception($"Scene renderer {status}: {error}");
        using(renderer)
        {
            SceneFrame Frame(Vector3 light,float ambient,params MeshDraw[] draws)=>new(Matrix4x4.Identity,light,ambient,draws);
            var textured=Frame(Vector3.UnitZ,0,new MeshDraw(0,0,Matrix4x4.CreateTranslation(0,0,.2f)));
            var dark=Frame(-Vector3.UnitZ,.25f,new MeshDraw(0,1,Matrix4x4.CreateTranslation(0,0,.2f)));
            var a=renderer.SubmitFrame(textured);var b=renderer.SubmitFrame(dark);
            Throws<InvalidOperationException>(()=>renderer.SubmitFrame(textured));Throws<ArgumentException>(()=>renderer.Collect(a with{Renderer=-1}));
            var shaded=renderer.Collect(b);var checker=renderer.Collect(a);
            Pixel(checker,48,48,255,0,0);Pixel(checker,80,48,0,255,0);Pixel(checker,48,80,0,0,255);Pixel(checker,80,80,255,255,0);
            Pixel(shaded,64,64,64,0,0);Pixel(checker,2,2,6,10,18);Throws<InvalidOperationException>(()=>renderer.Collect(a));
            var near=new MeshDraw(0,1,Matrix4x4.CreateTranslation(0,0,.2f));var far=new MeshDraw(0,2,Matrix4x4.CreateTranslation(0,0,.7f));
            var first=renderer.Render(Frame(Vector3.UnitZ,0,near,far));var second=renderer.Render(Frame(Vector3.UnitZ,0,far,near));
            Pixel(first,64,64,255,0,0);Sequence(first.Rgba.ToArray(),second.Rgba.ToArray());
            var vp=SceneCamera.Perspective(new(1.6f,1.2f,2.5f),Vector3.Zero,1,1);
            var cube=renderer.Render(new(vp,Vector3.Normalize(new Vector3(1,1,2)),.15f,new MeshDraw[]{new(1,0,Matrix4x4.CreateRotationY(.4f))}));
            var colors=new HashSet<int>();var rgba=cube.Rgba.Span;for(int i=0;i<rgba.Length;i+=4)colors.Add((rgba[i]<<16)|(rgba[i+1]<<8)|rgba[i+2]);
            True(colors.Count>=5);True(cube.GpuMilliseconds is null||cube.GpuMilliseconds>=0);
            Throws<ArgumentException>(()=>renderer.SubmitFrame(Frame(Vector3.UnitZ,0,new MeshDraw(99,0,Matrix4x4.Identity))));
            Throws<ArgumentException>(()=>renderer.SubmitFrame(Frame(Vector3.UnitZ,0,new MeshDraw(0,0,Matrix4x4.CreateScale(0)))));
            for(int i=0;i<12;i++){var repeat=renderer.Render(textured);Sequence(checker.Rgba.ToArray(),repeat.Rgba.ToArray());}
            var reduced=renderer.Render(Frame(Vector3.UnitZ,0,new MeshDraw(0,3,Matrix4x4.CreateTranslation(0,0,.2f))));
            Pixel(reduced,64,64,133,129,98);
            Pixel(reduced,55,60,133,129,98);
            var linear=renderer.Render(Frame(Vector3.UnitZ,0,new MeshDraw(0,4,Matrix4x4.CreateTranslation(0,0,.2f))));
            Pixel(linear,64,64,55,128,255);
            Eq(19ul,renderer.Stats.SubmittedFrames);Eq(2,renderer.Stats.FrameSlots);
            True(renderer.Stats.GeometryBytes>0);True(renderer.Stats.TextureMemoryBlocks>=1&&renderer.Stats.TextureMemoryBlocks<=5);True(renderer.Stats.TextureReservedBytes>0);
            Console.WriteLine($"  Persistent offscreen: {renderer.Stats.SubmittedFrames} frames, GPU ms={cube.GpuMilliseconds}, {colors.Count} 3D pixel colors on {renderer.DeviceName}");
        }
        Throws<ObjectDisposedException>(()=>renderer.SubmitFrame(default));
    })),
    ("Vulkan swapchain policy clamps and handles minimized surfaces", Sync(()=>{
        var caps=new SwapchainCapabilities(2,3,new(uint.MaxValue,uint.MaxValue),new(32,32),new(1024,768),6);
        Eq<SwapchainChoice?>(new(3,new(1024,32),2),SwapchainPolicy.Choose(caps,new(2000,16)));
        Eq<SwapchainChoice?>(null,SwapchainPolicy.Choose(caps,new(0,32)));
        Eq<SwapchainChoice?>(new(2,new(640,480),1),SwapchainPolicy.Choose(caps with {MaxImages=2,Current=new(640,480),CompositeAlphaFlags=1},new(1,1)));
        Throws<ArgumentException>(()=>SwapchainPolicy.Choose(caps with {MaxImages=1},new(100,100)));
    })),
    ("Vulkan validation layer available when required", Sync(()=>{
        if(Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VALIDATION")!="1")return;
        var inspection=VulkanRuntime.Inspect();True(inspection.InstanceLayers.Contains("VK_LAYER_KHRONOS_validation"));
        True((Environment.GetEnvironmentVariable("VK_INSTANCE_LAYERS")??"").Contains("VK_LAYER_KHRONOS_validation",StringComparison.Ordinal));
    })),
    ("Vulkan native window surface and swapchain presentation", Sync(()=>{
        if(Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_WSI")!="1"){Console.WriteLine("  WSI opt-in: set OPENBRUTAL_REQUIRE_WSI=1 with a desktop display.");return;}
        using var window=GlfwWindow.TryCreate(200,160,"OpenBRUTAL WSI test",out string? error);
        if(window is null)throw new Exception(error);
        window.PollEvents();True(!window.ShouldClose);
        var result=VulkanRuntime.PresentTriangle(window);
        if(result.Status!=VulkanPresentStatus.Presented)throw new Exception($"WSI {result.Status}: {result.Error}");
        Eq(new SurfaceExtent(200,160),result.Extent);
        Throws<ArgumentOutOfRangeException>(()=>window.Resize(0,160));
        window.Resize(256,192);
        var deadline=System.Diagnostics.Stopwatch.StartNew();
        do {window.PollEvents();if(window.FramebufferSize==(256,192))break;Thread.Sleep(5);}while(deadline.Elapsed<TimeSpan.FromSeconds(3));
        Eq((256,192),window.FramebufferSize);
        var repeat=VulkanRuntime.PresentTriangle(window);
        Eq(VulkanPresentStatus.Presented,repeat.Status);Eq(new SurfaceExtent(256,192),repeat.Extent);
        window.Dispose();Throws<ObjectDisposedException>(()=>window.PollEvents());
        using var reopened=GlfwWindow.TryCreate(96,64,"OpenBRUTAL WSI teardown test",out error);
        if(reopened is null)throw new Exception(error);
        var final=VulkanRuntime.PresentTriangle(reopened);Eq(VulkanPresentStatus.Presented,final.Status);
        Eq(new SurfaceExtent(96,64),final.Extent);
        Console.WriteLine($"  Presented three native triangle frames (including resize and reopen) on {result.DeviceName}");
    })),
    ("guarded allocation alignment, accounting and disposal", Sync(()=>{
        var tracker=new AllocationTracker();
        using(var a=new GuardedNativeBuffer<int>(tracker,17,"test",128))
        {
            Eq(0L,(long)a.Address%128);True(a.Span.ToArray().All(x=>x==0));a.Span[16]=88;a.Validate();
            using var b=new GuardedNativeBuffer<byte>(tracker,3,"second");
            var snap=tracker.Snapshot();Eq(2,snap.LiveAllocations);Eq(71ul,snap.LiveRequestedBytes);
            True(snap.LiveReservedBytes>=71);Eq(snap.LiveReservedBytes,snap.PeakReservedBytes);
            Sequence(new[]{"test","second"},snap.Outstanding.Select(x=>x.Tag));
        }
        var end=tracker.Snapshot();Eq(0,end.LiveAllocations);Eq(0ul,end.LiveReservedBytes);Eq(2ul,end.ReleasedAllocations);
    })),
    ("guarded buffer detects prefix and suffix damage and still frees", Sync(()=>{
        var tracker=new AllocationTracker();
        var a=new GuardedNativeBuffer<int>(tracker,4);Marshal.WriteByte(a.Address-1,0);
        Throws<InvalidOperationException>(a.Validate);Throws<InvalidOperationException>(a.Dispose);a.Dispose();
        Throws<ObjectDisposedException>(()=>{_=a.Address;});
        var b=new GuardedNativeBuffer<int>(tracker,4);Marshal.WriteByte(b.Address+16,0);
        True(!b.GuardsIntact);Throws<InvalidOperationException>(b.Dispose);
        var snap=tracker.Snapshot();Eq(0,snap.LiveAllocations);Eq(2ul,snap.CorruptedAllocations);
    })),
    ("guarded allocation concurrent ledger stress", Sync(()=>{
        var ledger=new AllocationTracker();Parallel.For(0,1000,i=>{using var buffer=new GuardedNativeBuffer<int>(ledger,10);buffer.Span[0]=i;});
        var result=ledger.Snapshot();Eq(0,result.LiveAllocations);Eq(1000ul,result.TotalAllocations);Eq(1000ul,result.ReleasedAllocations);
    })),
    ("deferred GPU destruction follows serial and FIFO ties", Sync(()=>{
        var queue=new DeferredDisposalQueue();var sequence=new List<int>();
        queue.Retire(3,()=>sequence.Add(3));queue.Retire(1,()=>sequence.Add(1));queue.Retire(3,()=>sequence.Add(4));
        queue.AdvanceCompleted(2);Sequence(new[]{1},sequence);Eq(2,queue.PendingCount);
        queue.Retire(2,()=>sequence.Add(2));queue.AdvanceCompleted(3);Sequence(new[]{1,2,3,4},sequence);
        Eq(0,queue.PendingCount);Throws<ArgumentOutOfRangeException>(()=>queue.AdvanceCompleted(2));
    })),
    ("deferred destruction drains after callback failure", Sync(()=>{
        var queue=new DeferredDisposalQueue();int completed=0;
        queue.Retire(1,()=>throw new IOException());queue.Retire(1,()=>completed++);
        Throws<AggregateException>(()=>queue.AdvanceCompleted(1));Eq(1,completed);Eq(0,queue.PendingCount);
        queue.AdvanceCompleted(1);Eq(1,completed);
    })),
    ("chunk archetype visits contiguous arrays and swap-removes", Sync(()=>{
        var world=new ChunkWorld<int,long>(8);
        var handles=Enumerable.Range(0,19).Select(i=>world.Create(i,i*2L)).ToArray();
        Eq(3,world.ChunkCount);world.Destroy(handles[3]);Eq((18,36L),world.Get(handles[18]));
        var n=world.Create(100,200L);Eq(handles[3].Slot,n.Slot);True(!world.IsAlive(handles[3]));
        int count=0;world.VisitChunks((entities,first,second)=>{Eq(entities.Length,first.Length);for(int i=0;i<first.Length;i++){Eq(first[i]*2L,second[i]);first[i]++;count++;}});
        Eq(19,count);Eq((101,200L),world.Get(n));Throws<InvalidOperationException>(()=>world.Destroy(handles[3]));
        Throws<InvalidOperationException>(()=>world.VisitChunks((_,_,_)=>world.Create(1,2)));Eq(19,world.Count);
        True(!world.IsAlive(new ChunkWorld<int,long>().Create(0,0)));
    })),
    ("chunk archetype randomized dictionary model", Sync(()=>{
        var world=new ChunkWorld<int,long>(7);var expected=new Dictionary<ChunkWorld<int,long>.Handle,(int,long)>();var random=new Random(145);
        for(int i=0;i<6000;i++){
            if(expected.Count==0||(expected.Count<100&&random.Next(2)==0)){var h=world.Create(i,i*3L);expected.Add(h,(i,i*3L));}
            else {var h=expected.Keys.ElementAt(random.Next(expected.Count));Eq(expected[h],world.Get(h));world.Destroy(h);expected.Remove(h);True(!world.IsAlive(h));}
            Eq(expected.Count,world.Count);Eq((expected.Count+6)/7,world.ChunkCount);
        }
        var actual=new Dictionary<ChunkWorld<int,long>.Handle,(int,long)>();world.VisitChunks((e,a,b)=>{for(int i=0;i<e.Length;i++)actual.Add(e[i],(a[i],b[i]));});
        Eq(expected.Count,actual.Count);foreach(var e in expected)Eq(e.Value,actual[e.Key]);
    })),
    ("Vulkan graph barriers map real stage/access/layout flags", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("color",ResourceKind.Image)],[new("draw",new ResourceUse("color",ResourceUsage.ColorAttachmentWrite)),
            new("copy",new ResourceUse("color",ResourceUsage.TransferSource))]);
        var a=VulkanSynchronization.Translate(g.Barriers[0]);Eq(1u,a.SourceStages);Eq(0,a.OldImageLayout);Eq(2,a.NewImageLayout);
        var b=VulkanSynchronization.Translate(g.Barriers[1]);Eq(0x400u,b.SourceStages);Eq(0x100u,b.SourceAccess);
        Eq(0x1000u,b.DestinationStages);Eq(0x800u,b.DestinationAccess);Eq(6,b.NewImageLayout);
        Throws<NotSupportedException>(()=>VulkanSynchronization.Translate(g.Barriers[1] with {DestinationStages=PipelineStages.Present,NewLayout=ResourceLayout.Present}));
    })),
    ("alignment power-of-two and overflow", Sync(() => { Eq((nuint)64, Guard.AlignUp(33,64)); Throws<ArgumentOutOfRangeException>(() => Guard.AlignUp(1,3)); Throws<OverflowException>(() => Guard.AlignUp(nuint.MaxValue,64)); })),
    ("fixed step preserves backlog", Sync(() => { var c = new FixedStepClock(TimeSpan.FromMilliseconds(10),2); var frames = new List<ulong>(); Eq(2,c.Advance(TimeSpan.FromMilliseconds(35),f=>frames.Add(f.Frame))); Eq(15.0,c.Pending.TotalMilliseconds); Eq(1,c.Advance(TimeSpan.Zero,f=>frames.Add(f.Frame))); Sequence(new ulong[]{1,2,3},frames); })),
    ("buffer alignment, zeroing, mutation", Sync(() => { using var b = new NativeBuffer<long>(17,128); Eq(0L,(long)b.Address%128); True(b.Span.ToArray().All(v=>v==0)); b.Span[16]=42; Eq(42L,b.Span[16]); })),
    ("buffer zero length", Sync(() => { using var b=new NativeBuffer<byte>(0); Eq(0,b.Span.Length); Eq((nint)0,b.Address); })),
    ("buffer disposed", Sync(() => { var b=new NativeBuffer<int>(2); b.Dispose(); b.Dispose(); Throws<ObjectDisposedException>(()=>{ _=b.Span.Length; }); })),
    ("arena alignment and high-water", Sync(() => { using var a=new NativeArena(256); a.Allocate<byte>(3).Fill(7); a.Allocate<long>(2,16).Fill(11); Eq((nuint)32,a.Used); a.Reset(); Eq((nuint)0,a.Used); Eq((nuint)32,a.HighWatermark); })),
    ("arena failure preserves offset", Sync(() => { using var a=new NativeArena(64); a.Allocate<int>(4); Throws<OutOfMemoryException>(()=>a.Allocate<byte>(100)); Eq((nuint)16,a.Used); Throws<ArgumentOutOfRangeException>(()=>a.Allocate<int>(1,128)); })),
    ("arena reset clearing", Sync(() => { using var a=new NativeArena(64); a.Allocate<int>(4).Fill(5); a.Reset(clear:true); True(a.Allocate<int>(4,clear:false).ToArray().All(x=>x==0)); })),
    ("pool full and recycle", Sync(() => { using var p=new NativePool<int>(2); var a=p.Rent(3); var b=p.Rent(4); Throws<InvalidOperationException>(()=>p.Rent()); p.Return(a); var c=p.Rent(5); Eq(a.Slot,c.Slot); True(a.Generation!=c.Generation); Eq(5,p.Get(c)); Eq(4,p.Get(b)); Throws<InvalidOperationException>(()=>p.Return(a)); })),
    ("pool foreign handles and type identity", Sync(() => { using var p=new NativePool<int>(1); using var q=new NativePool<int>(1); using var r=new NativePool<long>(1); var a=p.Rent(); var b=q.Rent(); var c=r.Rent(); True(!p.IsAlive(b)); True(!p.IsAlive(c)); p.Set(a,99); Eq(99,p.Get(a)); })),
    ("pool randomized model", Sync(() => { using var p=new NativePool<int>(64); var r=new Random(420); var live=new Dictionary<PoolHandle,int>(); for(int i=0;i<10000;i++){ if(live.Count==0||(live.Count<64&&r.Next(2)==0)){int v=r.Next();live.Add(p.Rent(v),v);}else{var key=live.Keys.ElementAt(r.Next(live.Count));Eq(live[key],p.Get(key));p.Return(key);True(!p.IsAlive(key));live.Remove(key);} Eq(live.Count,p.Count); } })),
    ("vector growth and bounds", Sync(() => { using var v=new NativeVector<int>(0); for(int i=0;i<1000;i++)v.Add(i); Eq(1000,v.Count); Eq(999,v.Pop()); Eq(0,v.RemoveAtSwapBack(0)); Eq(998,v[0]); Throws<ArgumentOutOfRangeException>(()=>{_=v[-1];}); v.Clear(); Throws<InvalidOperationException>(()=>v.Pop()); })),
    ("vector randomized list model", Sync(() => { using var v=new NativeVector<int>(1); var l=new List<int>(); var r=new Random(73); for(int k=0;k<15000;k++){if(l.Count==0||r.Next(2)==0){int x=r.Next();l.Add(x);v.Add(x);}else{int i=r.Next(l.Count);Eq(l[i],v.RemoveAtSwapBack(i));l[i]=l[^1];l.RemoveAt(l.Count-1);} Sequence(l,v.Span.ToArray());} })),
    ("ring wraps and rejects overflow", Sync(() => { using var q=new NativeRingQueue<int>(2);True(q.TryEnqueue(1));True(q.TryEnqueue(2));True(!q.TryEnqueue(3));True(q.TryDequeue(out int a));Eq(1,a);True(q.TryEnqueue(3));True(q.TryDequeue(out a));Eq(2,a);True(q.TryDequeue(out a));Eq(3,a);True(!q.TryDequeue(out _)); })),
    ("ring randomized FIFO model", Sync(() => { using var q=new NativeRingQueue<int>(17);var m=new Queue<int>();var r=new Random(21);for(int i=0;i<10000;i++){if(r.Next(2)==0){bool ok=q.TryEnqueue(i);Eq(m.Count<17,ok);if(ok)m.Enqueue(i);}else{bool ok=q.TryDequeue(out int x);Eq(m.TryDequeue(out int y),ok);Eq(y,x);}Eq(m.Count,q.Count);} })),
    ("hash map growth, update and deletion", Sync(()=>{using var m=new NativeHashMap<int,long>(4);for(int i=0;i<1000;i++)True(m.Set(i,i*2L));Eq(1000,m.Count);True(!m.Set(400,77));True(m.TryGetValue(400,out long v));Eq(77L,v);for(int i=0;i<500;i++)True(m.Remove(i));True(!m.TryGetValue(400,out _));for(int i=500;i<1000;i++){True(m.TryGetValue(i,out v));Eq(i*2L,v);}m.Clear();Eq(0,m.Count);})),
    ("hash map constant hash collision and tombstones", Sync(()=>{using var m=new NativeHashMap<CollisionKey,int>(4);for(int i=0;i<50;i++)m.Set(new(i),i);for(int i=0;i<50;i+=2)m.Remove(new(i));for(int i=1;i<50;i+=2){True(m.TryGetValue(new(i),out int v));Eq(i,v);}for(int i=50;i<250;i++)m.Set(new(i),i);Eq(225,m.Count);})),
    ("hash map randomized dictionary model", Sync(()=>{using var m=new NativeHashMap<int,int>(4);var d=new Dictionary<int,int>();var r=new Random(93);for(int i=0;i<20000;i++){int k=r.Next(-200,200);switch(r.Next(3)){case 0:int v=r.Next();Eq(!d.ContainsKey(k),m.Set(k,v));d[k]=v;break;case 1:Eq(d.Remove(k),m.Remove(k));break;default:Eq(d.TryGetValue(k,out int a),m.TryGetValue(k,out int b));Eq(a,b);break;}Eq(d.Count,m.Count);}foreach(var pair in d){True(m.TryGetValue(pair.Key,out int v));Eq(pair.Value,v);}})),
    ("native loading missing library", Sync(() => True(!NativeModule.TryLoad("openbrutal-test-does-not-exist-017",out _)))),
    ("native C ABI call", Sync(() => { using var m=NativeModule.Load(CLibrary()); True(m.HasExport("abs")); True(!m.HasExport("openbrutal_missing_abc")); Eq(42,m.Invoke<AbsFn,int>("abs",f=>f(-42))); })),
    ("native dispose while borrowed", Sync(() => { var m=NativeModule.Load(CLibrary()); Eq(7,m.Invoke<AbsFn,int>("abs",f=>{m.Dispose();return f(-7);}));Throws<ObjectDisposedException>(()=>m.HasExport("abs")); })),
    ("SRT and quaternion convention", Sync(() => { var t=new Transform(new Vector3(10,0,0),Quaternion.CreateFromAxisAngle(Vector3.UnitZ,MathF.PI/2),new Vector3(2));var v=t.TransformPoint(Vector3.UnitX);Near(10,v.X);Near(2,v.Y); })),
    ("invalid quaternion", Sync(() => Throws<InvalidOperationException>(()=>new Transform(Vector3.Zero,default,Vector3.One).ToMatrix()))),
    ("AABB intersects and tangent", Sync(() => { var a=new Aabb(Vector3.Zero,Vector3.One);True(a.Contains(Vector3.One));True(a.Intersects(new Aabb(Vector3.One,new Vector3(2))));True(!a.Intersects(new Aabb(new Vector3(2),new Vector3(3))));True(a.IntersectRay(new Vector3(-1,1,0),Vector3.UnitX,out float distance));Near(1,distance); })),
    ("AABB parallel, inside, zero and negative rays", Sync(() => { var a=new Aabb(Vector3.Zero,Vector3.One);True(!a.IntersectRay(new Vector3(2,2,0),Vector3.UnitX,out _));True(a.IntersectRay(new Vector3(.5f),Vector3.UnitX,out float d));Near(0,d);True(a.IntersectRay(new Vector3(2,.5f,.5f),-Vector3.UnitX,out d));Near(1,d);True(!a.IntersectRay(Vector3.Zero,Vector3.Zero,out _)); })),
    ("AABB rejects NaN", Sync(()=>Throws<ArgumentException>(()=>new Aabb(new Vector3(float.NaN),Vector3.One)))),
    ("job dependency order", async () => { int a=0,b=0; var graph=new JobGraph([new Job("child",_=>{Eq(1,a);Eq(1,b);return ValueTask.CompletedTask;},"a","b"), new Job("a",_=>{a=1;return ValueTask.CompletedTask;}),new Job("b",_=>{b=1;return ValueTask.CompletedTask;})]); Eq(2,graph.Levels.Count);await graph.RunAsync(2); }),
    ("job cycles and missing dependencies", Sync(()=>{Throws<ArgumentException>(()=>new JobGraph([new Job("x",Noop,"y"),new Job("y",Noop,"x")]));Throws<ArgumentException>(()=>new JobGraph([new Job("x",Noop,"absent")]));Throws<ArgumentException>(()=>new JobGraph([new Job("x",Noop),new Job("x",Noop)]));})),
    ("job failure skips dependent", async () => { bool ran=false;var g=new JobGraph([new Job("a",_=>throw new InvalidOperationException()),new Job("b",_=>{ran=true;return ValueTask.CompletedTask;},"a")]);await ThrowsAsync<InvalidOperationException>(()=>g.RunAsync(2));True(!ran); }),
    ("job pre-cancelled", async () => { using var c=new CancellationTokenSource();c.Cancel();var g=new JobGraph([new Job("a",_=>throw new Exception("must not run"))]);await ThrowsAsync<OperationCanceledException>(()=>g.RunAsync(2,c.Token)); }),
    ("job bounded workers", async () => { int active=0,peak=0,complete=0;object gate=new();var g=new JobGraph(Enumerable.Range(0,20).Select(i=>new Job(i.ToString(),async token=>{lock(gate){active++;peak=Math.Max(peak,active);}await Task.Delay(5,token);lock(gate){active--;complete++;}})));await g.RunAsync(3);Eq(20,complete);True(peak<=3&&peak>=1); }),
    ("job graph snapshots dependencies", Sync(()=>{string[] deps=["a"];var g=new JobGraph([new Job("a",Noop),new Job("b",Noop,deps)]);deps[0]="bad";Sequence(new[]{"b"},g.Levels[1]);})),
    ("scheduler releases successor before unrelated slow job", async () =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var graph = new JobGraph([
            new Job("slow", async ct => await gate.Task.WaitAsync(ct)),
            new Job("quick", Noop),
            new Job("successor", _ => { started.TrySetResult(); return ValueTask.CompletedTask; }, "quick")
        ]);
        Task run = graph.RunAsync(2);
        try { await started.Task.WaitAsync(TimeSpan.FromSeconds(5)); True(!run.IsCompleted); }
        finally { gate.TrySetResult(); await run.WaitAsync(TimeSpan.FromSeconds(5)); }
    }),
    ("scheduler fan-in releases exactly once", async () =>
    {
        int done = 0, child = 0;
        var roots = Enumerable.Range(0, 128).Select(i => new Job($"root{i}", _ => { Interlocked.Increment(ref done); return ValueTask.CompletedTask; })).ToArray();
        var graph = new JobGraph(roots.Append(new Job("join", _ => { Eq(128, Volatile.Read(ref done)); Interlocked.Increment(ref child); return ValueTask.CompletedTask; }, roots.Select(r => r.Id).ToArray())));
        await graph.RunAsync(16).WaitAsync(TimeSpan.FromSeconds(5));
        Eq(1, child);
    }),
    ("scheduler parallel graph reuse", async () =>
    {
        int count = 0;
        var graph = new JobGraph(Enumerable.Range(0, 128).Select(i => new Job(i.ToString(), _ => { Interlocked.Increment(ref count); return ValueTask.CompletedTask; }, i == 0 ? [] : [(i-1).ToString()])));
        await Task.WhenAll(graph.RunAsync(4), graph.RunAsync(2), graph.RunAsync(1)).WaitAsync(TimeSpan.FromSeconds(5));
        Eq(384, count);
    }),
    ("scheduler deterministic single-worker order", async () =>
    {
        var order = new List<string>();
        Job JobFor(string name, params string[] deps) => new(name, _ => { order.Add(name); return ValueTask.CompletedTask; }, deps);
        var graph = new JobGraph([JobFor("a"), JobFor("b"), JobFor("c", "a"), JobFor("d", "b"), JobFor("e","c","d")]);
        await graph.RunAsync(1); Sequence(new[]{"a","b","c","d","e"}, order);
        order.Clear(); await graph.RunAsync(1); Sequence(new[]{"a","b","c","d","e"},order);
    }),
    ("scheduler cancellation drains running job and skips dependent", async () =>
    {
        using var cts = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int ended = 0, dependent = 0;
        var graph = new JobGraph([
            new Job("root", async ct => { started.SetResult(); try { await Task.Delay(Timeout.Infinite, ct); } finally { Interlocked.Increment(ref ended); } }),
            new Job("child", _ => { Interlocked.Increment(ref dependent); return ValueTask.CompletedTask; }, "root")]);
        var run = graph.RunAsync(2, cts.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5)); cts.Cancel();
        await ThrowsAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(5)));
        Eq(1, ended); Eq(0, dependent);
    }),
    ("scheduler first failure preserved and active worker drained", async () =>
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int ended = 0, child = 0;
        var graph = new JobGraph([
            new Job("active", async ct => { started.SetResult(); try { await Task.Delay(Timeout.Infinite, ct); } finally { Interlocked.Increment(ref ended); } }),
            new Job("fail", async ct => { await started.Task.WaitAsync(ct); throw new IOException("original failure"); }),
            new Job("child", _ => { Interlocked.Increment(ref child); return ValueTask.CompletedTask; }, "fail")]);
        await ThrowsAsync<IOException>(() => graph.RunAsync(2).WaitAsync(TimeSpan.FromSeconds(5)));
        Eq(1, ended); Eq(0, child);
    }),
    ("scheduler empty and wave baseline", async () =>
    {
        await new JobGraph([]).RunAsync(1); int complete=0;
        var g=new JobGraph([new Job("a", _=>{complete=1;return ValueTask.CompletedTask;}),new Job("b", _=>{Eq(1,complete);complete=2;return ValueTask.CompletedTask;},"a")]);
        await g.RunWavesAsync(2); Eq(2,complete);
    }),
    ("scheduler seeded random DAG stress", async () =>
    {
        var r = new Random(205); const int size=300;
        int[][] deps = Enumerable.Range(0,size).Select(i=>Enumerable.Range(0,i).Where(_=>r.Next(20)==0).ToArray()).ToArray();
        for (int trial=0;trial<8;trial++)
        {
            int[] seen = new int[size];
            var jobs=Enumerable.Range(0,size).Select(i=>new Job(i.ToString(),_=>{
                foreach(int d in deps[i])Eq(1,Volatile.Read(ref seen[d]));
                Eq(1,Interlocked.Increment(ref seen[i]));return ValueTask.CompletedTask;
            },deps[i].Select(x=>x.ToString()).ToArray())).Reverse().ToArray();
            await new JobGraph(jobs).RunAsync(8).WaitAsync(TimeSpan.FromSeconds(5));
            True(seen.All(x=>x==1));
        }
    }),
    ("ECS spawn and query", Sync(()=>{var w=new World();var a=w.Create();var b=w.Create();w.Set(a,1);w.Set(b,2);w.Set(a,1.0f);Sequence(new[]{a},w.Query<int,float>());True(w.TryGet<int>(b,out int v));Eq(2,v);Eq(2,w.Count);})),
    ("ECS destroy retires handles and removes components", Sync(()=>{var w=new World();var a=w.Create();w.Set(a,3);w.Destroy(a);var b=w.Create();Eq(a.Index,b.Index);True(!w.IsAlive(a));True(!w.TryGet<int>(b,out _));Throws<InvalidOperationException>(()=>w.Set(a,3));})),
    ("ECS sparse swap and foreign entity", Sync(()=>{var a=new World();var b=new World();var e=a.Create();var f=a.Create();a.Set(e,1);a.Set(f,2);a.Remove<int>(e);True(a.TryGet<int>(f,out int v));Eq(2,v);Throws<InvalidOperationException>(()=>a.Set(b.Create(),1));})),
    ("render graph sorts and records lifetimes", Sync(()=>{var g=RenderGraph.Compile([new RenderPass("lighting",["depth"],["color"]),new RenderPass("geometry",["vertices"],["depth"]),new RenderPass("present",["color"],[])],["vertices"]);Sequence(new[]{"geometry","lighting","present"},g.Order);Eq(new ResourceLifetime("depth",0,1,false),g.Lifetimes.Single(x=>x.Resource=="depth"));})),
    ("render graph rejects ambiguous/cyclic dependencies", Sync(()=>{Throws<ArgumentException>(()=>RenderGraph.Compile([new RenderPass("p",["x"],[])]));Throws<ArgumentException>(()=>RenderGraph.Compile([new RenderPass("p",["x"],["y"]),new RenderPass("q",["y"],["x"])]));Throws<ArgumentException>(()=>RenderGraph.Compile([new RenderPass("p",[],["x"]),new RenderPass("q",[],["x"])]));})),
    ("sync graph initial image and RAW layout transition", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("image",ResourceKind.Image)],
            [new("read",new ResourceUse("image",ResourceUsage.FragmentSampled)),new("write",new ResourceUse("image",ResourceUsage.ColorAttachmentWrite))]);
        Sequence(new[]{"write","read"},g.Graph.Order); Eq(2,g.Barriers.Count);
        var a=g.Barriers[0]; Eq(ResourceLayout.Undefined,a.OldLayout); Eq(ResourceLayout.ColorAttachment,a.NewLayout); Eq(ResourceHazard.LayoutTransition,a.Hazard);
        var b=g.Barriers[1]; Eq(ResourceHazard.ReadAfterWrite|ResourceHazard.LayoutTransition,b.Hazard); Eq(ResourceAccess.ColorWrite,b.SourceAccess); Eq(ResourceAccess.SampledRead,b.DestinationAccess);
    })),
    ("sync graph later readers retain earlier write scope", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("img",ResourceKind.Image)],[
            new("produce",new ResourceUse("img",ResourceUsage.TransferDestination)),
            new("fragment",new ResourceUse("img",ResourceUsage.FragmentSampled)),
            new("compute",new ResourceUse("img",ResourceUsage.ComputeSampled))]);
        var last=g.Barriers[^1]; Eq(ResourceHazard.ReadAfterWrite,last.Hazard);
        True(last.SourceAccess.HasFlag(ResourceAccess.TransferWrite)); True(last.SourceStages.HasFlag(PipelineStages.FragmentShader)); Eq(PipelineStages.ComputeShader,last.DestinationStages);
    })),
    ("sync graph imported host-written buffer", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("upload",ResourceKind.Buffer,ResourceUsage.HostWrite)],
            [new("draw",new ResourceUse("upload",ResourceUsage.VertexInput))]);
        Eq(1,g.Barriers.Count); var b=g.Barriers[0]; Eq(ResourceHazard.ReadAfterWrite,b.Hazard);
        Eq(ResourceLayout.NotApplicable,b.NewLayout); Eq(PipelineStages.Host,b.SourceStages); Eq(ResourceAccess.VertexRead,b.DestinationAccess);
    })),
    ("sync graph imported read-read same layout no hazard", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("vertices",ResourceKind.Buffer,ResourceUsage.VertexInput)],
            [new("drawA",new ResourceUse("vertices",ResourceUsage.VertexInput)),new("drawB",new ResourceUse("vertices",ResourceUsage.VertexInput))]);
        Eq(0,g.Barriers.Count);
    })),
    ("sync graph transient buffer write needs no layout transition", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("buffer",ResourceKind.Buffer)],
            [new("copy",new ResourceUse("buffer",ResourceUsage.TransferDestination)),new("map",new ResourceUse("buffer",ResourceUsage.HostRead))]);
        Eq(1,g.Barriers.Count); Eq(ResourceAccess.HostRead,g.Barriers[0].DestinationAccess);
    })),
    ("sync graph invalid usage and declarations", Sync(()=>{
        Throws<ArgumentException>(()=>ResourceSynchronization.Describe(ResourceKind.Buffer,ResourceUsage.ColorAttachmentWrite));
        Throws<ArgumentException>(()=>ResourceSynchronization.Describe(ResourceKind.Image,ResourceUsage.VertexInput));
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([new("x",ResourceKind.Buffer),new("x",ResourceKind.Buffer)],[]));
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([],[new("read",new ResourceUse("missing",ResourceUsage.VertexInput))]));
    })),
    ("sync graph rejects missing writers and duplicate usage", Sync(()=>{
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([new("x",ResourceKind.Buffer)],[new("read",new ResourceUse("x",ResourceUsage.VertexInput))]));
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([new("x",ResourceKind.Buffer)],[new("pass",new ResourceUse("x",ResourceUsage.TransferDestination),new ResourceUse("x",ResourceUsage.VertexInput))]));
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([new("x",ResourceKind.Buffer,ResourceUsage.HostWrite)],[new("write",new ResourceUse("x",ResourceUsage.TransferDestination))]));
    })),
    ("sync graph present transition retains old writers", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("frame",ResourceKind.Image)],[new("draw",new ResourceUse("frame",ResourceUsage.ColorAttachmentWrite)),new("present",new ResourceUse("frame",ResourceUsage.Present))]);
        var b=g.Barriers[^1];Eq(ResourceLayout.Present,b.NewLayout);Eq(ResourceAccess.ColorWrite,b.SourceAccess);
    })),
    ("Vulkan queue selection and implicit transfer support", Sync(()=>{
        var devices=new[]{new VulkanDeviceInfo(0,"cpu",VulkanDeviceType.Cpu,new(1,0,0),0,0,[new(0,VulkanQueueCapabilities.Graphics,1)]),
        new VulkanDeviceInfo(1,"gpu",VulkanDeviceType.DiscreteGpu,new(1,0,0),1,2,[new(0,VulkanQueueCapabilities.Graphics|VulkanQueueCapabilities.Compute,1),new(1,VulkanQueueCapabilities.Transfer,1),new(2,VulkanQueueCapabilities.Compute,0)])};
        Eq<VulkanDeviceSelection?>(new(1,1),VulkanDeviceSelector.Select(devices,VulkanQueueCapabilities.Transfer));
        Eq<VulkanDeviceSelection?>(new(1,0),VulkanDeviceSelector.Select(devices,VulkanQueueCapabilities.Graphics|VulkanQueueCapabilities.Transfer));
        Eq<VulkanDeviceSelection?>(null,VulkanDeviceSelector.Select(devices[..1],VulkanQueueCapabilities.Compute));
        Throws<ArgumentOutOfRangeException>(()=>VulkanDeviceSelector.Select(devices,VulkanQueueCapabilities.None));
    })),
    ("Vulkan ABI structure sizes and member offsets", Sync(VerifyVulkanAbi)),
    ("Vulkan native buffer fill and readback", Sync(()=>{
        Throws<ArgumentOutOfRangeException>(()=>VulkanRuntime.RunBufferFill(wordCount:0));
        var result=VulkanRuntime.RunBufferFill(0xA1B2C3D4,4096);
        if(result.Status==VulkanSmokeStatus.Unavailable && Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1")
        { Console.WriteLine($"  Vulkan integration skipped: {result.Error}"); return; }
        if(result.Status!=VulkanSmokeStatus.Succeeded)throw new Exception($"Vulkan smoke {result.Status}: {result.Error}");
        Eq(4096,result.VerifiedWords);Eq(0xA1B2C3D4u,result.Pattern);True(result.DeviceName is not null);
        Console.WriteLine($"  Verified {result.VerifiedWords} GPU-written words on {result.DeviceName}");
        var repeat=VulkanRuntime.RunBufferFill(0x12345678,257);
        Eq(VulkanSmokeStatus.Succeeded,repeat.Status);Eq(257,repeat.VerifiedWords);
    })),
    ("Vulkan graphics triangle and screenshot readback", Sync(()=>{
        Throws<ArgumentOutOfRangeException>(()=>VulkanRuntime.RenderTriangle(0,64));
        Throws<ArgumentOutOfRangeException>(()=>VulkanRuntime.RenderTriangle(64,4096));
        var result=VulkanRuntime.RenderTriangle(127,93);
        if(result.Status==VulkanSmokeStatus.Unavailable && Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1")
        { Console.WriteLine($"  Vulkan graphics skipped: {result.Error}"); return; }
        if(result.Status!=VulkanSmokeStatus.Succeeded)throw new Exception($"Vulkan graphics {result.Status}: {result.Error}");
        Eq(127*93*4,result.Rgba.Length);
        True(result.TrianglePixels>2800 && result.TrianglePixels<3400);
        Sequence(new byte[]{0,0,255,255},result.Rgba.Span[..4].ToArray());
        Sequence(new byte[]{255,64,0,255},result.Rgba.Span.Slice((46*127+63)*4,4).ToArray());
        using var ppm=new MemoryStream(); result.WritePpm(ppm); Eq(127*93*3+14,(int)ppm.Length);
        var repeat=VulkanRuntime.RenderTriangle(127,93);
        Eq(VulkanSmokeStatus.Succeeded,repeat.Status); Sequence(result.Rgba.ToArray(),repeat.Rgba.ToArray());
        Console.WriteLine($"  Verified {result.Width*result.Height} RGBA pixels, {result.TrianglePixels} triangle pixels on {result.DeviceName}");
    })),
    ("Vulkan version decoding", Sync(()=>Eq(new VulkanVersion(1,3,280),VulkanVersion.Decode((1u<<22)|(3u<<12)|280u)))),
    ("Vulkan optional loader probe", Sync(()=>{var result=VulkanProbe.Probe();if(result.PhysicalDeviceCount is not null){True(result.LoaderAvailable);True(result.ApiVersion is not null);Eq<string?>(null,result.Error);}else{True(result.Error is not null);Console.WriteLine($"  Vulkan integration unavailable: {result.Error}");}}))
};

int failures=0;
foreach(var test in tests)
{
    try { await test.Run(); Console.WriteLine($"PASS {test.Name}"); }
    catch(Exception e) { failures++; Console.Error.WriteLine($"FAIL {test.Name}: {e}"); }
}
Console.WriteLine($"{tests.Length-failures}/{tests.Length} tests passed.");
return failures==0?0:1;

static Func<Task> Sync(Action action)=>()=>{action();return Task.CompletedTask;};
static ValueTask Noop(CancellationToken _)=>ValueTask.CompletedTask;
static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, got {actual}.");}
static void True(bool value){if(!value)throw new Exception("Condition was false.");}
static void Near(float a,float b){if(!float.IsFinite(b)||MathF.Abs(a-b)>1e-4f)throw new Exception($"Expected {a}, got {b}.");}
static void Sequence<T>(IEnumerable<T> a,IEnumerable<T> b){if(!a.SequenceEqual(b))throw new Exception("Sequences differ.");}
static void Throws<T>(Action a) where T:Exception {try{a();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
static async Task ThrowsAsync<T>(Func<Task> a) where T:Exception {try{await a();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
static void Pixel(SceneImage image,int x,int y,int r,int g,int b)
{
    var p=image.Rgba.Span.Slice((y*image.Width+x)*4,4);
    if(Math.Abs(p[0]-r)>1||Math.Abs(p[1]-g)>1||Math.Abs(p[2]-b)>1||p[3]!=255)
        throw new Exception($"Pixel ({x},{y}): expected {r},{g},{b},255; got {p[0]},{p[1]},{p[2]},{p[3]}.");
}
static void VerifyVulkanAbi()
{
    string? fixture=Environment.GetEnvironmentVariable("OPENBRUTAL_VULKAN_ABI_FIXTURE");
    if(fixture is null && OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture==Architecture.X64)
        fixture=Path.Combine(AppContext.BaseDirectory,"layout-linux-x64.txt");
    if(fixture is null){Console.WriteLine("  No native layout fixture for this platform; skipped.");return;}
    int checks=0;
    var assembly=typeof(VulkanRuntime).Assembly;
    foreach(string line in File.ReadLines(fixture))
    {
        string[] parts=line.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length!=3)throw new Exception("Invalid ABI fixture row: "+line);
        string[] member=parts[0].Split('.');
        Type t=assembly.GetType("OpenBrutal.Vulkan.Generated."+member[0],throwOnError:true)!;
        long actual=parts[1]=="size"?Marshal.SizeOf(t):Marshal.OffsetOf(t,member[1]).ToInt64();
        long expected=long.Parse(parts[2],System.Globalization.CultureInfo.InvariantCulture);
        if(actual!=expected)throw new Exception($"{parts[0]} {parts[1]}: C {expected}, managed {actual}");
        checks++;
    }
    True(checks>=717);Console.WriteLine($"  Verified {checks} native C layout values.");
}
static string CLibrary()=>OperatingSystem.IsWindows()?"ucrtbase.dll":"libc.so.6";

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int AbsFn(int value);

readonly record struct CollisionKey(int Value) { public override int GetHashCode() => 1; }

sealed class FragmentedStream : MemoryStream
{
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
}

sealed class PausedReadStream : MemoryStream
{
    private bool started;
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (!started) { started=true; buffer.Span[0]=12; return 1; }
        await Task.Delay(Timeout.Infinite,cancellationToken);
        return 0;
    }
}
