namespace TinyFarm.Core;

public enum Adoption { Unknown, Introduced, Cultivated, Understood, Established, Traditional }
public enum TableAction { Taste, First, Second, Share }
public enum HouseRecipe { None, Chowder, Skillet, Simmer, Fresh }

public sealed record TableIntent(CropId Crop, TableAction Action, int Day) : GameIntent;
public sealed record TableLine(int Tasted = 0, HouseRecipe Recipe = HouseRecipe.None, int Batch = 0,
    int Shared = 0, int Feast = 0);
public sealed record TableHistory(TableLine Potato, TableLine Tomato);
public sealed record HouseSpecial(HouseRecipe Recipe, CropId Crop, ProductId Item, string Name, int Price,
    TinyFarmFoodEffect Food, string Story);

public static class TinyFarmTable
{
    public const string Prefix = "tinyfarm-changing-table-e4;";
    public static readonly IReadOnlyList<HouseSpecial> Specials =
    [
        new(HouseRecipe.Chowder, TinyFarmExchange.Potato, new("quay-chowder"), "Quay Chowder", 12, new(6, 10),
            "Bram crushes half the potatoes against the pot. His old crew used to judge a chowder by how slowly the spoon fell over."),
        new(HouseRecipe.Skillet, TinyFarmExchange.Potato, new("copper-crisps"), "Copper Crisps", 11, new(5, 9),
            "Bram lets the edges catch in the hot pan. The first batch never makes it past the kitchen door."),
        new(HouseRecipe.Simmer, TinyFarmExchange.Tomato, new("slow-ribbons"), "Slow Ribbons", 16, new(8, 12),
            "Bram cooks the tomatoes down to a deep red sauce. Ada cuts broad ribbons of dough to carry every drop."),
        new(HouseRecipe.Fresh, TinyFarmExchange.Tomato, new("tide-toast"), "Tide Toast", 14, new(5, 11),
            "Bram chops the tomatoes into a bright fresh sauce. He rubs the bread with herbs and spoons it on at the last moment.")
    ];

    public static bool Enabled(TinyFarmState state) =>
        TinyFarmGold.Enabled(state)
        || state.Slice?.Fair is not null && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool Supports(CropId crop) => crop == TinyFarmExchange.Potato || crop == TinyFarmExchange.Tomato;

    public static TableLine Line(TinyFarmState state, CropId crop)
    {
        if (!Supports(crop))
        {
            return new TableLine();
        }
        var history = state.Slice?.Table;
        return (crop == TinyFarmExchange.Potato ? history?.Potato : history?.Tomato) ?? new TableLine();
    }

    private static void Store(TinyFarmState state, CropId crop, TableLine line)
    {
        var history = state.Slice!.Table ?? new TableHistory(new(), new());
        history = crop == TinyFarmExchange.Potato ? history with { Potato = line } : history with { Tomato = line };
        state.Slice = state.Slice with { Table = history };
    }

    public static HouseSpecial Choice(CropId crop, TableAction style)
    {
        var options = Specials.Where(row => row.Crop == crop);
        return style switch
        {
            TableAction.First => options.First(),
            TableAction.Second => options.Last(),
            _ => throw new ArgumentOutOfRangeException(nameof(style))
        };
    }

    public static HouseSpecial? Special(TableLine line) => Specials.SingleOrDefault(row => row.Recipe == line.Recipe);

    public static bool Established(TableLine line, int day) => line.Shared > 0 && line.Shared < day;

    public static IEnumerable<HouseSpecial> OnMenu(TinyFarmState state)
    {
        int day = TinyFarmCommerce.Today(state);
        foreach (var special in Specials)
        {
            var line = Line(state, special.Crop);
            if (line.Recipe == special.Recipe && line.Batch < day)
            {
                yield return special;
            }
        }
    }

    public static bool Uses(CookingRecipeDefinition recipe, CropId crop) =>
        recipe.Note is not null && recipe.Inputs.Any(input => input.Product.Value == crop.Value
            || crop == TinyFarmExchange.Tomato && input.Product == TinyFarmKitchen.Sauce);

    public static int Learned(TinyFarmState state, TinyFarmDefinitions definitions, CropId crop)
    {
        var book = state.Actor(TinyFarmIds.Player).Rpg!.Crafting!;
        return definitions.CookingRecipes.Count(recipe => Uses(recipe, crop) && book.Knows(recipe.Id));
    }

    public static Adoption Stage(TinyFarmState state, TinyFarmDefinitions definitions, CropId crop)
    {
        var entry = TinyFarmExchange.Entry(state, crop);
        if (entry.Arrived == 0)
        {
            return Adoption.Unknown;
        }
        if (entry.First == 0)
        {
            return Adoption.Introduced;
        }
        var line = Line(state, crop);
        if (line.Feast > 0)
        {
            return Adoption.Traditional;
        }
        if (Established(line, TinyFarmCommerce.Today(state)))
        {
            return Adoption.Established;
        }
        return Learned(state, definitions, crop) > 0 ? Adoption.Understood : Adoption.Cultivated;
    }

    public static bool Meal(TinyFarmDefinitions definitions, ProductId item, CropId crop) =>
        Specials.Any(row => row.Item == item && row.Crop == crop)
        || item != TinyFarmKitchen.Sauce && definitions.CookingRecipes.Any(recipe =>
            recipe.OutputProduct == item && Uses(recipe, crop));

    // Reuse remembered gifts, including suppers given on a farm saved before E4.
    public static ActorId[] Guests(TinyFarmState state, TinyFarmDefinitions definitions, CropId crop)
    {
        return (state.Slice?.Friends ?? []).Where(bond => bond.Villager != TinyFarmFestival.Bram
            && bond.Discoveries.Any(item => Meal(definitions, item, crop)))
            .Select(bond => bond.Villager).ToArray();
    }

    internal static void Taste(TinyFarmState state, ActorId villager, ProductId product)
    {
        var crop = new CropId(product.Value);
        if (villager != TinyFarmFestival.Bram || !Enabled(state) || !Supports(crop)
            || TinyFarmExchange.Entry(state, crop).First == 0 || Line(state, crop).Tasted != 0)
        {
            return;
        }
        Store(state, crop, new TableLine(TinyFarmCommerce.Today(state)));
    }

    internal static void Celebrate(TinyFarmState state, int day)
    {
        foreach (var special in OnMenu(state))
        {
            var line = Line(state, special.Crop);
            if (line.Feast == 0 && Established(line, day))
            {
                Store(state, special.Crop, line with { Feast = day });
            }
        }
    }

    public static bool ReadyForSeed(TinyFarmState state, TinyFarmDefinitions definitions, CropId crop)
    {
        var line = Line(state, crop);
        return line.Batch > 0 && line.Batch < TinyFarmCommerce.Today(state) && line.Shared == 0
            && TinyFarmExchange.Entry(state, crop).Picks >= 2 && Learned(state, definitions, crop) >= 3
            && Guests(state, definitions, crop).Length >= 2;
    }

    public static void Validate(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        if (state.Slice?.Table is not { } history)
        {
            return;
        }
        if (!Enabled(state) || history.Potato is null || history.Tomato is null)
        {
            throw new InvalidDataException("Invalid village table.");
        }
        int day = TinyFarmCommerce.Today(state);
        foreach (var crop in new[] { TinyFarmExchange.Potato, TinyFarmExchange.Tomato })
        {
            var line = Line(state, crop);
            var entry = TinyFarmExchange.Entry(state, crop);
            if (line == new TableLine())
            {
                continue;
            }
            if (entry.First == 0 || line.Tasted < entry.First || line.Tasted > day
                || !TinyFarmFriendships.Get(state, TinyFarmFestival.Bram).Discoveries.Contains(new ProductId(crop.Value))
                || (line.Batch == 0) != (line.Recipe == HouseRecipe.None)
                || line.Batch != 0 && (Special(line)?.Crop != crop || line.Batch <= line.Tasted || line.Batch > day
                    || Learned(state, definitions, crop) == 0)
                || line.Shared != 0 && (line.Batch == 0 || line.Shared <= line.Batch || line.Shared > day
                    || entry.Picks < 2 || Learned(state, definitions, crop) < 3 || Guests(state, definitions, crop).Length < 2)
                || line.Feast != 0 && (!Established(line, line.Feast) || line.Feast > day
                    || TinyFarmCalendar.Date(line.Feast).Day != TinyFarmFair.ShowDay))
            {
                throw new InvalidDataException($"Invalid {crop.Value} adoption history.");
            }
        }
    }

    internal static void Record(TinyFarmState state, CropId crop, TableAction action, int day)
    {
        var line = Line(state, crop);
        if (action == TableAction.Share)
        {
            Store(state, crop, line with { Shared = day });
            return;
        }
        var chosen = Choice(crop, action);
        Store(state, crop, line with { Batch = day, Recipe = chosen.Recipe });
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveTable(TinyFarmState state, ActorState actor, IntentEnvelope envelope, TableIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        if (!actor.IsPlayer || !TinyFarmTable.Enabled(state) || day != intent.Day || definitions is null
            || !TinyFarmTable.Supports(intent.Crop) || TinyFarmExchange.Entry(state, intent.Crop).First == 0)
        {
            return Rejected(envelope, IntentReason.TableUnavailable);
        }

        var line = TinyFarmTable.Line(state, intent.Crop);
        var crop = definitions.Crop(intent.Crop);
        bool share = intent.Action == TableAction.Share;
        ActorId target = share ? TinyFarmIds.Sela : TinyFarmFestival.Bram;
        if (intent.Action == TableAction.Taste && line.Tasted == 0)
        {
            return ResolveGift(state, actor, envelope, new OfferGiftIntent(target, crop.HarvestItemId));
        }
        if (share)
        {
            if (!TinyFarmTable.ReadyForSeed(state, definitions, crop.Id))
            {
                return Rejected(envelope, IntentReason.TableUnavailable);
            }
        }
        else if (intent.Action is not (TableAction.First or TableAction.Second) || line.Tasted == 0
            || line.Tasted >= day || line.Batch != 0 || TinyFarmTable.Learned(state, definitions, crop.Id) == 0)
        {
            return Rejected(envelope, IntentReason.TableUnavailable);
        }
        if (TinyFarmCommerce.Closed(state, share ? TradeAction.Seed : TradeAction.Soup) is not null)
        {
            return Rejected(envelope, IntentReason.StoreClosed);
        }
        ProductId item = share ? crop.SeedItemId : crop.HarvestItemId;
        int count = share ? 1 : 2;
        int held = state.ProductCount(actor.Id, item);
        if (held < count)
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        SetProductCount(state, actor.Id, item, held - count);
        TinyFarmTable.Record(state, crop.Id, intent.Action, day);
        TinyFarmFriendships.Store(state, TinyFarmFriendships.Get(state, target), 2);
        return Accepted(envelope, new GameEvent(GameEventKind.TableChanged, actor.Id, Target: target,
            Product: item, Crop: crop.Id, Amount: count, Day: day));
    }
}
