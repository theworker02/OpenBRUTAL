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
    private ulong? _lastAttemptedTick;
    public SnapshotReceipt Received { get; private set; }
    public IPEndPoint LocalEndpoint => (IPEndPoint)_socket.Client.LocalEndPoint!;

    public SnapshotChannel(IPEndPoint local) => _socket = new UdpClient(local);

    public void Connect(IPEndPoint peer)
    {
        _socket.Connect(peer);
        Received = default;
        _lastAttemptedTick = null;
    }

    public void Send(ulong tick, ReadOnlySpan<Pose> poses) => _socket.Send(Encode(tick, poses));

    /// <summary>Send one compact pose set without waiting for a receipt.</summary>
    public void SendCompact(ulong tick, ReadOnlySpan<Pose> poses) => _socket.Send(CompactSnapshot.Encode(tick,poses));

    /// <summary>Stop-and-wait delivery on a dedicated outbound channel. Returns attempts used.
    /// The peer must keep pumping ReceiveEventAsync(true, ...) to acknowledge retries.
    /// Use unique increasing ticks and a single caller. This method owns the receive loop.</summary>
    public ValueTask<int> SendConfirmedAsync(Snapshot update, TimeSpan retryInterval,
        int maxAttempts, CancellationToken cancellationToken = default) =>
        SendWindowAsync([update], retryInterval, maxAttempts, cancellationToken);

    /// <summary>Send up to 64 consecutive snapshots before waiting for receipts.
    /// Returns total datagrams sent. Only holes in the acknowledged window are retried.</summary>
    public ValueTask<int> SendWindowAsync(IReadOnlyList<Snapshot> updates, TimeSpan retryInterval,
        int maxAttempts, CancellationToken cancellationToken = default) =>
        SendBatch(updates, retryInterval, maxAttempts, false, cancellationToken);

    /// <summary>Send fixed-point positions at 1/1024 unit resolution over the same receipt window.</summary>
    public ValueTask<int> SendCompactWindowAsync(IReadOnlyList<Snapshot> updates, TimeSpan retryInterval,
        int maxAttempts, CancellationToken cancellationToken = default) =>
        SendBatch(updates, retryInterval, maxAttempts, true, cancellationToken);

    private async ValueTask<int> SendBatch(IReadOnlyList<Snapshot> updates, TimeSpan retryInterval,
        int maxAttempts, bool compact, CancellationToken cancellationToken)
    {
        if (!_socket.Client.Connected) throw new InvalidOperationException("Connect a peer before sending.");
        if (maxAttempts is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(maxAttempts));
        if (retryInterval < TimeSpan.FromMilliseconds(1) || retryInterval > TimeSpan.FromMinutes(1))
            throw new ArgumentOutOfRangeException(nameof(retryInterval));
        ArgumentNullException.ThrowIfNull(updates);
        if (updates.Count is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(updates));
        cancellationToken.ThrowIfCancellationRequested();
        ulong first = updates[0].Tick;
        if (_lastAttemptedTick is ulong previous && first <= previous)
            throw new ArgumentException("Confirmed sends require strictly increasing ticks.", nameof(updates));
        var packets = new byte[updates.Count][];
        for (int i = 0; i < packets.Length; i++)
        {
            var update = updates[i];
            if (update.Tick < first || update.Tick - first != (ulong)i)
                throw new ArgumentException("Expected consecutive ticks.", nameof(updates));
            ArgumentNullException.ThrowIfNull(update.Poses);
            packets[i] = compact ? CompactSnapshot.Encode(update.Tick, update.Poses) : Encode(update.Tick, update.Poses);
        }

        _lastAttemptedTick = first + (ulong)(packets.Length - 1);
        ulong missing = ulong.MaxValue >> (64 - packets.Length);
        int sent = 0;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            for (int i = 0; i < packets.Length; i++)
            {
                if ((missing & (1UL << i)) == 0) continue;
                cancellationToken.ThrowIfCancellationRequested();
                await _socket.SendAsync(packets[i].AsMemory(), cancellationToken).ConfigureAwait(false);
                sent++;
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(retryInterval);
            try
            {
                while (missing != 0)
                {
                    timeout.Token.ThrowIfCancellationRequested();
                    var packet = await _socket.ReceiveAsync(timeout.Token).ConfigureAwait(false);
                    if (!SnapshotReceipt.TryDecode(packet.Buffer, out var receipt)) continue;
                    for (int i = 0; i < packets.Length; i++)
                        if (receipt.Contains(first + (ulong)i)) missing &= ~(1UL << i);
                }
                return sent;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
            {
                // Late receipts are still useful during the next round.
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        throw new TimeoutException($"Unconfirmed snapshots starting at tick {first} after {maxAttempts} attempts.");
    }

    public async ValueTask<Snapshot> ReceiveAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var message = await ReceiveEventAsync(false, cancellationToken).ConfigureAwait(false);
            if (message.Update is { } snapshot) return snapshot;
        }
    }

    /// <summary>Read a new snapshot or a peer receipt. Optionally acknowledge every valid snapshot, including duplicates.</summary>
    public ValueTask<SnapshotEvent> ReceiveEventAsync(bool acknowledge, CancellationToken cancellationToken) =>
        ReadEventAsync(acknowledge, false, cancellationToken);

    /// <summary>Deliver each newly observed tick in the 64-bit window once, including late arrivals.
    /// Acknowledge duplicates too. Consumption order is arrival order.</summary>
    public ValueTask<SnapshotEvent> ReceiveWindowAsync(CancellationToken cancellationToken) =>
        ReadEventAsync(true, true, cancellationToken);

    private async ValueTask<SnapshotEvent> ReadEventAsync(bool acknowledge, bool includeLate, CancellationToken cancellationToken)
    {
        if (!_socket.Client.Connected) throw new InvalidOperationException("Connect a peer before receiving.");
        while (true)
        {
            var packet = await _socket.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            if (SnapshotReceipt.TryDecode(packet.Buffer, out var receipt)) return new(null, receipt);
            if (!TryDecode(packet.Buffer, out var snapshot) && !CompactSnapshot.TryDecode(packet.Buffer, out snapshot)) continue;
            bool fresh = Received.Mask == 0 || snapshot.Tick > Received.Latest;
            var next = Received.Record(snapshot.Tick);
            if (includeLate) fresh = next.Contains(snapshot.Tick) && !Received.Contains(snapshot.Tick);
            if (acknowledge) _socket.Send(next.Encode());
            Received = next;
            if (fresh) return new(snapshot, null);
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
