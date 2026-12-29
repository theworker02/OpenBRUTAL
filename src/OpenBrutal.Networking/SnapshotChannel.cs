using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Numerics;

namespace OpenBrutal.Networking;

public readonly record struct Pose(int Id, Vector3 Position);
public readonly record struct Snapshot(ulong Tick, Pose[] Poses);

/// <summary>Latest-tick UDP channel for a single trusted peer. Use one receiver per channel.</summary>
public sealed class SnapshotChannel : IDisposable
{
    private readonly UdpClient _socket;
    private ulong? _last;
    public IPEndPoint LocalEndpoint => (IPEndPoint)_socket.Client.LocalEndPoint!;

    public SnapshotChannel(IPEndPoint local) => _socket = new UdpClient(local);

    public void Connect(IPEndPoint peer)
    {
        _socket.Connect(peer);
        _last = null;
    }

    public void Send(ulong tick, ReadOnlySpan<Pose> poses) => _socket.Send(Encode(tick, poses));

    public async ValueTask<Snapshot> ReceiveAsync(CancellationToken cancellationToken)
    {
        if (!_socket.Client.Connected) throw new InvalidOperationException("Connect a peer before receiving.");
        while (true)
        {
            var packet = await _socket.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            if (!TryDecode(packet.Buffer, out var snapshot)) continue;
            if (_last.HasValue && snapshot.Tick <= _last.Value) continue;
            _last = snapshot.Tick;
            return snapshot;
        }
    }

    // One datagram per update. 12 header bytes plus at most 74 fixed-width poses.
    public static byte[] Encode(ulong tick, ReadOnlySpan<Pose> poses)
    {
        if (poses.Length > 74) throw new ArgumentOutOfRangeException(nameof(poses));
        byte[] packet = new byte[12 + poses.Length * 16];
        "OBS1"u8.CopyTo(packet);
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(4), tick);
        var ids = new HashSet<int>();
        var data = packet.AsSpan(12);
        foreach (var pose in poses)
        {
            if (!ids.Add(pose.Id) || !Valid(pose.Position))
                throw new ArgumentException("Duplicate ID or non-finite coordinate.", nameof(poses));
            BinaryPrimitives.WriteInt32LittleEndian(data, pose.Id);
            BinaryPrimitives.WriteSingleLittleEndian(data[4..], pose.Position.X);
            BinaryPrimitives.WriteSingleLittleEndian(data[8..], pose.Position.Y);
            BinaryPrimitives.WriteSingleLittleEndian(data[12..], pose.Position.Z);
            data = data[16..];
        }
        return packet;
    }

    internal static bool ValidLength(int length) => length is >= 12 and <= 1196 && (length - 12) % 16 == 0;

    public static bool TryDecode(ReadOnlySpan<byte> packet, out Snapshot snapshot)
    {
        snapshot = default;
        if (!ValidLength(packet.Length) || !packet.StartsWith("OBS1"u8)) return false;
        var data = packet[12..];
        var poses = new Pose[data.Length / 16];
        var ids = new HashSet<int>();
        for (int i = 0; i < poses.Length; i++, data = data[16..])
        {
            int id = BinaryPrimitives.ReadInt32LittleEndian(data);
            var position = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(data[4..]),
                BinaryPrimitives.ReadSingleLittleEndian(data[8..]), BinaryPrimitives.ReadSingleLittleEndian(data[12..]));
            if (!ids.Add(id) || !Valid(position)) return false;
            poses[i] = new(id, position);
        }
        snapshot = new(BinaryPrimitives.ReadUInt64LittleEndian(packet[4..]), poses);
        return true;
    }

    private static bool Valid(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    public void Dispose() => _socket.Dispose();
}
