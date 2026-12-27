using Aurelian.Audio;
using Aurelian.Musica;
using TinyFarm.Core;

namespace TinyFarm;

internal enum Venue { Title, Farm, Water, Village, Hearth, Cellar, Woods, Ruins, Festival }

internal readonly record struct VillageSound(FarmSeason Season, Venue Venue, bool Wet = false, bool Evening = false)
{
    public static VillageSound Observe(TinyFarmState state, bool title)
    {
        if (title)
        {
            return new(FarmSeason.Spring, Venue.Title);
        }
        int day = TinyFarmCalendar.FarmDay(state.Minute);
        var season = TinyFarmCalendar.Date(day).Season;
        var scene = state.CurrentScene;
        Venue venue = Venue.Farm;
        if (scene == TinyFarmSceneIds.Town && TinyFarmFestival.Playing(state))
        {
            return new(season, Venue.Festival);
        }
        if (scene == TinyFarmSceneIds.Town || scene == TinyFarmSceneIds.Tavern || scene == TinyFarmGuild.Yard)
        {
            venue = Venue.Village;
        }
        else if (scene == TinyFarmSceneIds.Riverside || scene == TinyFarmFerry.Landing)
        {
            venue = Venue.Water;
        }
        else if (scene == TinyFarmCellar.Room || scene == TinyFarmMaster.Room ||
                 scene == TinyFarmVault.Room || scene == TinyFarmBrewing.Room)
        {
            venue = Venue.Cellar;
        }
        else if (scene == TinyFarmSceneIds.Residence || TinyFarmSceneIds.IsVillageInterior(scene))
        {
            venue = Venue.Hearth;
        }
        else if (scene == TinyFarmWoodland.Wood)
        {
            venue = Venue.Woods;
        }
        else if (scene == TinyFarmSceneIds.DungeonEntrance)
        {
            venue = Venue.Ruins;
        }
        bool outside = venue is Venue.Farm or Venue.Woods or Venue.Water || scene == TinyFarmSceneIds.Town;
        bool evening = state.Minute % 1440 is >= 1080 or < TinyFarmCalendar.Dawn;
        return new(season, venue, outside && TinyFarmCalendar.Rains(day), evening);
    }

    public MusicArrangement Arrange(PreparedMovement movement)
    {
        string label = Venue.ToString();
        if (Wet)
        {
            label += Season == FarmSeason.Winter ? " / Snow" : " / Rain";
        }
        if (Evening)
        {
            label += " / Evening";
        }
        return new MusicArrangement(label, movement, Level);
    }

    private float Level(string part)
    {
        if (part == "Droplets")
        {
            if (!Wet)
            {
                return 0;
            }
            return Season == FarmSeason.Winter ? .42f : .68f;
        }
        if (part == "Bunting")
        {
            if (Venue != Venue.Festival)
            {
                return 0;
            }
            return Season == FarmSeason.Summer ? .54f : .92f;
        }

        bool lead = part is "Flute" or "Clarinet" or "Fiddle" or "Celesta";
        bool pulse = part is "Pizzicato" or "Drums" or "Bodhran" or "Accordion";
        float gain = Venue switch
        {
            Venue.Water when part == "Harp" => 1,
            Venue.Woods when part == "Viola" => 1,
            Venue.Ruins when part == "Glass" => 1,
            Venue.Title => lead ? .51f : .4f,
            Venue.Farm when part is "Drums" or "Bodhran" => .28f,
            Venue.Farm => .72f,
            Venue.Village => .88f,
            Venue.Festival => .92f,
            Venue.Water when pulse => .1f,
            Venue.Water => lead ? .85f : .46f,
            Venue.Hearth when part is "Drums" or "Bodhran" => 0,
            Venue.Hearth => lead ? .28f : .67f,
            Venue.Cellar when part is "Drums" or "Bodhran" or "Bells" => 0,
            Venue.Cellar => lead ? .12f : .49f,
            Venue.Woods when pulse => .14f,
            Venue.Woods => lead ? .44f : .8f,
            Venue.Ruins => lead ? .05f : .62f,
            _ => throw new ArgumentOutOfRangeException(nameof(Venue))
        };
        if (Wet)
        {
            gain *= pulse ? .42f : .76f;
        }
        if (Evening && part != "Glass")
        {
            gain *= pulse ? .32f : .68f;
        }
        return gain;
    }
}

/// <summary>Prepare one season at a time. Only the shell update thread publishes a ready movement.</summary>
internal sealed class WillowmereMusic : IDisposable
{
    private static readonly Lazy<InstrumentBank> Bank = new(WillowmereSuite.Load);
    private readonly AurelianAudioRuntime runtime;
    private readonly AudioVoiceId voice;
    private readonly CancellationTokenSource lifetime = new();
    private FarmSeason loading;
    private Task<PreparedMovement>? preparation;
    private VillageSound active;
    private VillageSound? queued;

    internal AdaptiveMusic Player { get; }
    internal Task Ready => preparation ?? Task.CompletedTask;

    public WillowmereMusic(AurelianAudioRuntime runtime, VillageSound initial)
    {
        this.runtime = runtime;
        active = initial;
        var movement = Prepare(initial.Season);
        Player = new AdaptiveMusic(initial.Arrange(movement), EntryBar(initial, movement));
        voice = runtime.PlayMusicSource(new("tinyfarm.music"), new("tinyfarm.willowmere"), Player, priority: 100)
            ?? throw new InvalidOperationException("Could not start the Willowmere Suite.");
    }

    internal static PreparedMovement Prepare(FarmSeason season, CancellationToken token = default)
    {
        var bank = Bank.Value;
        var music = season switch
        {
            FarmSeason.Spring => WillowmereSuite.Spring(bank, adaptive: true),
            FarmSeason.Summer => WillowmereSuite.Summer(bank, adaptive: true),
            FarmSeason.Autumn => WillowmereSuite.Autumn(bank, adaptive: true),
            FarmSeason.Winter => WillowmereSuite.Winter(bank, adaptive: true),
            _ => throw new ArgumentOutOfRangeException(nameof(season))
        };
        token.ThrowIfCancellationRequested();
        return new PreparedMovement(music, processStem: dry => DuetRoom.Process([dry]).Single(),
            cancellationToken: token, recordings: [WillowmereRecordings.For(music)]);
    }

    private static int EntryBar(VillageSound sound, PreparedMovement score) =>
        sound.Venue == Venue.Festival ? score.Score.Sections!.Value[^1].FirstBar : 1;

    public void Visit(VillageSound next)
    {
        // Only a completed audio boundary commits a change. A second request can supersede
        // both an in-flight preparation and a prepared movement waiting for its first bar.
        if (queued is { } last && Player.Pending == null)
        {
            active = last;
            queued = null;
        }
        PreparedMovement? ready = null;
        if (preparation is { IsCompleted: true })
        {
            var result = preparation.GetAwaiter().GetResult();
            preparation = null;
            if (loading == next.Season)
            {
                ready = result;
            }
        }
        if (next == queued)
        {
            return;
        }
        if (next == active)
        {
            if (queued != null)
            {
                Player.Request(Player.Current);
                queued = null;
            }
            return;
        }

        var movement = Player.Current.Movement;
        if (next.Season != active.Season)
        {
            if (queued?.Season == next.Season)
            {
                ready = Player.Pending!.Movement;
            }
            if (ready == null)
            {
                Player.Request(Player.Current);
                queued = null;
                if (preparation == null)
                {
                    loading = next.Season;
                    var token = lifetime.Token;
                    preparation = Task.Run(() => Prepare(next.Season, token), token);
                }
                return;
            }
            movement = ready;
        }
        var mix = next.Arrange(movement);
        if (next.Venue == Venue.Festival || next.Season != active.Season)
        {
            Player.Request(mix, entryBar: EntryBar(next, movement));
        }
        else
        {
            var boundary = next.Venue == Venue.Ruins ? MusicBoundary.Beat : MusicBoundary.Bar;
            Player.Request(mix, boundary, fade: Duration.Quarter);
        }
        queued = next;
    }

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        runtime.Stop(voice);
    }
}
