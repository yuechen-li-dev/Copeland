using System.Text.Json;
using Aurelian.Audio.Live;
using System.Collections.Immutable;
using Aurelian.Audio;
using Aurelian.Musica;
using Aurelian.Musica.Counterpoint;
using NAudio.Wave;
using TinyFarm;

namespace Musica.Studio;

internal sealed record Stem(string Name, float[] Samples, RecordingSheet? Recording = null)
{
    public bool Muted { get; set; }
    public bool Solo { get; set; }
    public int GainDb { get; set; }
    public int Pan { get; set; }
}

internal sealed record Session(string Name, CompiledScore Music, ImmutableArray<Decision> Decisions, Stem[] Tracks)
{
    public const int Rate = 48000;
    public static readonly string[] Titles = ["Spring", "Summer", "Autumn", "Winter", "Rooks", "Spring II"];
    private static readonly Lazy<InstrumentBank> Bank = new(WillowmereSuite.Load);
    public int Frames => Tracks[0].Samples.Length / 2;
    public double BeatsPerBar => Music.Score.Meter.BarLength.ToBeats();
    public double BeatsPerSecond => Music.Score.Bpm / 60d;
    public int Frame(double beat) => Math.Clamp((int)Math.Round(beat * Rate / BeatsPerSecond), 0, Frames);
    public double Written(PerformedNote n) => (n.Position.Bar - 1) * BeatsPerBar + n.Position.Offset.ToBeats();

    public static Session Load(int index, bool hybrid = true)
    {
        ImmutableArray<Decision> decisions = [];
        CompiledScore music;
        if (index == 4)
        {
            var duet = FebruaryRooks.Compose(Strategy.Dominatus);
            decisions = duet.Trace;
            music = OrchardBank.Arrange(duet.Music.Perform(GuitarPerformances.Rooks()), OrchardBank.Load());
        }
        else if (index == 5)
        {
            (music, decisions) = WillowmereSuite.SpringCounterpoint(Bank.Value);
        }
        else
        {
            var bank = Bank.Value;
            music = index switch
            {
                0 => WillowmereSuite.Spring(bank),
                1 => WillowmereSuite.Summer(bank),
                2 => WillowmereSuite.Autumn(bank),
                3 => WillowmereSuite.Winter(bank),
                _ => throw new ArgumentOutOfRangeException(nameof(index))
            };
        }
        bool includeTake = hybrid && index != 4;
        int partCount = music.Score.Parts.Length;
        var tracks = new Stem[partCount + (includeTake ? 1 : 0)];
        Parallel.For(0, partCount, i =>
        {
            string part = music.Score.Parts[i].Name;
            var dry = music.PreparePart(part, new AudioAssetId(part), Rate);
            tracks[i] = new Stem(part, DuetRoom.Process([dry.Samples]).Single());
        });
        if (includeTake)
        {
            var take = WillowmereRecordings.For(music).Prepare(music, Rate);
            tracks[^1] = new Stem(take.Sheet.Track, take.Samples, take.Sheet);
        }
        return new Session(Titles[index], music, decisions, tracks);
    }

    public void Export(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, Name);
        File.WriteAllText(path + ".mir.json", Music.Inspect());
        File.WriteAllBytes(path + ".mid", Music.ToMidi());
        string sheetPath = path + ".takes.json";
        if (Tracks.Any(track => track.Recording != null) || File.Exists(sheetPath))
        {
            var mix = Tracks.Select(track => new
            {
                track.Name, track.Muted, track.Solo, track.GainDb, track.Pan, track.Recording
            });
            File.WriteAllText(sheetPath, JsonSerializer.Serialize(mix, new JsonSerializerOptions { WriteIndented = true }));
        }
        var player = new Transport(this) { Playing = true };
        float[] block = new float[8192];
        float peak = 0;
        double squares = 0;
        using var file = new WaveFileWriter(path + ".wav", new WaveFormat(Rate, 16, 2));
        for (int start = 0; start < Frames * 2; start += block.Length)
        {
            int count = Math.Min(Frames * 2 - start, block.Length);
            player.Read(block, 0, count);
            for (int i = 0; i < count; i++)
            {
                peak = Math.Max(peak, Math.Abs(block[i]));
                squares += block[i] * block[i];
            }
            file.WriteSamples(block, 0, count);
        }
        Console.WriteLine($"{Name}: {Music.Performance.Length} notes, {Frames / (double)Rate:F2}s, " +
            $"peak {peak:F4}, RMS {Math.Sqrt(squares / (Frames * 2)):F4}");
    }
}

/// <summary>Only the UI thread reads the mutable desk. The device consumes prepared mixer commands.</summary>
internal sealed class Transport : ISampleProvider
{
    private readonly Session session;
    private readonly LiveMixer mixer;
    private bool started;
    private bool playing;
    private int position;
    private int start;
    private int end;
    private long pendingSeek;

    public Transport(Session session)
    {
        this.session = session;
        end = session.Frames;
        mixer = new LiveMixer(Session.Rate, session.Tracks.Select(t => (ReadOnlyMemory<float>)t.Samples).ToArray(),
            edgeFadeFrames: Session.Rate / 250);
    }

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Session.Rate, 2);
    public int Frame => !started || mixer.Applied < pendingSeek ? position : mixer.SourceFrame;

    public bool Playing
    {
        get => playing;
        set
        {
            if (playing == value)
            {
                return;
            }
            if (!started)
            {
                started = true;
                Locate(position, start, end);
                PublishMix();
            }
            RequireSpace(mixer.TryPlay(value));
            playing = value;
        }
    }

    public void Locate(int cursor, int from, int to)
    {
        position = Math.Clamp(cursor, from, to - 1);
        start = from;
        end = to;
        if (started)
        {
            RequireSpace(mixer.TryLocate(position, from, to));
            pendingSeek = mixer.Posted;
        }
    }

    public void PublishMix()
    {
        if (!started)
        {
            return;
        }
        Span<TrackMix> mix = stackalloc TrackMix[session.Tracks.Length];
        for (int i = 0; i < mix.Length; i++)
        {
            var track = session.Tracks[i];
            mix[i] = new TrackMix(track.GainDb, track.Pan / 100f, track.Muted, track.Solo);
        }
        RequireSpace(mixer.TryMix(mix, playing ? Session.Rate / 500 : 0));
    }

    public void Render(Span<float> stereo) => mixer.Render(stereo);

    public int Read(float[] buffer, int offset, int count)
    {
        Render(buffer.AsSpan(offset, count));
        return count;
    }

    private static void RequireSpace(bool accepted)
    {
        if (!accepted)
        {
            throw new InvalidOperationException("The playback control queue is full.");
        }
    }
}
