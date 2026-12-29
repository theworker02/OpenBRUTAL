using System.Buffers.Binary;

namespace OpenBrutal.Networking;

/// <summary>Bit zero confirms Latest. Bit n confirms Latest minus n. Default is empty.</summary>
public readonly record struct SnapshotReceipt
{
    public ulong Latest { get; }
    public ulong Mask { get; }

    private SnapshotReceipt(ulong latest, ulong mask) => (Latest, Mask) = (latest, mask);

    public bool Contains(ulong tick) => tick <= Latest && Latest - tick < 64 &&
        (Mask & (1UL << (int)(Latest - tick))) != 0;

    public SnapshotReceipt Record(ulong tick)
    {
        if (Mask == 0) return new(tick, 1);
        if (tick <= Latest)
        {
            ulong age = Latest - tick;
            return age >= 64 ? this : new(Latest, Mask | (1UL << (int)age));
        }
        ulong gap = tick - Latest;
        return new(tick, gap >= 64 ? 1 : (Mask << (int)gap) | 1);
    }

    public byte[] Encode()
    {
        if (Mask == 0) throw new InvalidOperationException("No snapshots received.");
        byte[] packet = new byte[20];
        "OBA1"u8.CopyTo(packet);
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(4), Latest);
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(12), Mask);
        return packet;
    }

    public static bool TryDecode(ReadOnlySpan<byte> packet, out SnapshotReceipt receipt)
    {
        receipt = default;
        if (packet.Length != 20 || !packet.StartsWith("OBA1"u8)) return false;
        ulong tick = BinaryPrimitives.ReadUInt64LittleEndian(packet[4..]);
        ulong mask = BinaryPrimitives.ReadUInt64LittleEndian(packet[12..]);
        if ((mask & 1) == 0 || (tick < 63 && (mask >> ((int)tick + 1)) != 0)) return false;
        receipt = new(tick, mask);
        return true;
    }
}

public readonly record struct SnapshotEvent(Snapshot? Update, SnapshotReceipt? Receipt);
