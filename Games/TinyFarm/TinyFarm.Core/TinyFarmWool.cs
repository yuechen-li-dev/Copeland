using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public enum FibreKind { Duck, Rabbit, Sheep, Alpaca, Pig }
public enum WoolFeed { Protein, Grain, Balanced, Hay }
public enum WoolGoal { Nest, Pond, Meadow, Shelter, Trough, Rooting, Ridge }
public enum YarnStage { Raw, Natural, Rose, Leaf }
public enum DyePlant { Radish, Spinach, Wildflowers, Clover }
public enum WoolAction { Welcome, Name, Tend, Feed, Gather, Spin, Dye, Lift, Bind }

public sealed record WoolIntent(WoolAction Action, FibreKind Species, int Day, int Revision,
    WoolFeed Feed = WoolFeed.Protein, DyePlant Plant = DyePlant.Radish, string? Name = null, int Lot = 0) : GameIntent;

public sealed record FibreProfile(string Name, string Young, string Fibre, string Chore,
    int Price, int Maturity, int Interval, int Yield, int Value, string Story);

public sealed record WoolObservation(FibreKind Kind, int Hour, bool Wet, bool Frost, bool Hungry, bool Tended);

public sealed record FibreAnimal(FibreKind Kind, string Name, int HomeDay, IReadOnlyList<WoolFeed> Rack,
    int Growth = 0, int Coat = 0, int Tended = 0, int Trust = 0, int Gathered = 0,
    WoolFeed? Meal = null, WoolFeed? Finish = null, WoolGoal From = WoolGoal.Nest,
    WoolGoal Goal = WoolGoal.Nest, int Since = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] Temper Temper = Temper.Steady)
{
    [JsonIgnore]
    public FibreProfile Profile => TinyFarmWool.Profile(Kind);
    [JsonIgnore]
    public bool Adult => Growth == Profile.Maturity;
    [JsonIgnore]
    public bool Ready => Coat == Profile.Interval;

    public bool Soft(int day) => Finish == WoolFeed.Balanced || Trust >= 3 && Tended == day;

    public FibreAnimal Wake(int day)
    {
        if (Rack.Count == 0)
        {
            return this with { Meal = null };
        }
        var remaining = TinyFarmNursery.Spare(Temper, day, HomeDay) ? Rack : Rack.Skip(1).ToArray();
        var fed = this with { Meal = Rack[0], Rack = remaining };
        if (!Adult)
        {
            return fed with { Growth = Growth + 1 };
        }
        if (Ready)
        {
            return fed;
        }

        // An untended young flock grows a winter coat at half pace. A missed
        // meal never destroys the fibre already grown or the animal's trust.
        bool winter = TinyFarmCalendar.Date(day).Season == FarmSeason.Winter;
        if (winter && day % 2 != 0 && Trust < 3 && Tended != day - 1 && fed.Meal != WoolFeed.Balanced)
        {
            return fed;
        }
        bool swim = Kind == FibreKind.Duck && !winter && TinyFarmCalendar.Rains(day);
        int coat = Math.Min(Profile.Interval, Coat + (swim ? 2 : 1));
        return fed with { Coat = coat, Finish = coat == Profile.Interval ? fed.Meal : null };
    }
}

public sealed record FibreLot(int Number, FibreKind Kind, string Producer, int Gathered, WoolFeed Feed,
    bool Soft, YarnStage Stage = YarnStage.Raw, int Spun = 0, DyePlant? Plant = null, int Dyed = 0)
{
    [JsonIgnore]
    public ProductId Product => TinyFarmWool.Item(Kind, Stage).Id;
    [JsonIgnore]
    public int Bonus => Soft ? 3 : 0;
    [JsonIgnore]
    public int Price => TinyFarmWool.Item(Kind, Stage).SellPrice + Bonus;
}

public sealed record FibreLabel(ActorId Owner, FibreLot Lot);
public sealed record WoolProgress(int Revision, int Serial, IReadOnlyList<FibreAnimal> Animals,
    IReadOnlyList<FibreLabel> Labels, IReadOnlyList<FibreLot> Samples, FibreLot? Bath = null,
    bool Brush = false, HuntLog? Hunt = null)
{
    public FibreAnimal? Find(FibreKind kind) => Animals.FirstOrDefault(animal => animal.Kind == kind);

    public FibreLot? Next(FibreKind kind, YarnStage stage) => Labels.FirstOrDefault(label =>
        label.Owner == TinyFarmIds.Player && label.Lot.Kind == kind && label.Lot.Stage == stage)?.Lot;
}

public static partial class TinyFarmWool
{
    public const string Prefix = "tinyfarm-wool-and-whiskers-l6;";
    public static readonly SceneId Green = new("spinner-green");
    public const int Meals = 8;
    public const int RackSize = 12;
    public const int Pages = 12;

    private static readonly FibreProfile[] Animals =
    [
        new("Puddle", "Duckling", "Down", "Gather down", 12, 2, 2, 1, 5,
            "Puddle follows the ripples to the reeds. Rain brings a double moult. Gather loose feathers from her nest."),
        new("Thimble", "Kit", "Angora", "Comb angora", 16, 3, 3, 1, 10,
            "Thimble hides under the bench when the skies open. A gentle comb lifts the loose undercoat."),
        new("Bramble", "Lamb", "Wool", "Shear wool", 22, 4, 4, 2, 8,
            "Bramble likes a scratch behind the bell. A full fleece gives two bundles. Towel her dry before shearing in rain."),
        new("Canela", "Cria", "Alpaca", "Shear fleece", 34, 4, 4, 2, 13,
            "Amaru writes, 'Canela likes the high grass. She'll hum until you answer.' Shear her dry fleece for two bundles."),
        new("Pipkin", "Piglet", "Bristle", "Brush bristles", 20, 3, 2, 1, 7,
            "Brush loose bristles at home. For truffles, take your grown hog to the basket east of the wheel before 18:00.")
    ];

    public static FibreProfile Profile(FibreKind kind) => Animals[(int)kind];
    public static bool Enabled(TinyFarmState state) => TinyFarmGuild.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(TinyFarmWoodland.Prefix, StringComparison.Ordinal) == true;
    public static WoolProgress Progress(TinyFarmState state) => state.Slice?.Wool ?? new(0, 0, [], [], []);

    private static readonly ItemDefinition[][] Products = Enum.GetValues<FibreKind>().Select(MakeItems).ToArray();
    public static readonly IReadOnlyList<ItemDefinition> Items = Products.SelectMany(row => row).ToArray();
    public static ItemDefinition Item(FibreKind kind, YarnStage stage) => Products[(int)kind][(int)stage];

    private static ItemDefinition[] MakeItems(FibreKind kind)
    {
        var animal = Profile(kind);
        string id = animal.Fibre.ToLowerInvariant();
        var raw = new ItemDefinition(new(id + "-fibre"), animal.Fibre, 0, animal.Value);
        if (kind == FibreKind.Pig)
        {
            return [raw];
        }
        return
        [
            raw,
            new(new(id + "-yarn"), animal.Fibre + " yarn", 0, animal.Value + 5),
            new(new(id + "-rose"), "Rose " + id + " yarn", 0, animal.Value + 17),
            new(new(id + "-leaf"), "Leaf " + id + " yarn", 0, animal.Value + 17)
        ];
    }

    public static YarnStage Colour(DyePlant plant) => plant is DyePlant.Radish or DyePlant.Wildflowers
        ? YarnStage.Rose : YarnStage.Leaf;

    public static PaddockSide? DyeField(TinyFarmState state, DyePlant plant)
    {
        if (state.Slice?.Barn?.Grazing is not { } land || plant is not (DyePlant.Wildflowers or DyePlant.Clover)
            || TinyFarmCalendar.Date(TinyFarmCommerce.Today(state)).Season == FarmSeason.Winter)
        {
            return null;
        }
        var crop = plant == DyePlant.Clover ? ForageCrop.Clover : ForageCrop.Wildflowers;
        foreach (var side in Enum.GetValues<PaddockSide>())
        {
            if (land.Get(side).Crop == crop && land.Get(side).Portions > 0)
            {
                return side;
            }
        }
        return null;
    }

    public static ProductId Pigment(DyePlant plant) => new(plant.ToString().ToLowerInvariant());

    internal static FibreAnimal Plan(FibreAnimal animal, TinyFarmDefinitions definitions, int minute)
    {
        int day = TinyFarmCalendar.FarmDay(minute);
        var senses = new WoolObservation(animal.Kind, minute % 1440 / 60, TinyFarmCalendar.Rains(day),
            TinyFarmCalendar.Date(day).Season == FarmSeason.Winter,
            animal.Meal is null && animal.HomeDay < day, animal.Tended == day);
        var goal = definitions.ChooseWoolGoal?.Invoke(senses)
            ?? throw new InvalidOperationException("Missing fibre animal routine.");
        return animal.Goal == goal ? animal : animal with { From = animal.Goal, Goal = goal, Since = minute };
    }

    internal static WoolProgress Shift(WoolProgress book, TinyFarmDefinitions definitions, int minute)
    {
        var animals = book.Animals.ToArray();
        for (int i = 0; i < animals.Length; i++)
        {
            if (minute % 1440 == TinyFarmCalendar.Dawn)
            {
                animals[i] = animals[i].Wake(TinyFarmCalendar.FarmDay(minute));
            }
            animals[i] = Plan(animals[i], definitions, minute);
        }
        return book with { Animals = animals, Revision = checked(book.Revision + 1) };
    }
}
