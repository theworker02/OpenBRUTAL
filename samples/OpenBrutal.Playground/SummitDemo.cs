using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Scripting;
using OpenBrutal.Vulkan;

internal static class SummitDemo
{
    public static void Bake(string scriptPath, string destination)
    {
        var rule = BrutalScript.Parse(File.ReadAllText(scriptPath));
        var mesh = HeightField.Build(193, 193, (u,v) => (float)rule.Run(u,v));
        using var file = File.Open(destination, FileMode.CreateNew, FileAccess.Write);
        string digest = MeshArchive.Write(file, mesh);
        Console.WriteLine($"{mesh.Vertices.Length} vertices, {mesh.Indices.Length / 3} triangles. SHA-256 {digest}");
    }

    public static void Render(string source, string destination)
    {
        using var stream = File.OpenRead(source);
        var mesh = MeshArchive.Read(stream);
        var points = mesh.Vertices.ToArray();
        // Map elevation to an opaque color ramp without changing the archived UVs.
        for (int i = 0; i < points.Length; i++)
            points[i] = points[i] with { UV = new(Math.Clamp(points[i].Position.Y, .001f, .999f), .5f) };
        var surface = new MeshData(points, mesh.Indices);
        var pixels = new byte[512 * 4];
        for (int i = 0; i < 512; i++)
        {
            float h = i / 512f;
            Vector3 color = h switch
            {
                < .033f => new(13, 64, 95),
                < .055f => new(38, 169, 182),
                < .08f => new(242, 190, 120),
                < .20f => new(67, 174, 135),
                < .34f => new(39, 122, 112),
                < .47f => new(197, 98, 66),
                < .57f => new(240, 150, 86),
                _ => new(249, 244, 223)
            };
            if (i > 20 && i % 20 == 0) color *= .68f;
            pixels[i*4] = (byte)color.X;
            pixels[i*4+1] = (byte)color.Y;
            pixels[i*4+2] = (byte)color.Z;
            pixels[i*4+3] = 255;
        }
        const int width = 1200, height = 900;
        var status = VulkanRuntime.SceneRenderer.TryCreate(width, height, [surface],
            [new TextureData(512, 1, pixels)], out var renderer, out string? error);
        if (status != VulkanSmokeStatus.Succeeded || renderer == null)
            throw new InvalidOperationException(error ?? "Vulkan renderer unavailable.");
        using (renderer)
        {
            var camera = SceneCamera.Perspective(new(1.8f, 2.2f, 2.6f), new(0,-.045f,0), .65f, (float)width/height);
            var image = renderer.Render(new SceneFrame(camera, new(-.7f,1,.35f), .32f,
                new MeshDraw[]{new(0,0,Matrix4x4.Identity)}));
            using var file = File.Open(destination, FileMode.CreateNew, FileAccess.Write);
            SceneAssetLoader.WritePng(file, new TextureData(width, height, image.Rgba.Span));
            Console.WriteLine($"Rendered {mesh.Indices.Length/3} triangles on {renderer.DeviceName}.");
        }
    }
}
