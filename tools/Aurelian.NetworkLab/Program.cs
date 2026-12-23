using System.Runtime.InteropServices;
using System.Text.Json;
using Aurelian.NetworkLab;

if (args is ["fleets", ..])
    return FleetTrial.Run(args);

if (args is ["replicate", ..])
    return ReplicationLab.Run(args);

if (args is ["policy", var cadence, var peerCount, var output])
{
    var mode = Enum.Parse<PolicyMode>(cadence);
    var result = PolicyReplay.Measure(mode, int.Parse(peerCount));
    File.WriteAllText(output, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    return 0;
}

if (args is ["capacity", var protocol, var peers, var file])
{
    Capacity.Run(protocol, int.Parse(peers), file);
    return 0;
}

bool spread = args.Length == 7 && args[6] == "--spread";
if (args.Length != 6 && !spread)
{
    Console.Error.WriteLine("Usage: Aurelian.NetworkLab <link> <profile> <seconds> <width> <seed> <result.json> [--spread]");
    return 2;
}

string name = args[0];
var profile = NetworkProfile.Parse(args[1]);
int seconds = int.Parse(args[2]);
int width = int.Parse(args[3]);
int seed = int.Parse(args[4]);
if (seconds is < 1 or > 120 || width is < 1 or > 200 || seconds * width > 3000)
    throw new ArgumentOutOfRangeException(nameof(args));
if (profile.Name != "direct" && name is "tcp" or "signalr")
    throw new ArgumentException("The packet relay only supports UDP-based transports.");
if (name.StartsWith("valve-", StringComparison.Ordinal) && name != "valve-spin" && profile.Name != "direct")
    throw new ArgumentException("High send budget is a direct loopback control only.");

var frames = new Workload(seconds, width).Build(seed, spread);
var stats = new Samples(frames);
using var process = Process.GetCurrentProcess();
using var timer = new Pacer();
using var relay = new PacketRelay(profile, seed);
await using var link = Transport.Create(name);
await link.Open(stats.Accept, relay.Route).WaitAsync(TimeSpan.FromSeconds(15));

var warmup = new Workload(1, 1).Build(seed);
long start = Stopwatch.GetTimestamp();
for (int i = 0; i < warmup.Length; i++)
{
    var frame = warmup[i];
    timer.WaitUntil(start + frame.Tick * Stopwatch.Frequency / Workload.TickHz);
    BinaryPrimitives.WriteInt32LittleEndian(frame.Data.AsSpan(4), -1);
    await link.Send(frame.Data, frame.Lane);
    if (i + 1 == warmup.Length || warmup[i + 1].Tick != frame.Tick) link.EndTick(frame.Tick);
}
await Task.Delay(150);
GC.Collect();
GC.WaitForPendingFinalizers();
process.Refresh();
long workingSet = process.WorkingSet64;
int[] collections = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
TimeSpan cpu = process.TotalProcessorTime;
long cycles = PolicyReplay.CycleCount(process);
long allocated = GC.GetTotalAllocatedBytes(true);
relay.Start();
link.BeginMeasurement();
stats.Start = Stopwatch.GetTimestamp();
int previousTick = -1;
for (int i = 0; i < frames.Length; i++)
{
    var frame = frames[i];
    if (frame.Tick != previousTick)
    {
        timer.WaitUntil(stats.Start + frame.Tick * Stopwatch.Frequency / Workload.TickHz);
        previousTick = frame.Tick;
    }
    stats.Record(i);
    await link.Send(frame.Data, frame.Lane);
    if (i + 1 == frames.Length || frames[i + 1].Tick != frame.Tick) link.EndTick(frame.Tick);
}
timer.WaitUntil(stats.Start + seconds * Stopwatch.Frequency);
long last = Stopwatch.GetTimestamp();
while (stats.Delivered < frames.Length && Stopwatch.GetElapsedTime(last).TotalSeconds < 1.5)
{
    link.Drain();
    await Task.Delay(5);
}
long elapsed = Stopwatch.GetTimestamp() - stats.Start;
relay.Stop();
long bytes = GC.GetTotalAllocatedBytes(true) - allocated;
long cycleDelta = PolicyReplay.CycleCount(process) - cycles;
process.Refresh();
var report = new
{
    Link = name, Profile = profile, Seconds = seconds, Width = width, Seed = seed,
    Runtime = RuntimeInformation.FrameworkDescription, OS = RuntimeInformation.OSDescription,
    Stopwatch.Frequency, Environment.ProcessorCount,
    PayloadBytes = frames.Sum(f => f.Data.Length),
    WallSeconds = elapsed / (double)Stopwatch.Frequency,
    CpuMs = (process.TotalProcessorTime - cpu).TotalMilliseconds,
    ProcessCycles = cycleDelta,
    Spread = spread,
    Diagnostics = link.Diagnostics(),
    AllocatedBytes = bytes, WorkingSetAfterWarmup = workingSet,
    Collections = collections.Select((before, gen) => GC.CollectionCount(gen) - before).ToArray(),
    Relay = new { relay.Packets, relay.Dropped, relay.Bytes },
    stats.Corrupt, stats.Duplicates,
    All = stats.Lane(null),
    Input = stats.Lane(Traffic.Input),
    Snapshot = stats.Lane(Traffic.Snapshot),
    Command = stats.Lane(Traffic.Command),
    SnapshotFreshness = stats.Freshness(seconds * Workload.TickHz)
};
string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
File.WriteAllText(args[5], json + "\n");
Console.WriteLine($"{name} {profile.Name} {width}x: {stats.Delivered}/{frames.Length} delivered");
bool valid = stats.Corrupt == 0 && stats.Duplicates == 0 && stats.Delivered > 0;
if (name != "udp" && (report.Command.Lost != 0 || report.Command.Reordered != 0)) valid = false;
if (profile.Name == "direct" && report.All.Lost > 0) valid = false;
return valid ? 0 : 1;
