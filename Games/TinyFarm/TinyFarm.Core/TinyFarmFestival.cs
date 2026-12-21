namespace TinyFarm.Core;

public enum FestivalActivity { Bells, Table, Lanterns }

public sealed record FestivalIntent(int Day, FestivalActivity Activity, string Answer) : GameIntent;

public sealed record FestivalDay(int Day, bool Rang = false, string? Guest = null, string? Wish = null)
{
    public bool Joined(FestivalActivity activity) => activity switch
    {
        FestivalActivity.Bells => Rang,
        FestivalActivity.Table => Guest is not null,
        FestivalActivity.Lanterns => Wish is not null,
        _ => false
    };
}

public sealed record FestivalChoice(string Key, ActorId Friend, string Label, string Reply);
public sealed record FestivalSeason(string Title, string Peal, string Supper, string Light);

public static class TinyFarmFestival
{
    public const string Prefix = "tinyfarm-square-v5;";
    public const int Noon = 720;
    public const int Dusk = 1080;
    public static readonly ActorId Nell = new("nell");
    public static readonly ActorId Bram = new("bram");
    public static readonly ActorId Ada = new("ada");

    public static readonly IReadOnlyList<FestivalChoice> Guests =
    [
        new("ada", Ada, "Save Ada the crust", "The first loaf off the new wheel came out flat as a plate. Bram served supper on it."),
        new("bram", Bram, "Pull up a chair for Bram", "I keep counting the bowls. Twelve for the crew, one for you... Oh. You set one for me."),
        new("sela", TinyFarmIds.Sela, "Share Sela's bench", "I used to eat standing up behind the till. From here I can see the whole street I grew up on.")
    ];

    public static readonly IReadOnlyList<FestivalChoice> Wishes =
    [
        new("roots", TinyFarmIds.Mara, "Strong roots", "The old rose took three years to flower. There was a whole garden growing under the path before we saw a thing."),
        new("river", TinyFarmIds.Elias, "Safe crossings", "See the light in the water? For one bend in the river the old ferry has her running lights again."),
        new("home", Nell, "A light to come home to", "When the fog came down I used to ring until my arms ached. Tonight they'll see us from the bend.")
    ];

    public static bool Enabled(TinyFarmState state) =>
        TinyFarmLane.Enabled(state)
        || state.Slice?.Fair is not null && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool InSquare(TinyFarmState state) => Enabled(state) && state.CurrentScene == TinyFarmSceneIds.Town;
    public static bool Playing(TinyFarmState state) => InSquare(state) && TinyFarmFair.Open(state);

    public static FestivalSeason Season(TinyFarmState state)
    {
        int day = TinyFarmFair.Today(state);
        var season = SeasonalMenu(TinyFarmCalendar.Date(day).Season);
        var dishes = TinyFarmTable.OnMenu(state)
            .Where(row => TinyFarmTable.Established(TinyFarmTable.Line(state, row.Crop), day))
            .Select(row => row.Name).ToArray();
        if (dishes.Length == 0)
        {
            return season;
        }
        string sides = string.Join(" and ", dishes);
        return season with { Supper = season.Supper + " alongside " + sides };
    }

    private static FestivalSeason SeasonalMenu(FarmSeason season) => season switch
    {
        FarmSeason.Spring => new("Blossom Fair", "LHHL", "turnip broth with chive flowers", "pink petals"),
        FarmSeason.Summer => new("Sunwheel Fair", "HLLH", "smoky aubergines and flatbread", "blue cornflowers"),
        FarmSeason.Autumn => new("Sheaf Fair", "LLHH", "carrot and apple stew", "copper leaves"),
        _ => new("Hearth Fair", "HLHL", "spinach pies hot from the oven", "sprigs of pine")
    };

    public static FestivalDay Today(TinyFarmState state)
    {
        int day = TinyFarmFair.Today(state);
        var saved = state.Slice?.Fair?.Festival;
        return saved?.Day == day ? saved : new FestivalDay(day);
    }

    public static int Opens(FestivalActivity activity) => activity switch
    {
        FestivalActivity.Bells => TinyFarmCalendar.Dawn,
        FestivalActivity.Table => Noon,
        FestivalActivity.Lanterns => Dusk,
        _ => throw new ArgumentOutOfRangeException(nameof(activity))
    };

    public static ActorId Host(FestivalActivity activity) => activity switch
    {
        FestivalActivity.Bells => Nell,
        FestivalActivity.Table => Bram,
        FestivalActivity.Lanterns => TinyFarmIds.Elias,
        _ => throw new ArgumentOutOfRangeException(nameof(activity))
    };

    public static FestivalChoice? Choice(TinyFarmState state, FestivalActivity activity, string answer)
    {
        if (activity == FestivalActivity.Bells && answer == Season(state).Peal)
        {
            return new(answer, Nell, "Ring the ferry call",
                "There it is! For forty years I rang the first half alone. Today the whole square answered.");
        }
        return activity switch
        {
            FestivalActivity.Table => Guests.FirstOrDefault(option => option.Key == answer),
            FestivalActivity.Lanterns => Wishes.FirstOrDefault(option => option.Key == answer),
            _ => null
        };
    }

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Fair?.Festival is not FestivalDay saved)
        {
            return;
        }
        int today = TinyFarmFair.Today(state);
        int time = state.Minute % 1440;
        if (!Enabled(state) || saved.Day < 1 || saved.Day > today
            || TinyFarmCalendar.Date(saved.Day).Day != TinyFarmFair.ShowDay
            || !saved.Rang && saved.Guest is null && saved.Wish is null
            || saved.Guest is not null && (Guests.All(option => option.Key != saved.Guest) || saved.Day == today && time < Noon)
            || saved.Wish is not null && (Wishes.All(option => option.Key != saved.Wish) || saved.Day == today && time < Dusk))
        {
            throw new InvalidDataException("Invalid Willowmere festival day or activity.");
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveFestival(TinyFarmState state, ActorState actor, IntentEnvelope envelope, FestivalIntent intent)
    {
        if (!actor.IsPlayer || !TinyFarmFestival.Playing(state) || intent.Day != TinyFarmFair.Today(state)
            || !Enum.IsDefined(intent.Activity) || state.Minute % 1440 < TinyFarmFestival.Opens(intent.Activity))
        {
            return Rejected(envelope, IntentReason.FairClosed);
        }
        var day = TinyFarmFestival.Today(state);
        if (day.Joined(intent.Activity))
        {
            return Rejected(envelope, IntentReason.AlreadyEntered);
        }
        var choice = TinyFarmFestival.Choice(state, intent.Activity, intent.Answer);
        if (choice is null)
        {
            return Rejected(envelope, IntentReason.InvalidFestivalChoice);
        }
        if (state.ActorScene(TinyFarmFestival.Host(intent.Activity)).Scene != TinyFarmSceneIds.Town
            || state.ActorScene(choice.Friend).Scene != TinyFarmSceneIds.Town)
        {
            return Rejected(envelope, IntentReason.TargetAbsent);
        }
        switch (intent.Activity)
        {
            case FestivalActivity.Bells:
                day = day with { Rang = true };
                break;
            case FestivalActivity.Table:
                day = day with { Guest = choice.Key };
                TinyFarmTable.Celebrate(state, day.Day);
                ReplaceActor(state, actor with { Rpg = TinyFarmCrafting.Recover(actor.Rpg!, 6) });
                break;
            case FestivalActivity.Lanterns:
                day = day with { Wish = choice.Key };
                break;
        }
        int gain = TinyFarmFriendships.Store(state, TinyFarmFriendships.Get(state, choice.Friend), 2);
        state.Slice = state.Slice! with { Fair = state.Slice.Fair! with { Festival = day } };
        return Accepted(envelope, new GameEvent(GameEventKind.FestivalJoined, actor.Id, Target: choice.Friend,
            Amount: gain, Day: day.Day));
    }
}
