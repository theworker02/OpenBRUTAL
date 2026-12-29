using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Scripting;
using OpenBrutal.Vulkan;

internal static class ForgeDemo
{
    public static void Render(string output, BrutalScript rule, double time, LitSphere[] spheres, StudioLight[] lights)
    {
        const int width = 1200, height = 720;
        var eye = new Vector3(3.5f,7.6f,10);
        var vp = SceneCamera.Perspective(eye,new(.32f,.6f,0),.57f,(float)width/height);
        var lighting = new SceneLighting(eye,new(.05f,.07f,.12f),(float)rule.Run(7,time),lights,spheres);
        var textures = new List<TextureData> { Floor() };
        var draws = new List<MeshDraw>
        {
            new(0,0,Matrix4x4.CreateScale(48,.1f,48)*Matrix4x4.CreateTranslation(0,-.05f,0))
                { Material = new SurfaceMaterial(.32f,.44f) }
        };
        for (int i=0; i<spheres.Length; i++)
        {
            var s = spheres[i];
            var model = Matrix4x4.CreateScale(s.Radius)*Matrix4x4.CreateTranslation(s.Center);
            var material = new SurfaceMaterial((float)rule.Run(9+i,time),s.Metal,i<3 ? 6 : 0,i+1);
            draws.Add(new(1,textures.Count,model) { Material = material });
            textures.Add(TextureData.Solid(Byte(s.Color.X),Byte(s.Color.Y),Byte(s.Color.Z)));
        }
        var status = VulkanRuntime.SceneRenderer.TryCreate(width*2,height*2,
            [MeshData.Cube(),MeshData.Sphere(96,48)],textures,TextureFilter.Trilinear,out var renderer,out var error);
        if (status != VulkanSmokeStatus.Succeeded || renderer == null)
            throw new InvalidOperationException(error ?? "Vulkan renderer unavailable.");
        using (renderer)
        {
            var frame = new SceneFrame(vp,Vector3.UnitY,0,draws.ToArray()) { Lighting = lighting };
            var image = renderer.Render(frame);
            var linear = new TextureData(width*2,height*2,image.Rgba.Span).WithMipmaps().GetMipLevel(1);
            using var stream = File.Open(output,FileMode.CreateNew,FileAccess.Write);
            SceneAssetLoader.WritePng(stream,linear.ToSrgb());
            Console.WriteLine($"Forge on {renderer.DeviceName}: {lights.Length} lights, {spheres.Length} proxies.");
        }
        static byte Byte(float c) => (byte)MathF.Round(c*255);
    }

    private static TextureData Floor()
    {
        const int size=2048;
        var pixels=new byte[size*size*4];
        for(int y=0;y<size;y++)
        for(int x=0;x<size;x++)
        {
            int i=4*(y*size+x);
            bool seam=x%64==0 || y%64==0;
            pixels[i]=(byte)(seam ? 6 : 19);
            pixels[i+1]=(byte)(seam ? 8 : 25);
            pixels[i+2]=(byte)(seam ? 12 : 37);
            pixels[i+3]=255;
        }
        return new TextureData(size,size,pixels).WithMipmaps();
    }
}
