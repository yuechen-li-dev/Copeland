using Aurelian.Audio;
using Aurelian.Musica;
using TinyFarm.Core;

namespace TinyFarm;

internal enum Venue { Title, Farm, Water, Village, Hearth, Cellar, Woods, Ruins, Festival, Orchard, Harbour }

[Flags]
internal enum Households { None = 0, Iona = 1, Corin = 2, Both = Iona | Corin }

internal readonly record struct VillageSound(FarmSeason Season, Venue Venue, bool Wet = false,
    bool Evening = false, Households Residents = Households.None, VillageCompany Company = default)
{
    public static VillageSound Observe(TinyFarmState state, bool title, ActorId? speaker = null)
    {
        if (title)
        {
            return new(FarmSeason.Spring, Venue.Title);
        }
        int day = TinyFarmCalendar.FarmDay(state.Minute);
        var season = TinyFarmCalendar.Date(day).Season;
        var scene = state.CurrentScene;
        var company = VillageCompany.Observe(state, speaker);
        var residents = Households.None;
        if (TinyFarmLane.MovedIn(state, TinyFarmLane.Orchard))
        {
            residents |= Households.Iona;
        }
        if (TinyFarmLane.MovedIn(state, TinyFarmLane.Harbour))
        {
            residents |= Households.Corin;
        }
        Venue venue = Venue.Farm;
        if (scene == TinyFarmSceneIds.Town && TinyFarmFestival.Playing(state))
        {
            return new(season, Venue.Festival, Residents: residents, Company: company);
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
        else if (scene == TinyFarmLane.Orchard.Home)
        {
            venue = Venue.Orchard;
        }
        else if (scene == TinyFarmLane.Harbour.Home)
        {
            venue = Venue.Harbour;
        }
        else if (scene == TinyFarmSceneIds.Residence || TinyFarmSceneIds.IsVillageInterior(scene))
        {
            venue = Venue.Hearth;
        }
        else if (scene == TinyFarmWoodland.Wood || scene == TinyFarmWild.Glade)
        {
            venue = Venue.Woods;
        }
        else if (scene == TinyFarmSceneIds.DungeonEntrance)
        {
            venue = Venue.Ruins;
        }
        bool outside = venue is Venue.Farm or Venue.Woods or Venue.Water || scene == TinyFarmSceneIds.Town;
        bool evening = state.Minute % 1440 is >= 1080 or < TinyFarmCalendar.Dawn;
        return new(season, venue, outside && TinyFarmCalendar.Rains(day), evening, residents, company);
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
        if (Neighbour(Households.Iona) > 0)
        {
            label += " + Iona";
        }
        if (Neighbour(Households.Corin) > 0)
        {
            label += " + Corin";
        }
        return new MusicArrangement(label, movement, Level);
    }

    private float Level(string part)
    {
        if (Company.TryGain(part, out float gain))
        {
            return Venue == Venue.Festival ? gain * .85f : gain;
        }
        float backing = Ensemble(part);
        if (Company.First.Person == null)
        {
            return backing;
        }

        // Let the nearest voice take over some of the melody. Keep the beat underneath.
        float presence = Company.First.Gain(false);
        if (part is "Flute" or "Clarinet" or "Fiddle" or "Celesta")
        {
            float space = Company.First.Points >= TinyFarmFriendships.CloseFriend ? .82f : .56f;
            return backing * (1 - space * presence);
        }
        return backing * (1 - .22f * presence);
    }

    private float Ensemble(string part)
    {
        if (part is EastLaneDuet.Orchard or EastLaneDuet.Harbour)
        {
            return Neighbour(part == EastLaneDuet.Orchard ? Households.Iona : Households.Corin);
        }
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
            Venue.Orchard or Venue.Harbour => lead ? .24f : .38f,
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
        // Thin the accompaniment under two independent voices, especially at a crowded fair.
        if (Residents == Households.Both && Venue is Venue.Village or Venue.Festival)
        {
            if (part is "Violas" or "Accordion" or "Cello" or "Pizzicato")
            {
                gain *= .72f;
            }
        }
        return gain;
    }

    private float Neighbour(Households who)
    {
        if ((Residents & who) == 0)
        {
            return 0;
        }
        bool iona = who == Households.Iona;
        float level = Venue switch
        {
            Venue.Orchard => iona ? 1 : 0,
            Venue.Harbour => iona ? 0 : 1,
            Venue.Village => .88f,
            Venue.Festival => .8f,
            Venue.Water => iona ? .22f : .9f,
            Venue.Woods => iona ? .9f : .22f,
            Venue.Farm => .36f,
            Venue.Hearth => .28f,
            _ => 0
        };
        // Leave space for the winter celesta and the autumn bowed solo.
        if ((iona && Season == FarmSeason.Winter) || (!iona && Season == FarmSeason.Autumn))
        {
            level *= .8f;
        }
        if (Wet)
        {
            level *= iona ? .46f : .78f;
        }
        if (Evening)
        {
            level *= .76f;
        }
        return level;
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
    internal VillageCompany PlayingCompany => Player.Pending == null && queued.HasValue
        ? queued.Value.Company : active.Company;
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
            cancellationToken: token, recordings: [WillowmereRecordings.For(music)],
            overlay: WillowmereNeighbours.Arrange(music.Score, bank));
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
        if (next.Season != active.Season || (next.Venue == Venue.Festival && active.Venue != Venue.Festival))
        {
            Player.Request(mix, entryBar: EntryBar(next, movement));
        }
        else if (next with { Company = active.Company } == active)
        {
            Player.Request(mix, MusicBoundary.Beat, fade: Duration.Eighth);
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
