using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aurelian.Audio;

/// <summary>Inclusive MIDI key and velocity windows. Frame offsets count source frames, not interleaved samples.</summary>
public sealed record SampleRegion(string Name, int Root, int Low, int High, int Start, int Frames,
    int MinVelocity = 1, int MaxVelocity = 127, float TuneCents = 0, float Gain = 1,
    int? LoopStart = null, int? LoopEnd = null);

public sealed record InstrumentPatch(string Name, string File, int MidiProgram, ImmutableArray<SampleRegion> Regions,
    float Gain = 1, float AttackMs = 1, float ReleaseMs = 65);

public sealed record BankDefinition(string Name, ImmutableArray<InstrumentPatch> Patches);

/// <summary>Decoded once at load time. A bank may be shared between independent performances.</summary>
public sealed class InstrumentBank
{
    private readonly Dictionary<string, AudioClipResource> sources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InstrumentPatch> patches = new(StringComparer.Ordinal);

    private InstrumentBank(BankDefinition definition)
    {
        Definition = definition;
    }

    public BankDefinition Definition { get; }

    public static InstrumentBank Load(string manifest, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        var definition = JsonSerializer.Deserialize<BankDefinition>(File.ReadAllBytes(manifest), options)
            ?? throw new InvalidDataException("Missing bank definition.");
        string directory = Path.GetDirectoryName(Path.GetFullPath(manifest))!;
        return Create(definition, name => File.ReadAllBytes(Path.Combine(directory, name)), cancellationToken);
    }

    public static InstrumentBank Create(BankDefinition definition, Func<string, byte[]> readWave,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(readWave);
        if (string.IsNullOrWhiteSpace(definition.Name) || definition.Patches.IsDefaultOrEmpty)
        {
            throw new InvalidDataException("A bank requires a name and at least one instrument.");
        }

        var bank = new InstrumentBank(definition);
        foreach (var patch in definition.Patches)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (patch == null || string.IsNullOrWhiteSpace(patch.Name) || !bank.patches.TryAdd(patch.Name, patch)
                || patch.MidiProgram is < 0 or > 127 || patch.Regions.IsDefaultOrEmpty
                || patch.Gain is not (> 0 and <= 8) || patch.AttackMs is not (>= 0 and <= 5000)
                || patch.ReleaseMs is not (> 0 and <= 5000))
            {
                throw new InvalidDataException($"Invalid or duplicate patch '{patch?.Name}' in {definition.Name}.");
            }
            if (string.IsNullOrWhiteSpace(patch.File) || patch.File.IndexOfAny(['/', '\\', ':']) >= 0
                || !patch.File.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Expected a local WAV filename for {patch.Name}.");
            }
            if (!bank.sources.TryGetValue(patch.File, out var source))
            {
                source = PcmWavDecoder.Decode(new AudioAssetId(patch.File), readWave(patch.File));
                bank.sources.Add(patch.File, source);
            }
            Validate(patch, source);
        }
        return bank;
    }

    public bool Contains(string patch) => patches.ContainsKey(patch);

    private static void Validate(InstrumentPatch patch, AudioClipResource source)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < patch.Regions.Length; i++)
        {
            SampleRegion region = patch.Regions[i];
            if (region == null || string.IsNullOrWhiteSpace(region.Name) || !names.Add(region.Name)
                || region.Low < 0 || region.High > 127 || region.Low > region.High || region.Root is < 0 or > 127
                || region.MinVelocity < 1 || region.MaxVelocity > 127 || region.MinVelocity > region.MaxVelocity
                || region.Gain is not (> 0 and <= 8) || region.TuneCents is not (>= -100 and <= 100)
                || region.Start < 0 || region.Frames < 3 || region.Frames > source.FrameCount - region.Start
                || region.LoopStart.HasValue != region.LoopEnd.HasValue
                || region.LoopStart < 0 || region.LoopEnd > region.Frames || region.LoopStart >= region.LoopEnd)
            {
                throw new InvalidDataException($"Invalid sample region {i} in {patch.Name}.");
            }
            for (int j = 0; j < i; j++)
            {
                SampleRegion other = patch.Regions[j];
                if (region.Low > other.High || other.Low > region.High
                    || region.MinVelocity > other.MaxVelocity || other.MinVelocity > region.MaxVelocity)
                {
                    continue;
                }
                // Equal rectangles are alternate recordings. Partial overlaps would depend on author order.
                if (region.Low != other.Low || region.High != other.High
                    || region.MinVelocity != other.MinVelocity || region.MaxVelocity != other.MaxVelocity)
                {
                    throw new InvalidDataException($"Ambiguous mapping for {region.Name} and {other.Name} in {patch.Name}.");
                }
            }
        }
    }

    /// <summary>Each part owns its own round-robin counters. Start a fresh player for a new take.</summary>
    public sealed class Player(InstrumentBank bank)
    {
        private readonly Dictionary<(string Patch, int Key, int Layer), int> counters = [];

        public SampleVoice Select(string instrument, int key, float velocity, float gain = 1)
        {
            if (key is < 0 or > 127 || velocity is not (> 0 and <= 1) || gain is not (> 0 and <= 8))
            {
                throw new ArgumentOutOfRangeException(nameof(key), "Invalid sample key, velocity or gain.");
            }
            if (!bank.patches.TryGetValue(instrument, out var patch))
            {
                throw new KeyNotFoundException($"Unknown instrument '{instrument}' in {bank.Definition.Name}.");
            }
            int dynamic = Math.Max(1, (int)Math.Round(127 * velocity));
            var takes = patch.Regions.Where(region => key >= region.Low && key <= region.High
                && dynamic >= region.MinVelocity && dynamic <= region.MaxVelocity).ToArray();
            if (takes.Length == 0)
            {
                throw new KeyNotFoundException($"No sample for {instrument} at MIDI {key}, velocity {dynamic}.");
            }
            var group = (instrument, key, takes[0].MinVelocity);
            int index = counters.GetValueOrDefault(group);
            counters[group] = (index + 1) % takes.Length;
            return new SampleVoice(bank.Definition.Name, patch, bank.sources[patch.File], takes[index], index, gain);
        }
    }
}

/// <summary>The public properties describe exactly which take played, without embedding PCM in the MIR.</summary>
public sealed class SampleVoice
{
    internal SampleVoice(string bank, InstrumentPatch patch, AudioClipResource source, SampleRegion region,
        int variation, float gain)
    {
        Bank = bank;
        Patch = patch.Name;
        Source = source;
        Region = region;
        Variation = variation;
        Gain = gain * patch.Gain * region.Gain;
        AttackMs = patch.AttackMs;
        ReleaseMs = patch.ReleaseMs;
        MidiProgram = (byte)patch.MidiProgram;
    }

    public string Bank { get; }
    public string Patch { get; }
    public string ContentHash => Source.ContentHash;
    public SampleRegion Region { get; }
    public int Variation { get; }
    public float Gain { get; }
    public float AttackMs { get; }
    public float ReleaseMs { get; }
    public byte MidiProgram { get; }
    internal AudioClipResource Source { get; }
}
