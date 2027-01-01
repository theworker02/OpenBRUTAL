using System.Net;
using OpenBrutal.Audio;
using OpenBrutal.Networking;
using OpenBrutal.Scripting;

const int ticks = 300;
bool video = args.LastOrDefault() == "--video";
bool render = video || args.LastOrDefault() == "--render";
if (render) args = args[..^1];
int frame = args.Length == 0 ? 192 : int.Parse(args.Single());
if (frame < 1 || frame > ticks) throw new ArgumentOutOfRangeException(nameof(frame));
var script = BrutalScript.Parse(File.ReadAllText("pulse/pulse.obr"));
var bodies = Enumerable.Range(0, 3).Select(_ => script.CreateSession()).ToArray();
using var sender = new SnapshotChannel(new(IPAddress.Loopback, 0));
using var receiver = new SnapshotChannel(new(IPAddress.Loopback, 0));
sender.Connect(receiver.LocalEndpoint);
receiver.Connect(sender.LocalEndpoint);
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
var mix = new ImpactMix(ticks);
var log = new MemoryStream();
var motion = new List<string>();
var positions = new Pose[3];
var previous = new int[3];
var descending = new bool[3];
for (int tick = 1; tick <= ticks; ++tick)
{
    for (int i = 0; i < 3; ++i)
    {
        float y = (float)bodies[i].Step([tick == 1 ? 2 + 2 * i : 0]);
        positions[i] = new Pose(i, new(i - 1, y, 0));
    }
    sender.SendCompact((ulong)tick, positions);
    Snapshot received = await receiver.ReceiveAsync(deadline.Token);
    if (received.Tick != (ulong)tick || received.Poses.Length != 3) throw new InvalidDataException("Unexpected frame");
    log.Write(CompactSnapshot.Encode(received.Tick, received.Poses));
    for (int i = 0; i < 3; ++i)
    {
        if (received.Poses[i].Id != i) throw new InvalidDataException("Unexpected ID");
        int height = (int)(received.Poses[i].Position.Y * 1024);
        if (descending[i] && height > previous[i]) mix.Hit(tick - 1, i);
        if (height != previous[i]) descending[i] = height < previous[i];
        previous[i] = height;
    }
    string sample = $"vec3({string.Join(",", previous)})";
    if (tick % 2 == 0) motion.Add(sample);
    if (tick == frame) SaveShader("pulse.hook", sample);
}
SaveShader("pulse-motion.hook", string.Join(",\n", motion));
static void SaveShader(string path, string values)
{
    string shader = File.ReadAllText("pulse/pulse.glsl").ReplaceLineEndings("\n");
    File.WriteAllText(path, shader.Replace("@HEIGHTS@", values));
}
var wave = mix.Wave();
if (PcmClip.ReadWave(wave).FrameCount != ticks * 200 || mix.Hits < 3)
    throw new InvalidDataException("Missing audio");
File.WriteAllBytes("pulse.wav", wave);
File.WriteAllBytes("pulse.obq", log.ToArray());
Console.WriteLine($"{ticks} UDP snapshots, {mix.Hits} impacts, frame {frame}");

if (render)
{
    using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
    {
        FileName = "ffmpeg",
        UseShellExecute = false,
        Arguments = video ? "-hide_banner -loglevel error -init_hw_device vulkan=vk -filter_hw_device vk -f lavfi -i color=black:s=960x540:r=60:d=2.5 -i pulse.wav -vf format=rgba,libplacebo=custom_shader_path=pulse-motion.hook:format=rgba -c:v libx264 -pix_fmt yuv420p -crf 16 -c:a aac -movflags +faststart -y pulse.mp4" : "-hide_banner -loglevel error -init_hw_device vulkan=vk -filter_hw_device vk -f lavfi -i color=black:s=960x540 -vf format=rgba,libplacebo=custom_shader_path=pulse.hook:format=rgba -frames:v 1 -update 1 -y pulse.png"
    }) ?? throw new InvalidOperationException("Could not launch FFmpeg");
    await process.WaitForExitAsync();
    if (process.ExitCode != 0) throw new InvalidOperationException("Vulkan frame failed");
}

sealed class ImpactMix(int ticks)
{
    private readonly int[] samples = new int[400 * ticks];
    public int Hits { get; private set; }

    public void Hit(int tick, int id)
    {
        Hits++;
        int period = 80 - 16 * id;
        for (int k = 0; k < 4800 && tick * 400 + 2 * k < samples.Length; k++)
        {
            int offset = tick * 400 + 2 * k;
            int triangle = 4 * Math.Abs(k % period - period / 2) - period;
            int sample = triangle * (4800 - k) / period;
            samples[offset] += sample * (3 - id);
            samples[offset + 1] += sample * (1 + id);
        }
    }

    public byte[] Wave()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        int size = samples.Length * 2;
        writer.Write("RIFF"u8);
        writer.Write(size + 36);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(24000);
        writer.Write(96000);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(size);
        foreach (int sample in samples)
            writer.Write((short)Math.Clamp(sample, short.MinValue, short.MaxValue));
        return buffer.ToArray();
    }
}
