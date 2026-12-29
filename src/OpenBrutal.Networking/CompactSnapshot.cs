using System.Buffers.Binary;
using System.Numerics;

namespace OpenBrutal.Networking;

/// <summary>OBQ1 datagram. A signed Q5.10 position triple and a 32-bit ID per pose.</summary>
public static class CompactSnapshot
{
    public const float Unit = 1f/1024;

    public static byte[] Encode(ulong tick, ReadOnlySpan<Pose> poses)
    {
        if (poses.Length > 74) throw new ArgumentOutOfRangeException(nameof(poses));
        byte[] bytes = new byte[12 + 10*poses.Length];
        "OBQ1"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(4), tick);
        var ids = new HashSet<int>();
        var data = bytes.AsSpan(12);
        foreach (var pose in poses)
        {
            if (!ids.Add(pose.Id)) throw new ArgumentException("Duplicate pose ID.", nameof(poses));
            BinaryPrimitives.WriteInt32LittleEndian(data,pose.Id);
            BinaryPrimitives.WriteInt16LittleEndian(data[4..],Pack(pose.Position.X));
            BinaryPrimitives.WriteInt16LittleEndian(data[6..],Pack(pose.Position.Y));
            BinaryPrimitives.WriteInt16LittleEndian(data[8..],Pack(pose.Position.Z));
            data = data[10..];
        }
        return bytes;
    }

    private static short Pack(float value)
    {
        if (!(value >= short.MinValue*Unit && value <= short.MaxValue*Unit))
            throw new ArgumentOutOfRangeException(nameof(value),"Coordinate outside compact snapshot range.");
        return (short)MathF.Round(value/Unit);
    }

    public static bool TryDecode(ReadOnlySpan<byte> bytes, out Snapshot snapshot)
    {
        snapshot = default;
        if (bytes.Length is < 12 or > 752 || (bytes.Length-12)%10 != 0 || !bytes.StartsWith("OBQ1"u8)) return false;
        var data = bytes[12..];
        var poses = new Pose[data.Length/10];
        var ids = new HashSet<int>();
        for (int i=0;i<poses.Length;i++,data=data[10..])
        {
            int id = BinaryPrimitives.ReadInt32LittleEndian(data);
            if (!ids.Add(id)) return false;
            poses[i] = new(id, new Vector3(BinaryPrimitives.ReadInt16LittleEndian(data[4..]),
                BinaryPrimitives.ReadInt16LittleEndian(data[6..]),BinaryPrimitives.ReadInt16LittleEndian(data[8..]))*Unit);
        }
        snapshot = new(BinaryPrimitives.ReadUInt64LittleEndian(bytes[4..]),poses);
        return true;
    }
}
