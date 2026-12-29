using System.Buffers.Binary;

namespace OpenBrutal.Networking;

/// <summary>Length-prefixed OBS1 snapshots on a caller-owned ordered stream.
/// One read and one write may run concurrently on a duplex transport.</summary>
public sealed class SnapshotStream
{
    private readonly Stream _stream;
    private int _reading, _writing;
    private volatile bool _faulted;
    private bool _ended;

    public SnapshotStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _stream = stream;
    }

    private void Check(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (_faulted) throw new InvalidOperationException("Snapshot stream faulted. Reconnect before continuing.");
    }

    public async ValueTask SendAsync(ulong tick, ReadOnlyMemory<Pose> poses, CancellationToken cancellation = default)
    {
        Check(cancellation);
        if (!_stream.CanWrite) throw new NotSupportedException("Stream is not writable.");
        byte[] packet = SnapshotChannel.Encode(tick, poses.Span);
        byte[] frame = new byte[4 + packet.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, packet.Length);
        packet.CopyTo(frame, 4);
        if (Interlocked.Exchange(ref _writing, 1) != 0)
            throw new InvalidOperationException("A send is already in progress.");
        try
        {
            await _stream.WriteAsync(frame, cancellation).ConfigureAwait(false);
            await _stream.FlushAsync(cancellation).ConfigureAwait(false);
        }
        catch
        {
            // A partial frame cannot safely be resumed on a different call.
            _faulted = true;
            throw;
        }
        finally { Volatile.Write(ref _writing, 0); }
    }

    /// <summary>Returns null for clean EOF between frames. Truncated data faults the connection.</summary>
    public async ValueTask<Snapshot?> ReceiveAsync(CancellationToken cancellation = default)
    {
        Check(cancellation);
        if (!_stream.CanRead) throw new NotSupportedException("Stream is not readable.");
        if (Interlocked.Exchange(ref _reading, 1) != 0)
            throw new InvalidOperationException("A receive is already in progress.");
        try
        {
            if (_ended) return null;
            byte[] prefix = new byte[4];
            int read = await _stream.ReadAtLeastAsync(prefix, 4, false, cancellation).ConfigureAwait(false);
            if (read == 0) { _ended = true; return null; }
            if (read != 4) throw new EndOfStreamException("Truncated snapshot header.");
            int length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (!SnapshotChannel.ValidLength(length)) throw new InvalidDataException("Invalid snapshot length.");
            byte[] packet = new byte[length];
            await _stream.ReadExactlyAsync(packet, cancellation).ConfigureAwait(false);
            if (!SnapshotChannel.TryDecode(packet, out var snapshot)) throw new InvalidDataException("Invalid OBS1 payload.");
            return snapshot;
        }
        catch
        {
            _faulted = true;
            throw;
        }
        finally { Volatile.Write(ref _reading, 0); }
    }
}
