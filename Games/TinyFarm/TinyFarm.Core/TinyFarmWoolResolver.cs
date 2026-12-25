namespace TinyFarm.Core;

public static partial class TinyFarmWool
{
    public static ProductId FeedProduct(WoolFeed feed) => TinyFarmProvisioner.Feeds[(int)feed].Output;

    public static int Stock(TinyFarmState state, WoolFeed feed)
    {
        if (feed == WoolFeed.Hay)
        {
            return state.Slice?.Barn?.Grazing?.Hay ?? 0;
        }
        return state.ProductCount(TinyFarmIds.Player, FeedProduct(feed));
    }

    public static string? Blocked(TinyFarmState state, WoolIntent intent)
    {
        var book = Progress(state);
        if (!Enabled(state) || state.Slice?.Pasture is not { Coop: > 0 }
            || !Enum.IsDefined(intent.Action) || !Enum.IsDefined(intent.Species)
            || !Enum.IsDefined(intent.Feed) || !Enum.IsDefined(intent.Plant)
            || intent.Day != TinyFarmCommerce.Today(state) || intent.Revision != book.Revision)
        {
            return "Check the date and the flock again.";
        }
        var animal = book.Find(intent.Species);
        if (intent.Action == WoolAction.Welcome)
        {
            if (intent.Species == FibreKind.Alpaca && !TinyFarmWoodland.Introduced(state))
            {
                return "Meet Amaru at Willow Landing and accept the potato seeds first.";
            }
            return animal is null ? null : "This pen already has a resident.";
        }
        if (animal is null)
        {
            return "Welcome this animal first.";
        }
        switch (intent.Action)
        {
            case WoolAction.Name:
                if (!TinyFarmPasture.ValidName(intent.Name) || book.Animals.Any(other =>
                    string.Equals(other.Name, intent.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    return "Choose a different name with at least one letter.";
                }
                break;
            case WoolAction.Tend when animal.Tended == intent.Day:
                return "Already tended today. Come back tomorrow.";
            case WoolAction.Feed:
                if (animal.Rack.Count >= RackSize)
                {
                    return "The rack is full.";
                }
                if (intent.Feed == WoolFeed.Hay && animal.Kind is FibreKind.Duck or FibreKind.Pig)
                {
                    return "Ducks and pigs need milled feed. Save hay for the grazers.";
                }
                if (Stock(state, intent.Feed) == 0)
                {
                    return intent.Feed == WoolFeed.Hay ? "Cut hay at the barn first." : "Mill soybeans or maize for more feed.";
                }
                break;
            case WoolAction.Gather:
                if (!animal.Ready)
                {
                    return animal.Adult ? "Give the coat more fed mornings." : "Let this youngster grow up first.";
                }
                if (animal.Kind is FibreKind.Sheep or FibreKind.Alpaca && TinyFarmCalendar.Rains(intent.Day) && animal.Tended != intent.Day)
                {
                    return $"The fleece is wet. Tend {animal.Name} under cover before shearing.";
                }
                break;
            case WoolAction.Bind:
                if (intent.Species != FibreKind.Pig || book.Brush)
                {
                    return "The truffle brush is already packed.";
                }
                if (book.Next(FibreKind.Pig, YarnStage.Raw)?.Number != intent.Lot)
                {
                    return "Brush the hog for a bundle of bristles first.";
                }
                break;
            case WoolAction.Spin or WoolAction.Dye when intent.Species == FibreKind.Pig:
                return "Bristles bind into a brush at the wheel.";
            case WoolAction.Spin when book.Next(intent.Species, YarnStage.Raw)?.Number != intent.Lot:
                return "Collect a bundle of " + animal.Profile.Fibre.ToLowerInvariant() + " first.";
            case WoolAction.Dye:
                if (book.Bath is not null)
                {
                    return "Lift the current skein before setting another.";
                }
                if (book.Next(intent.Species, YarnStage.Natural)?.Number != intent.Lot)
                {
                    return "Spin a natural skein first.";
                }
                if (intent.Plant is DyePlant.Clover or DyePlant.Wildflowers)
                {
                    if (DyeField(state, intent.Plant) is null)
                    {
                        return "Grow this forage in a paddock. Flowers are dormant in winter.";
                    }
                }
                else if (state.ProductCount(TinyFarmIds.Player, Pigment(intent.Plant)) == 0)
                {
                    return $"Bring one {Pigment(intent.Plant).Value} or choose another dye.";
                }
                break;
            case WoolAction.Lift:
                if (book.Bath is not { } bath || bath.Number != intent.Lot || bath.Kind != intent.Species)
                {
                    return "Check which skein is soaking.";
                }
                if (intent.Day <= bath.Dyed)
                {
                    return "The colour needs one dawn to take.";
                }
                break;
        }
        return null;
    }

    internal static void Remove(TinyFarmState state, ActorId owner, ProductId product, int count, ActorId? destination)
    {
        var book = state.Slice!.Wool!;
        var labels = book.Labels.ToList();
        foreach (var label in book.Labels.Where(row => row.Owner == owner && row.Lot.Product == product).Take(count))
        {
            labels.Remove(label);
            if (destination is ActorId target)
            {
                labels.Add(label with { Owner = target });
            }
        }
        state.Slice = state.Slice with { Wool = book with { Labels = labels, Revision = book.Revision + 1 } };
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveWool(TinyFarmState state, ActorState actor, IntentEnvelope envelope, WoolIntent intent)
    {
        if (state.CurrentScene != TinyFarmWool.Green)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        if (!actor.IsPlayer || definitions is null || TinyFarmWool.Blocked(state, intent) is not null)
        {
            return Rejected(envelope, IntentReason.WoolUnavailable);
        }
        var book = TinyFarmWool.Progress(state);
        var animals = book.Animals.ToList();
        var labels = book.Labels.ToList();
        var kind = intent.Species;
        var profile = TinyFarmWool.Profile(kind);
        int day = intent.Day;
        int index = animals.FindIndex(row => row.Kind == kind);
        int amount = 0;
        ProductId? product = null;
        if (intent.Action == WoolAction.Welcome)
        {
            if (actor.Money < profile.Price)
            {
                return Rejected(envelope, IntentReason.InsufficientFunds);
            }
            string name = profile.Name;
            if (animals.Any(row => string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                name = new[] { "Briar", "Sorrel", "Daisy", "Hazel", "Pearl" }.First(candidate => animals.All(row =>
                    !string.Equals(candidate, row.Name, StringComparison.OrdinalIgnoreCase)));
            }
            var rack = Enumerable.Repeat(WoolFeed.Protein, TinyFarmWool.Meals).ToArray();
            var arrival = new FibreAnimal(kind, name, day, rack, Since: state.Minute);
            animals.Add(TinyFarmWool.Plan(arrival, definitions, state.Minute));
            ReplaceActor(state, actor with { Money = actor.Money - profile.Price });
            amount = -profile.Price;
        }
        else
        {
            var animal = animals[index];
            switch (intent.Action)
            {
                case WoolAction.Tend:
                    animals[index] = animal with { Tended = day, Trust = TinyFarmNursery.Tend(animal.Trust, animal.Temper) };
                    break;
                case WoolAction.Name:
                    animals[index] = animal with { Name = intent.Name! };
                    break;
                case WoolAction.Feed:
                    if (intent.Feed == WoolFeed.Hay)
                    {
                        var land = state.Slice!.Barn!.Grazing!;
                        UpdateField(land with { Hay = land.Hay - 1 });
                    }
                    else
                    {
                        product = TinyFarmWool.FeedProduct(intent.Feed);
                        Spend(product.Value);
                    }
                    amount = -1;
                    animals[index] = animal with { Rack = [.. animal.Rack, intent.Feed] };
                    break;
                case WoolAction.Gather:
                    product = TinyFarmWool.Item(kind, YarnStage.Raw).Id;
                    amount = profile.Yield;
                    if (!CanAddProduct(state, actor.Id, product.Value, amount))
                    {
                        return Rejected(envelope, IntentReason.InventoryFull);
                    }
                    for (int i = 1; i <= amount; i++)
                    {
                        var lot = new FibreLot(book.Serial + i, kind, animal.Name, day, animal.Finish!.Value, animal.Soft(day));
                        labels.Add(new FibreLabel(actor.Id, lot));
                    }
                    Add(product.Value, amount);
                    book = book with { Serial = book.Serial + amount };
                    animals[index] = animal with { Gathered = animal.Gathered + amount, Coat = 0, Finish = null };
                    Practice(state, actor.Id, 3 * amount);
                    break;
                case WoolAction.Bind:
                    var bristles = book.Next(FibreKind.Pig, YarnStage.Raw)!;
                    Spend(bristles.Product);
                    labels.Remove(new FibreLabel(actor.Id, bristles));
                    book = book with { Brush = true };
                    product = bristles.Product;
                    amount = -1;
                    break;
                case WoolAction.Spin:
                    var fibre = book.Next(kind, YarnStage.Raw)!;
                    var yarn = fibre with { Stage = YarnStage.Natural, Spun = day };
                    if (!CraftOutputFits(state, actor.Id, [new(fibre.Product, 1)], yarn.Product, 1))
                    {
                        return Rejected(envelope, IntentReason.InventoryFull);
                    }
                    Spend(fibre.Product);
                    labels.Remove(new FibreLabel(actor.Id, fibre));
                    labels.Add(new FibreLabel(actor.Id, yarn));
                    product = yarn.Product;
                    amount = 1;
                    Add(product.Value, amount);
                    break;
                case WoolAction.Dye:
                    var plain = book.Next(kind, YarnStage.Natural)!;
                    if (TinyFarmWool.DyeField(state, intent.Plant) is PaddockSide side)
                    {
                        var pasture = state.Slice!.Barn!.Grazing!;
                        var plot = pasture.Get(side);
                        UpdateField(pasture.Set(side, plot with { Portions = plot.Portions - 1 }));
                    }
                    else
                    {
                        Spend(TinyFarmWool.Pigment(intent.Plant));
                    }
                    Spend(plain.Product);
                    labels.Remove(new FibreLabel(actor.Id, plain));
                    var dyed = plain with { Stage = TinyFarmWool.Colour(intent.Plant), Plant = intent.Plant, Dyed = day };
                    book = book with { Bath = dyed };
                    product = plain.Product;
                    amount = -1;
                    break;
                case WoolAction.Lift:
                    var ready = book.Bath!;
                    if (!CanAddProduct(state, actor.Id, ready.Product, 1))
                    {
                        return Rejected(envelope, IntentReason.InventoryFull);
                    }
                    labels.Add(new FibreLabel(actor.Id, ready));
                    book = book with { Bath = null, Samples = book.Samples.Prepend(ready).Take(TinyFarmWool.Pages).ToArray() };
                    product = ready.Product;
                    amount = 1;
                    Add(product.Value, amount);
                    break;
            }
        }
        state.Slice = state.Slice! with
        {
            Wool = book with { Animals = animals, Labels = labels, Revision = checked(book.Revision + 1) }
        };
        return Accepted(envelope, new GameEvent(GameEventKind.WoolChanged, actor.Id, Day: day, Product: product, Amount: amount));

        void Spend(ProductId id)
        {
            SetProductCount(state, actor.Id, id, state.ProductCount(actor.Id, id) - 1, labelsHandled: true);
        }

        void Add(ProductId id, int quantity)
        {
            SetProductCount(state, actor.Id, id, state.ProductCount(actor.Id, id) + quantity);
        }

        void UpdateField(GrazingProgress land)
        {
            var barn = state.Slice!.Barn!;
            state.Slice = state.Slice with { Barn = barn with { Grazing = land, Revision = checked(barn.Revision + 1) } };
        }
    }
}
