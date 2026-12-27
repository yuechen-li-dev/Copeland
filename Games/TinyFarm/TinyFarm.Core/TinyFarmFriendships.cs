namespace TinyFarm.Core;

public sealed record OfferGiftIntent(ActorId Villager, ProductId Product) : GameIntent;
public sealed record ShareMemoryIntent(ActorId Villager, MemoryChoice Choice) : GameIntent;

public enum MemoryChoice { None, First, Second }
public enum GiftTaste { Dislikes, Accepts, Likes, Loves }

public sealed record Friendship(
    ActorId Villager,
    int Points,
    int TalkDay,
    int OfferDay,
    ProductId? LastOffer,
    IReadOnlyList<ProductId> Discoveries,
    int MemoryDay = 0,
    MemoryChoice Choice = MemoryChoice.None);

public static class TinyFarmFriendships
{
    public const string VillagePrefix = "tinyfarm-willowmere-v2;";
    public const int StoryPoints = 8;
    public const int CloseFriend = 16;
    public const int Maximum = 24;

    public static bool IsResident(TinyFarmState state, ActorId id)
    {
        return state.Slice?.Fair is not null
            && (state.DefinitionSetId?.StartsWith(VillagePrefix, StringComparison.Ordinal) == true
                || TinyFarmCommerce.Enabled(state))
            && id.Value is "mara" or "elias" or "sela" or "ada" or "bram" or "nell" or "iona" or "corin" or "hilda"
            && state.Actors.Any(actor => actor.Id == id && TinyFarmAgentPolicy.IsScheduled(actor));
    }

    public static bool Nearby(TinyFarmState state, ActorId id)
    {
        if (!IsResident(state, id))
        {
            return false;
        }
        var player = state.ActorScene(TinyFarmIds.Player);
        var villager = state.ActorScene(id);
        const long reach = TinyFarmSpatialQueries.InteractionRangeUnits;
        return player.Scene == villager.Scene && player.WorldPosition.SquaredDistance(villager.WorldPosition) <= reach * reach;
    }

    public static Friendship Get(TinyFarmState state, ActorId id)
    {
        return state.Slice?.Friends?.FirstOrDefault(row => row.Villager == id)
            ?? new Friendship(id, 0, 0, 0, null, []);
    }

    public static string Rank(int points) => points switch
    {
        >= Maximum => "Kindred spirit",
        >= CloseFriend => "Close friend",
        >= StoryPoints => "Friend",
        > 0 => "Acquaintance",
        _ => "New face"
    };

    public static int Today(TinyFarmState state) => TinyFarmCalendar.FarmDay(state.Minute);

    public static bool CanOffer(TinyFarmState state, TinyFarmDefinitions definitions, ProductId item)
    {
        // Zora's imported peppers remain kitchen supplies until the player can grow them.
        if (item == TinyFarmKitchen.Pepper && !TinyFarmExchange.Known(state, TinyFarmGold.Pepper))
        {
            return false;
        }
        return !TinyFarmNaturalist.Unknown(state, item) && CanOffer(definitions, item);
    }

    public static bool CanOffer(TinyFarmDefinitions definitions, ProductId item)
    {
        bool wild = definitions.Identity.StartsWith(TinyFarmWild.Prefix, StringComparison.Ordinal);
        if (wild && TinyFarmWild.Patches.Any(patch => patch.Item.Id == item))
        {
            return true;
        }
        bool hasGuild = wild || definitions.Identity.StartsWith(TinyFarmShow.Prefix, StringComparison.Ordinal)
            || definitions.Identity.StartsWith(TinyFarmNursery.Prefix, StringComparison.Ordinal)
            || definitions.Identity.StartsWith(TinyFarmGuild.Prefix, StringComparison.Ordinal);
        if ((definitions.Identity.StartsWith(TinyFarmProvisioner.Prefix, StringComparison.Ordinal)
            || definitions.Identity.StartsWith(TinyFarmBreakfast.Prefix, StringComparison.Ordinal)
            || definitions.Identity.StartsWith(TinyFarmPasture.Prefix, StringComparison.Ordinal)
            || definitions.Identity.StartsWith(TinyFarmBarn.Prefix, StringComparison.Ordinal)
            || definitions.Identity.StartsWith(TinyFarmWool.Prefix, StringComparison.Ordinal)
            || definitions.Identity.StartsWith(TinyFarmWoodland.Prefix, StringComparison.Ordinal)
            || hasGuild
            || definitions.Identity.StartsWith(TinyFarmDairy.Prefix, StringComparison.Ordinal)
            || definitions.Identity.StartsWith(TinyFarmGrazing.Prefix, StringComparison.Ordinal))
            && (TinyFarmCircle.Sampleable(item) || TinyFarmProvisioner.Stock.Any(row => row.Product == item)))
        {
            return true;
        }
        if ((definitions.Identity.StartsWith(TinyFarmGrand.Prefix, StringComparison.Ordinal)
            || definitions.Identity.StartsWith(TinyFarmCircle.Prefix, StringComparison.Ordinal))
            && TinyFarmCircle.Sampleable(item))
        {
            return true;
        }
        // Reserve the mushrooms for Mara's supper.
        if (item == TinyFarmIds.SauteedHenOfTheWoods)
        {
            return false;
        }
        if (hasGuild
            && TinyFarmGuild.Items.Any(product => product.Id == item && product.Food is not null))
        {
            return true;
        }
        if ((definitions.Identity.StartsWith(TinyFarmWoodland.Prefix, StringComparison.Ordinal)
            || hasGuild)
            && TinyFarmWoodland.Finds.Any(find => find.Id == item))
        {
            return true;
        }
        if ((definitions.Identity.StartsWith(TinyFarmWoodland.Prefix, StringComparison.Ordinal)
            || hasGuild
            || definitions.Identity.StartsWith(TinyFarmWool.Prefix, StringComparison.Ordinal))
            && TinyFarmWool.Items.Any(product => product.Id == item))
        {
            return true;
        }
        if (TinyFarmVine.Fruits.Any(row => row.Raw.Id == item || row.Juice.Id == item)
            || TinyFarmCellar.IsJar(item) || TinyFarmTable.Specials.Any(special => special.Item == item)
            || TinyFarmProcessing.Find(item)?.Food is not null
            || TinyFarmGlass.Sweets.Any(row => row.Output == item) || TinyFarmGlass.Plants.Any(row => row.Raw == item))
        {
            return definitions.Items.Any(row => row.Id == item);
        }
        return item == TinyFarmCommerce.Pie && definitions.Items.Any(row => row.Id == item)
            || definitions.Crops.Any(crop => crop.HarvestItemId == item)
            || definitions.CookingRecipes.Any(recipe => recipe.OutputProduct == item
                || recipe.Crafting?.Modifiers.Any(modifier => modifier.Output == item) == true);
    }

    public static GiftTaste Taste(TinyFarmState state, TinyFarmDefinitions definitions, ActorId id, ProductId product)
    {
        if (TinyFarmCircle.Enabled(state) && TinyFarmCircle.Sampleable(product) && IsResident(state, id))
        {
            return TinyFarmCircle.GiftOpinion(state, id, product);
        }
        if (id == TinyFarmFestival.Nell && product.Value == "tomato")
        {
            var gifts = Get(state, id).Discoveries;
            return gifts.Any(item => TinyFarmTable.Meal(definitions, item, TinyFarmExchange.Tomato))
                ? GiftTaste.Likes : GiftTaste.Dislikes;
        }
        return Taste(id, product);
    }

    public static GiftTaste Taste(ActorId id, ProductId product) => (id.Value, product.Value) switch
    {
        ("iona", "apple" or "apple-juice") or ("nell", "pear-juice") => GiftTaste.Loves,
        ("ada", "grape-juice") or ("corin", "pineapple-juice") or ("bram", "orchard-slaw") => GiftTaste.Loves,
        (_, "grapes" or "apple" or "pear" or "apple-juice" or "grape-juice"
            or "pear-juice" or "pineapple-juice" or "orchard-slaw") => GiftTaste.Likes,
        ("mara", "cellar-turnip") or ("ada", "rose-radish") or ("nell", "sunset-carrot") => GiftTaste.Loves,
        ("bram", "sauerkraut") or ("elias", "jade-beans") or ("sela", "ember-pickle") => GiftTaste.Loves,
        ("bram" or "ada", "dark-chocolate") => GiftTaste.Loves,
        ("nell" or "iona", "vanilla-truffles") => GiftTaste.Loves,
        ("sela" or "corin", "dipped-rings") => GiftTaste.Loves,
        (_, "dark-chocolate" or "vanilla-truffles" or "dipped-rings" or "pineapple") => GiftTaste.Likes,
        ("bram", "hot-sauce" or "harvest-bowl") => GiftTaste.Loves,
        ("ada", "peanut-butter" or "pickled-beans") => GiftTaste.Loves,
        ("hilda", "smokehouse-omelette" or "hand-pie") => GiftTaste.Loves,
        ("nell", "orchard-custard" or "amber-flan") => GiftTaste.Loves,
        ("ada", "cheese-wheels" or "drover-stew") => GiftTaste.Loves,
        ("bram", "white-stew" or "cloud-omelette") => GiftTaste.Loves,
        ("mara", "garden-omelette" or "fruit-turnover") => GiftTaste.Loves,
        ("sela", "field-stew" or "baked-custard") => GiftTaste.Loves,
        ("hilda", "purple-jam") => GiftTaste.Dislikes,
        ("nell", "purple-jam" or "squash-relish") => GiftTaste.Loves,
        ("sela", "peppers-in-oil") => GiftTaste.Loves,
        (_, "squash-relish" or "pickled-beans" or "peanut-butter" or "purple-jam"
            or "hot-sauce" or "peppers-in-oil" or "harvest-bowl") => GiftTaste.Likes,
        ("bram", "potato" or "tomato" or "tomato-sauce") => GiftTaste.Likes,
        ("ada", "hill-dumplings" or "potato-cakes" or "slow-ribbons") => GiftTaste.Loves,
        ("sela", "three-treasures" or "garden-bake" or "ruby-salad") => GiftTaste.Loves,
        ("nell", "salted-fans" or "ember-potato" or "tide-toast") => GiftTaste.Loves,
        ("mara" or "iona", "ruby-salad" or "garden-bake") => GiftTaste.Loves,
        ("elias" or "corin", "ferry-stew" or "quay-chowder" or "copper-crisps") => GiftTaste.Loves,
        (_, "ember-potato" or "potato-cakes" or "hill-dumplings" or "three-treasures" or "ferry-stew"
            or "salted-fans" or "ruby-salad" or "garden-bake" or "quay-chowder" or "copper-crisps"
            or "slow-ribbons" or "tide-toast") => GiftTaste.Likes,
        ("mara", "turnip" or "turnip-broth") => GiftTaste.Loves,
        ("mara", "carrot" or "spinach-stew") => GiftTaste.Likes,
        ("mara", "pickled-radish") => GiftTaste.Dislikes,
        ("elias", "spinach" or "spinach-stew") => GiftTaste.Loves,
        ("elias", "turnip" or "cabbage-rolls") => GiftTaste.Likes,
        ("elias", "eggplant") => GiftTaste.Dislikes,
        ("sela", "eggplant" or "roast-eggplant") => GiftTaste.Loves,
        ("sela", "spinach" or "pickled-radish") => GiftTaste.Likes,
        ("sela", "cabbage") => GiftTaste.Dislikes,
        ("ada", "radish" or "pickled-radish") => GiftTaste.Loves,
        ("ada", "carrot" or "salted-turnip-soup") => GiftTaste.Likes,
        ("ada", "turnip") => GiftTaste.Dislikes,
        ("ada" or "nell" or "elias", "mill-pie") => GiftTaste.Likes,
        ("bram", "turnip" or "cabbage-rolls") => GiftTaste.Loves,
        ("bram", "cabbage" or "salted-turnip-soup") => GiftTaste.Likes,
        ("bram", "radish") => GiftTaste.Dislikes,
        ("hilda", "soybean" or "daisy-beans" or "bacon-and-eggs") => GiftTaste.Loves,
        ("hilda", "aged-wheel" or "reserve-wheel") => GiftTaste.Loves,
        ("hilda", "warden-pie" or "trail-roll") => GiftTaste.Loves,
        ("bram", "smoked-pheasant" or "amber-pork") => GiftTaste.Loves,
        ("bram", "ivory-truffle" or "black-truffle") => GiftTaste.Loves,
        ("mara", "chanterelle") => GiftTaste.Loves,
        _ when TinyFarmWild.Patches.Any(p => p.Item.Id == product && p.Favourite == id) => GiftTaste.Likes,
        ("nell", "alpaca-rose" or "alpaca-leaf") => GiftTaste.Loves,
        ("hilda", "bristle-fibre") => GiftTaste.Likes,
        ("ada", "angora-rose" or "angora-leaf") => GiftTaste.Loves,
        ("nell", "wool-rose" or "wool-leaf") => GiftTaste.Loves,
        ("hilda", "down-rose" or "down-leaf") => GiftTaste.Loves,
        ("ada", "yogurt") => GiftTaste.Loves,
        ("bram", "young-wheel" or "aged-wheel" or "reserve-wheel") => GiftTaste.Loves,
        ("hilda", "carrot" or "apple" or "egg") => GiftTaste.Likes,
        ("iona", "turnip" or "carrot") => GiftTaste.Loves,
        ("iona", "spinach" or "cabbage-rolls") => GiftTaste.Likes,
        ("iona", "mill-pie") => GiftTaste.Dislikes,
        ("corin", "mill-pie" or "radish") => GiftTaste.Loves,
        ("corin", "turnip-broth" or "cabbage") => GiftTaste.Likes,
        ("corin", "spinach") => GiftTaste.Dislikes,
        ("nell", "carrot" or "salted-turnip-soup") => GiftTaste.Loves,
        ("nell", "turnip-broth" or "turnip" or "spinach") => GiftTaste.Likes,
        ("nell", "eggplant") => GiftTaste.Dislikes,
        _ => GiftTaste.Accepts
    };

    public static int Value(GiftTaste taste) => taste switch
    {
        GiftTaste.Loves => 5,
        GiftTaste.Likes => 3,
        GiftTaste.Accepts => 1,
        _ => 0
    };

    internal static void Greet(TinyFarmState state, ActorId villager)
    {
        var bond = Get(state, villager);
        if (bond.TalkDay != Today(state))
        {
            Store(state, bond with { TalkDay = Today(state) }, 2);
        }
    }

    internal static int Store(TinyFarmState state, Friendship bond, int gain)
    {
        int points = Math.Min(Maximum, bond.Points + gain);
        var slice = state.Slice!;
        var others = (slice.Friends ?? []).Where(row => row.Villager != bond.Villager);
        var updated = others.Append(bond with { Points = points })
            .OrderBy(row => row.Villager.Value, StringComparer.Ordinal).ToArray();
        state.Slice = slice with { Friends = updated };
        return points - bond.Points;
    }

    public static void Validate(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        int today = Today(state);
        var seen = new HashSet<ActorId>();
        foreach (var row in state.Slice?.Friends ?? [])
        {
            if (row is null || !IsResident(state, row.Villager) || !seen.Add(row.Villager)
                || row.Points is < 0 or > Maximum || row.TalkDay < 0 || row.TalkDay > today
                || row.OfferDay < 0 || row.OfferDay > today || (row.OfferDay == 0) != (row.LastOffer is null)
                || row.Discoveries is null || (row.OfferDay == 0) != (row.Discoveries.Count == 0)
                || row.LastOffer is ProductId last && !row.Discoveries.Contains(last)
                || row.Discoveries.Distinct().Count() != row.Discoveries.Count
                || row.Discoveries.Any(product => !CanOffer(definitions, product))
                || !Enum.IsDefined(row.Choice) || row.MemoryDay < 0 || row.MemoryDay > today
                || (row.Choice == MemoryChoice.None) != (row.MemoryDay == 0)
                || row.MemoryDay > 0 && row.Points < StoryPoints)
            {
                throw new InvalidDataException("Invalid Willowmere friendship or memory.");
            }
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private static bool CanVisit(TinyFarmState state, ActorState actor, ActorId villager)
    {
        return actor.IsPlayer && TinyFarmFriendships.Nearby(state, villager);
    }

    private IntentResult ResolveGift(TinyFarmState state, ActorState actor, IntentEnvelope envelope, OfferGiftIntent gift)
    {
        if (!CanVisit(state, actor, gift.Villager))
        {
            return Rejected(envelope, IntentReason.TargetAbsent);
        }
        var bond = TinyFarmFriendships.Get(state, gift.Villager);
        int today = TinyFarmFriendships.Today(state);
        if (bond.OfferDay == today)
        {
            return Rejected(envelope, IntentReason.GiftAlreadyOffered);
        }
        if (definitions is null || !TinyFarmFriendships.CanOffer(state, definitions, gift.Product)
            || TinyFarmCircle.Dry(gift.Villager) && TinyFarmVault.IsDrink(gift.Product))
        {
            return Rejected(envelope, IntentReason.UnsuitableGift);
        }
        int count = state.ProductCount(actor.Id, gift.Product);
        if (count < 1)
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        var taste = TinyFarmFriendships.Taste(state, definitions, gift.Villager, gift.Product);
        if (TinyFarmCircle.Enabled(state) && TinyFarmCircle.Sampleable(gift.Product))
        {
            var sample = TinyFarmCircle.Sample(state, gift.Product);
            TinyFarmCircle.Remember(state, gift.Villager, sample, taste);
        }
        if (taste != GiftTaste.Dislikes)
        {
            SetProductCount(state, actor.Id, gift.Product, count - 1);
        }
        var discoveries = bond.Discoveries.Append(gift.Product).Distinct().ToArray();
        int gained = TinyFarmFriendships.Store(state, bond with
        {
            LastOffer = gift.Product,
            OfferDay = today,
            Discoveries = discoveries
        }, TinyFarmFriendships.Value(taste));
        TinyFarmTable.Taste(state, gift.Villager, gift.Product);
        return Accepted(envelope, new GameEvent(GameEventKind.GiftOffered, actor.Id,
            Target: gift.Villager, Product: gift.Product, Day: today, Amount: gained));
    }

    private static IntentResult ResolveMemory(TinyFarmState state, ActorState actor, IntentEnvelope envelope,
        ShareMemoryIntent memory)
    {
        if (!CanVisit(state, actor, memory.Villager))
        {
            return Rejected(envelope, IntentReason.TargetAbsent);
        }
        var bond = TinyFarmFriendships.Get(state, memory.Villager);
        if (bond.Points < TinyFarmFriendships.StoryPoints || bond.Choice != MemoryChoice.None
            || memory.Choice is not (MemoryChoice.First or MemoryChoice.Second))
        {
            return Rejected(envelope, IntentReason.MemoryUnavailable);
        }
        int today = TinyFarmFriendships.Today(state);
        int gained = TinyFarmFriendships.Store(state, bond with { MemoryDay = today, Choice = memory.Choice }, 2);
        return Accepted(envelope, new GameEvent(GameEventKind.MemoryShared, actor.Id,
            Target: memory.Villager, Day: today, Amount: gained));
    }
}
