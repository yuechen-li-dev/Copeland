namespace TinyFarm.Core;

// An event can recur every season, or once a year. Activities can use a
// narrower window while sharing its date, venue and schedule.
public sealed record VillageEvent(string Id, string Title, SceneId Venue, int SeasonDay,
    int Opens, int Closes, FarmSeason? Season = null)
{
    public bool FallsOn(int day)
    {
        return TinyFarmScheduleDay.On(this).Matches(day);
    }

    public bool Open(TinyFarmState state) =>
        FallsOn(TinyFarmCalendar.FarmDay(state.Minute)) && state.Minute % 1440 >= Opens && state.Minute % 1440 < Closes;

    public bool Playing(TinyFarmState state) => state.CurrentScene == Venue && Open(state);

    public int Next(TinyFarmState state)
    {
        int day = TinyFarmCalendar.FarmDay(state.Minute);
        int candidate = day + SeasonDay - TinyFarmCalendar.Date(day).Day;
        if (candidate < day || candidate == day && state.Minute % 1440 >= Closes)
        {
            candidate += TinyFarmCalendar.SeasonLength;
        }
        if (Season is FarmSeason season)
        {
            int seasons = (season - TinyFarmCalendar.Date(candidate).Season + 4) % 4;
            candidate += seasons * TinyFarmCalendar.SeasonLength;
        }
        return candidate;
    }

    public IntentReason Admission(TinyFarmState state, int day, bool completed, ActorId? host = null)
    {
        if (day != TinyFarmCalendar.FarmDay(state.Minute) || !Playing(state))
        {
            return IntentReason.FairClosed;
        }
        if (completed)
        {
            return IntentReason.AlreadyEntered;
        }
        if (host is ActorId actor && state.ActorScene(actor).Scene != Venue)
        {
            return IntentReason.TargetAbsent;
        }
        return IntentReason.None;
    }
}

public static class TinyFarmEvents
{
    public static readonly VillageEvent Harvest = new("harvest", "Harvest Fair", TinyFarmSceneIds.Town,
        TinyFarmFair.ShowDay, TinyFarmCalendar.Dawn, TinyFarmFair.Closing);

    public static VillageEvent Activity(FestivalActivity activity) =>
        Harvest with { Opens = TinyFarmFestival.Opens(activity) };
}

public sealed record ScoreCard(int First, int Second, int Third)
{
    public int Points => First + Second + Third;
}

public sealed record FestivalExhibit(string Key, string Title, string Detail, string Image, int Value,
    ScoreCard Score, ShowAnimal? Producer = null);

public sealed record ContestOffer(FestivalExhibit Exhibit, Action<TinyFarmState>? Donate = null);

public sealed record ContestClass(string Id, string Title, ActorId Judge, string Guidance,
    string First, string Second, string Third, int Silver, int Gold,
    Func<TinyFarmState, TinyFarmDefinitions, IEnumerable<ContestOffer>> Offers,
    Func<TinyFarmState, TinyFarmDefinitions, FestivalAward, bool> Valid,
    Func<FestivalAward, string>? Remarks = null, SceneAnchorId? Station = null)
{
    public FairRibbon Ribbon(int points)
    {
        if (points >= Gold)
        {
            return FairRibbon.Gold;
        }
        return points >= Silver ? FairRibbon.Silver : FairRibbon.Bronze;
    }

    public int Prize(FestivalExhibit entry) => checked(entry.Value + 6 * (int)Ribbon(entry.Score.Points));
}

public sealed record VillageContest(VillageEvent Event, IReadOnlyList<ContestClass> Classes);

public sealed class ContestCalendar
{
    public IReadOnlyList<VillageContest> Events { get; }

    public ContestCalendar(params VillageContest[] events)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal) { TinyFarmEvents.Harvest.Id };
        foreach (var contest in events)
        {
            var date = contest.Event;
            if (string.IsNullOrWhiteSpace(date.Id) || string.IsNullOrWhiteSpace(date.Title) || !keys.Add(date.Id)
                || date.SeasonDay is < 1 or > TinyFarmCalendar.SeasonLength
                || date.Season is { } season && !Enum.IsDefined(season)
                || date.Opens < TinyFarmCalendar.Dawn || date.Closes > TinyFarmCalendar.Bedtime
                || date.Closes <= date.Opens || contest.Classes.Count == 0)
            {
                throw new InvalidDataException("Invalid festival date, id or programme.");
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var slot in contest.Classes)
            {
                if (string.IsNullOrWhiteSpace(slot.Id) || string.IsNullOrWhiteSpace(slot.Title) || !ids.Add(slot.Id)
                    || slot.Silver < 1 || slot.Gold <= slot.Silver || slot.Gold > 300)
                {
                    throw new InvalidDataException("Invalid contest class or scoring thresholds.");
                }
            }
        }
        Events = events.ToArray();
    }

    public VillageContest? Find(string id) => Events.FirstOrDefault(row => row.Event.Id == id);
}

public sealed record ContestIntent(string Event, string Class, int Day, int Revision, FestivalExhibit Entry) : GameIntent;
public sealed record FestivalAward(string Event, string Class, int Day, FestivalExhibit Entry, FairRibbon Ribbon, int Coins);

public static class TinyFarmContests
{
    public static IReadOnlyList<FestivalAward> Album(TinyFarmState state) => state.Slice?.Fair?.Awards ?? [];

    public static FestivalAward? Result(TinyFarmState state, string id, string category, int day) =>
        Album(state).FirstOrDefault(row => row.Day == day && row.Event == id && row.Class == category);

    public static void Validate(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        int today = TinyFarmCommerce.Today(state);
        int previous = today;
        var seen = new HashSet<(string, string, int)>();
        foreach (var row in Album(state))
        {
            if (row?.Entry is not { Score: { } card } entry || row.Day < 1 || row.Day > previous
                || !seen.Add((row.Event, row.Class, row.Day))
                || definitions.Contests.Find(row.Event) is not { } contest
                || !contest.Event.FallsOn(row.Day) || row.Day == today && state.Minute % 1440 < contest.Event.Opens
                || contest.Classes.FirstOrDefault(slot => slot.Id == row.Class) is not { } category
                || card.First is < 0 or > 100 || card.Second is < 0 or > 100 || card.Third is < 0 or > 100
                || entry.Value is < 0 or > int.MaxValue - 18 || category.Ribbon(card.Points) != row.Ribbon
                || category.Prize(entry) != row.Coins || !category.Valid(state, definitions, row))
            {
                throw new InvalidDataException("Invalid festival award, date or entry.");
            }
            previous = row.Day;
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveContest(TinyFarmState state, ActorState actor, IntentEnvelope envelope, ContestIntent intent)
    {
        if (!actor.IsPlayer || state.Slice?.Fair is not { } fair || definitions is null
            || definitions.Contests.Find(intent.Event) is not { } contest
            || contest.Classes.FirstOrDefault(row => row.Id == intent.Class) is not { } category)
        {
            return Rejected(envelope, IntentReason.FairClosed);
        }

        var prior = TinyFarmContests.Result(state, intent.Event, intent.Class, intent.Day);
        var reason = contest.Event.Admission(state, intent.Day, prior is not null, category.Judge);
        if (reason != IntentReason.None)
        {
            return Rejected(envelope, reason);
        }

        // Rebuild both the score and the donation from live simulation data.
        // A menu quote carries no authority to remove a different stack unit.
        var album = TinyFarmContests.Album(state);
        var offer = category.Offers(state, definitions).FirstOrDefault(row => row.Exhibit == intent.Entry);
        if (offer is null || intent.Revision != album.Count)
        {
            return Rejected(envelope, IntentReason.InvalidFestivalChoice);
        }
        var entry = offer.Exhibit;
        var ribbon = category.Ribbon(entry.Score.Points);
        int coins = category.Prize(entry);
        if (actor.Money > int.MaxValue - coins)
        {
            return Rejected(envelope, IntentReason.InvalidFestivalChoice);
        }
        var award = new FestivalAward(intent.Event, intent.Class, intent.Day, entry, ribbon, coins);
        if (!category.Valid(state, definitions, award))
        {
            return Rejected(envelope, IntentReason.InvalidFestivalChoice);
        }
        offer.Donate?.Invoke(state);
        ReplaceActor(state, actor with { Money = actor.Money + coins });
        TinyFarmFriendships.Store(state, TinyFarmFriendships.Get(state, category.Judge), 1);
        state.Slice = state.Slice with { Fair = fair with { Awards = [award, .. album] } };
        return Accepted(envelope, new GameEvent(GameEventKind.ContestJudged, actor.Id,
            Target: category.Judge, Day: intent.Day, Amount: coins));
    }
}
