using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;

namespace OpenBrutal.Graphics;

/// <summary>Dependency-free, deliberately bounded asset import subset: triangulated OBJ and 8-bit RGB/RGBA PNG.
/// No filesystem or network lookup of OBJ material libraries; texture/material assignment is explicit.</summary>
public static class SceneAssetLoader
{
    public static MeshData ReadObj(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        List<Vector3> positions=[],normals=[];List<Vector2> texcoords=[];
        List<MeshVertex> vertices=[];List<uint> indices=[];
        var unique=new Dictionary<(int P,int T,int N),uint>();
        string? line;int number=0;
        while((line=reader.ReadLine()) is not null)
        {
            number++;if(number>4_000_000||line.Length>65536)throw new FormatException("OBJ input budget exceeded.");
            int comment=line.IndexOf('#');if(comment>=0)line=line[..comment];
            string[] parts=line.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);if(parts.Length==0)continue;
            try
            {
                switch(parts[0])
                {
                    case "v": if(parts.Length!=4)throw new FormatException("Expected XYZ position.");positions.Add(new(F(parts[1]),F(parts[2]),F(parts[3])));break;
                    case "vn": if(parts.Length!=4)throw new FormatException("Expected XYZ normal.");normals.Add(new(F(parts[1]),F(parts[2]),F(parts[3])));break;
                    case "vt": if(parts.Length!=3)throw new FormatException("Expected UV.");texcoords.Add(new(F(parts[1]),1-F(parts[2])));break;
                    case "f":
                    {
                        if(parts.Length!=4)throw new FormatException("Only triangulated OBJ faces are supported.");
                        var refs=new (int P,int T,int N)[3];
                        for(int i=0;i<3;i++)
                        {
                            var fields=parts[i+1].Split('/');if(fields.Length>3||fields[0].Length==0)throw new FormatException("Invalid face reference.");
                            refs[i]=(Index(fields[0],positions.Count),fields.Length>1&&fields[1].Length>0?Index(fields[1],texcoords.Count):-1,fields.Length>2&&fields[2].Length>0?Index(fields[2],normals.Count):-1);
                        }
                        Vector3 flat=Vector3.Cross(positions[refs[1].P]-positions[refs[0].P],positions[refs[2].P]-positions[refs[0].P]);
                        if(!float.IsFinite(flat.LengthSquared())||flat.LengthSquared()<1e-12f)throw new FormatException("Degenerate face.");
                        flat=Vector3.Normalize(flat);
                        foreach(var key in refs)
                        {
                            if(key.N>=0&&unique.TryGetValue(key,out uint existing)){indices.Add(existing);continue;}
                            uint index=(uint)vertices.Count;vertices.Add(new(positions[key.P],key.N>=0?normals[key.N]:flat,key.T>=0?texcoords[key.T]:Vector2.Zero));indices.Add(index);
                            if(key.N>=0)unique.Add(key,index);
                        }
                        break;
                    }
                    case "o": case "g": case "s": case "usemtl": case "mtllib": break;
                    default: throw new FormatException($"Unsupported OBJ directive '{parts[0]}'.");
                }
                if(positions.Count>4_000_000||normals.Count>4_000_000||texcoords.Count>4_000_000||vertices.Count>4_000_000||indices.Count>12_000_000)
                    throw new FormatException("OBJ asset budget exceeded.");
            }
            catch(Exception ex) when(ex is FormatException or OverflowException or ArgumentException){throw new FormatException($"OBJ line {number}: {ex.Message}",ex);}
        }
        return new(CollectionsMarshal.AsSpan(vertices),CollectionsMarshal.AsSpan(indices));
    }
    private static float F(string s)
    {if(!float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out float v)||!float.IsFinite(v))throw new FormatException("Nonfinite or invalid number.");return v;}
    private static int Index(string s,int count)
    {
        if(!int.TryParse(s,NumberStyles.Integer,CultureInfo.InvariantCulture,out int i)||i==0)throw new FormatException("Invalid OBJ index.");
        long index=i>0?(long)i-1:(long)count+i;if(index<0||index>=count)throw new FormatException("OBJ index out of bounds.");return (int)index;
    }

    /// <summary>Decode noninterlaced, 8-bit RGB or RGBA PNG; verify chunk CRC and bounded zlib output.
    /// Rows retain file order, and channels retain encoded byte values (no ICC/gamma conversion).</summary>
    public static TextureData ReadPng(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Span<byte> signature=stackalloc byte[8];source.ReadExactly(signature);
        if(!signature.SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))throw new FormatException("Invalid PNG signature.");
        byte? intent = null;
        bool paletteSeen = false;
        int width=0,height=0,channels=0;bool header=false,data=false,dataEnded=false;int chunks=0;long total=0;
        using var compressed=new MemoryStream();Span<byte> prefix=stackalloc byte[8],crcBytes=stackalloc byte[4];
        while(true)
        {
            source.ReadExactly(prefix);uint length=BinaryPrimitives.ReadUInt32BigEndian(prefix);
            if(++chunks>65536||length>64*1024*1024||(total+=length)>128L*1024*1024)throw new FormatException("PNG chunk budget exceeded.");
            ReadOnlySpan<byte> type=prefix[4..];var bytes=new byte[(int)length];source.ReadExactly(bytes);source.ReadExactly(crcBytes);
            uint crc=UpdateCrc(UpdateCrc(uint.MaxValue,type),bytes)^uint.MaxValue;if(crc!=BinaryPrimitives.ReadUInt32BigEndian(crcBytes))throw new FormatException("PNG CRC mismatch.");
            if(!header&&!type.SequenceEqual("IHDR"u8))throw new FormatException("IHDR must be first.");
            if(type.SequenceEqual("IHDR"u8))
            {
                if(header||length!=13)throw new FormatException("Invalid IHDR.");
                uint w=BinaryPrimitives.ReadUInt32BigEndian(bytes),h=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(4));
                if(w is <1 or >4096||h is <1 or >4096||bytes[8]!=8||bytes[9] is not (2 or 6)||bytes[10]!=0||bytes[11]!=0||bytes[12]!=0)throw new NotSupportedException("Only bounded, noninterlaced 8-bit RGB/RGBA PNG supported.");
                width=(int)w;height=(int)h;channels=bytes[9]==2?3:4;header=true;
            }
            else if(type.SequenceEqual("sRGB"u8))
            {
                if(intent.HasValue || paletteSeen || data || length != 1 || bytes[0] > 3)
                    throw new FormatException("Invalid PNG sRGB chunk.");
                intent = bytes[0];
            }
            else if(type.SequenceEqual("IDAT"u8))
            {if(dataEnded)throw new FormatException("Non-consecutive IDAT chunks.");data=true;compressed.Write(bytes);}
            else if(type.SequenceEqual("IEND"u8))
            {if(!data||length!=0)throw new FormatException("Invalid IEND.");break;}
            else
            {
                if(type.SequenceEqual("PLTE"u8)) paletteSeen = true;
                if(data)dataEnded=true;
                // PLTE is optional for truecolor; tRNS would change alpha and is explicitly unsupported.
                if(type.SequenceEqual("tRNS"u8)||((type[0]&32)==0&&!type.SequenceEqual("PLTE"u8)))throw new NotSupportedException("Unsupported PNG chunk.");
            }
        }
        int stride=checked(width*channels);byte[] rgba=new byte[checked(width*height*4)],previous=new byte[stride],current=new byte[stride];
        compressed.Position=0;using var zlib=new ZLibStream(compressed,CompressionMode.Decompress);
        for(int y=0;y<height;y++)
        {
            int filter=zlib.ReadByte();if(filter is <0 or >4)throw new FormatException("Invalid PNG filter.");zlib.ReadExactly(current);
            for(int x=0;x<stride;x++)
            {
                int a=x>=channels?current[x-channels]:0,b=previous[x],c=x>=channels?previous[x-channels]:0;
                int predictor=filter switch{0=>0,1=>a,2=>b,3=>(a+b)/2,4=>Paeth(a,b,c),_=>0};
                current[x]=unchecked((byte)(current[x]+predictor));
            }
            for(int x=0;x<width;x++)
            {int input=x*channels,output=(y*width+x)*4;current.AsSpan(input,3).CopyTo(rgba.AsSpan(output,3));rgba[output+3]=channels==4?current[input+3]:(byte)255;}
            (previous,current)=(current,previous);
        }
        if(zlib.ReadByte()!=-1)throw new FormatException("PNG decompressed stream exceeds declared extent.");
        return new TextureData(width,height,rgba,intent.HasValue) { RenderingIntent = intent ?? 0 };
    }
    private static int Paeth(int a,int b,int c)
    {int p=a+b-c,pa=Math.Abs(p-a),pb=Math.Abs(p-b),pc=Math.Abs(p-c);return pa<=pb&&pa<=pc?a:pb<=pc?b:c;}
    /// <summary>Encode a top-down RGBA8 texture without changing channels. The caller owns the stream.</summary>
    public static void WritePng(Stream destination, TextureData texture)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(texture);
        destination.Write([137,80,78,71,13,10,26,10]);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, texture.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], texture.Height);
        header[8] = 8;
        header[9] = 6;
        WriteChunk(destination, "IHDR"u8, header);
        if (texture.IsSrgb) WriteChunk(destination, "sRGB"u8, [texture.RenderingIntent]);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            int stride = texture.Width * 4;
            for (int y = 0; y < texture.Height; y++)
            {
                zlib.WriteByte(0);
                zlib.Write(texture.Rgba.Slice(y * stride, stride));
            }
        }
        var remaining = compressed.GetBuffer().AsSpan(0, (int)compressed.Length);
        while (!remaining.IsEmpty)
        {
            int size = Math.Min(remaining.Length, 65536);
            WriteChunk(destination, "IDAT"u8, remaining[..size]);
            remaining = remaining[size..];
        }
        WriteChunk(destination, "IEND"u8, []);
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> content)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, content.Length);
        output.Write(word);
        output.Write(type);
        output.Write(content);
        uint crc = UpdateCrc(UpdateCrc(uint.MaxValue, type), content) ^ uint.MaxValue;
        BinaryPrimitives.WriteUInt32BigEndian(word, crc);
        output.Write(word);
    }

    private static readonly uint[] CrcTable=BuildCrc();
    private static uint[] BuildCrc()
    {
        uint[] t=new uint[256];for(uint i=0;i<256;i++){uint c=i;for(int j=0;j<8;j++)c=(c&1)!=0?0xedb88320u^(c>>1):c>>1;t[i]=c;}return t;
    }
    private static uint UpdateCrc(uint crc,ReadOnlySpan<byte> bytes){foreach(byte b in bytes)crc=CrcTable[(crc^b)&255]^(crc>>8);return crc;}
}
