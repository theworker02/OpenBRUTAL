using System.Text;

internal static class GlbFixture
{
    public static byte[] Triangle(int stride = 32, int uvComponent = 5126, bool normalized = false, int mode = 4, int indexCount = 3, byte fourthIndex = 0, bool indexed = true, bool includeNormals = true, float scale = 1f)
    {
        string json = """
            {"asset":{"version":"2.0"},"buffers":[{"byteLength":99}],
             "bufferViews":[{"buffer":0,"byteLength":96,"byteStride":STRIDE},
                            {"buffer":0,"byteOffset":96,"byteLength":3}],
             "accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]},
                          {"bufferView":0,"byteOffset":12,"componentType":5126,"count":3,"type":"VEC3"},
                          {"bufferView":0,"byteOffset":24,"componentType":UVCOMP,"normalized":UVNORM,"count":3,"type":"VEC2"},
                          {"bufferView":1,"componentType":5121,"count":3,"type":"SCALAR"}],
             "meshes":[{"primitives":[{"attributes":{"POSITION":0,"NORMAL":1,"TEXCOORD_0":2},"indices":3}]}]}
            """.Replace("STRIDE", stride.ToString(System.Globalization.CultureInfo.InvariantCulture)).Replace("UVCOMP", uvComponent.ToString(System.Globalization.CultureInfo.InvariantCulture)).Replace("UVNORM", normalized ? "true" : "false");
        json = json.Replace("\"byteLength\":99", "\"byteLength\":" + (96 + indexCount));
        json = json.Replace("\"byteOffset\":96,\"byteLength\":3", "\"byteOffset\":96,\"byteLength\":" + indexCount);
        json = json.Replace("\"count\":3,\"type\":\"SCALAR\"", "\"count\":" + indexCount + ",\"type\":\"SCALAR\"");
        json = json.Replace("\"indices\":3", indexed ? "\"indices\":3,\"mode\":" + mode : "\"mode\":" + mode);
        if (!includeNormals) json = json.Replace("\"NORMAL\":1,", "");
        var maximum = scale.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        json = json.Replace("\"max\":[1,1,0]", "\"max\":[" + maximum + "," + maximum + ",0]");
        json = json.PadRight((json.Length + 3) & ~3);
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        writer.Write("glTF"u8);
        writer.Write(2);
        writer.Write(128 + json.Length);
        writer.Write(json.Length);
        writer.Write("JSON"u8);
        writer.Write(Encoding.ASCII.GetBytes(json));
        writer.Write(100);
        writer.Write("BIN\0"u8);
        foreach (var (x, y) in new[] { (0f,0f), (1f,0f), (0f,1f) })
        {
            writer.Write(x * scale); writer.Write(y * scale); writer.Write(0f);
            writer.Write(0f); writer.Write(0f); writer.Write(1f);
            if (uvComponent == 5121) { writer.Write((byte)(x == 1f ? 128 : 0)); writer.Write((byte)(y == 1f ? 255 : 0)); writer.Write(new byte[6]); }
            else if (uvComponent == 5123) { writer.Write((ushort)(x == 1f ? 32768 : 0)); writer.Write((ushort)(y == 1f ? 65535 : 0)); writer.Write(new byte[4]); }
            else { writer.Write(x); writer.Write(y); }
        }
        writer.Write(new byte[] { 0, 2, indexCount > 2 ? (byte)1 : (byte)0, indexCount > 3 ? fourthIndex : (byte)0 });
        return memory.ToArray();
    }
    public static byte[] WithTail(byte[] glb, byte[] tail)
    {
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        writer.Write(glb);
        writer.Write(tail);
        memory.Position = 8;
        writer.Write((int)memory.Length);
        return memory.ToArray();
    }
    public static byte[] Sparse(bool basePosition = false, byte secondIndex = 2, string jsonFrom = "", string jsonTo = "", int positionIndexType = 5121)
    {
        string json = """{"asset":{"version":"2.0"},"buffers":[{"byteLength":128}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":36},{"buffer":0,"byteOffset":72,"byteLength":2},{"buffer":0,"byteOffset":76,"byteLength":24},{"buffer":0,"byteOffset":100,"byteLength":2},{"buffer":0,"byteOffset":104,"byteLength":16},{"buffer":0,"byteOffset":120,"byteLength":2},{"buffer":0,"byteOffset":124,"byteLength":2}],"accessors":[{BASE"componentType":5126,"count":3,"type":"VEC3","sparse":{"count":2,"indices":{"bufferView":2,"componentType":5121},"values":{"bufferView":3}}},{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3"},{"componentType":5126,"count":3,"type":"VEC2","sparse":{"count":2,"indices":{"bufferView":4,"componentType":5121},"values":{"bufferView":5}}},{"componentType":5121,"count":3,"type":"SCALAR","sparse":{"count":2,"indices":{"bufferView":6,"componentType":5121},"values":{"bufferView":7}}}],"meshes":[{"primitives":[{"attributes":{"POSITION":0,"NORMAL":1,"TEXCOORD_0":2},"indices":3}]}]}""";
        json = json.Replace("BASE", basePosition ? "\"bufferView\":1," : "");
        if (positionIndexType == 5123) json = json.Replace("\"byteOffset\":72,\"byteLength\":2", "\"byteOffset\":72,\"byteLength\":4").Replace("\"bufferView\":2,\"componentType\":5121", "\"bufferView\":2,\"componentType\":5123");
        if (positionIndexType == 5125) json = json.Replace("\"bufferView\":2,\"componentType\":5121", "\"bufferView\":1,\"componentType\":5125");
        if (positionIndexType == 5125 && basePosition) throw new ArgumentException("The wide index fixture uses the base view.");
        if (jsonFrom.Length != 0) json = json.Replace(jsonFrom, jsonTo);
        json = json.PadRight((json.Length + 3) & ~3);
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        writer.Write("glTF"u8); writer.Write(2); writer.Write(156 + json.Length); writer.Write(json.Length); writer.Write("JSON"u8); writer.Write(Encoding.ASCII.GetBytes(json)); writer.Write(128); writer.Write("BIN\0"u8);
        for (int i = 0; i < 3; i++) { writer.Write(0f); writer.Write(0f); writer.Write(1f); }
        if (positionIndexType == 5125) { writer.Write(1u); writer.Write((uint)secondIndex); writer.Write(new byte[28]); }
        else for (int i = 0; i < 3; i++) { writer.Write(i == 0 ? 2f : 0f); writer.Write(0f); writer.Write(0f); }
        writer.Write(positionIndexType == 5123 ? new byte[] { 1, 0, secondIndex, 0 } : new byte[] { 1, secondIndex, 0, 0 });
        writer.Write(1f); writer.Write(0f); writer.Write(0f); writer.Write(0f); writer.Write(1f); writer.Write(0f);
        writer.Write(new byte[] { 1, 2, 0, 0 });
        writer.Write(1f); writer.Write(0f); writer.Write(0f); writer.Write(1f);
        writer.Write(new byte[] { 1, 2, 0, 0, 1, 2, 0, 0 });
        return memory.ToArray();
    }
    }
