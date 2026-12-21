namespace TinyFarm.Core;

public enum ExchangeAction { Meet, Send, Collect, SaveSeed, Replace, Trial }
public sealed record SeedExchangeIntent(ExchangeAction Action, CropId Crop, int Day) : GameIntent;
public sealed record AlmanacEntry(CropId Crop, int Arrived = 0, int First = 0, int Picks = 0, int Replaced = 0);
public sealed record SeedShipment(CropId Sent, int Level, int Day, CropId ReturnCrop);
public sealed record ExchangeLedger(IReadOnlyList<AlmanacEntry> Entries, SeedShipment? Pending = null,
    SeedShipment? Letter = null)
{
    public ExchangeLedger Update(AlmanacEntry page)
    {
        var entries = Entries.Where(row => row.Crop != page.Crop).Append(page)
            .OrderBy(row => row.Crop.Value, StringComparer.Ordinal).ToArray();
        return this with { Entries = entries };
    }
}

public static class TinyFarmExchange
{
    public const string Prefix = "tinyfarm-seed-exchange-e2;";
    public static readonly CropId Potato = new("potato");
    public static readonly CropId Tomato = new("tomato");

    public static bool Enabled(TinyFarmState state) =>
        TinyFarmKitchen.Enabled(state)
        || state.Slice?.Fair is not null && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool Imported(CropId crop) => crop == Potato || crop == Tomato || TinyFarmGold.IsCrop(crop);

    public static CropDefinition[] LocalCrops(TinyFarmDefinitions definitions) =>
        definitions.Crops.Where(crop => !Imported(crop.Id)).OrderBy(crop => crop.Seasons!.ArtRow).ToArray();

    public static AlmanacEntry Entry(TinyFarmState state, CropId crop) =>
        state.Slice?.Exchange?.Entries.FirstOrDefault(row => row.Crop == crop) ?? new AlmanacEntry(crop);

    public static bool Known(TinyFarmState state, CropId crop) => !Imported(crop) || Entry(state, crop).Arrived > 0;

    public static bool Visiting(TinyFarmState state) =>
        Enabled(state) && TinyFarmFerry.Visitor(state) == RiverVisitor.Zora;

    public static int NextAmaru(TinyFarmState state)
    {
        int visit = TinyFarmFerry.NextVisit(state);
        if (visit > 0 && TinyFarmFerry.Passenger(state.Slice!.Ferry!.Opened, visit) == RiverVisitor.Tavi)
        {
            visit += TinyFarmFerry.Interval;
        }
        return visit;
    }

    public static bool Ready(TinyFarmState state, SeedShipment shipment)
    {
        int due = shipment.Day + TinyFarmFerry.Interval;
        int day = TinyFarmCommerce.Today(state);
        return day > due || day == due && state.Minute % 1440 >= TinyFarmFerry.Arrival;
    }

    public static bool NeedsStock(TinyFarmState state, CropDefinition crop)
    {
        if (!Imported(crop.Id) || !Known(state, crop.Id))
        {
            return false;
        }
        foreach (var owner in new[] { TinyFarmIds.Player, TinyFarmIds.ShippingChest })
        {
            if (state.ProductCount(owner, crop.SeedItemId) > 0 || state.ProductCount(owner, crop.HarvestItemId) > 0)
            {
                return false;
            }
        }
        return !state.FarmPlots.Any(plot => plot.Giant is null && plot.Plants().Any(plant => plant.Crop == crop.Id));
    }

    internal static void RecordHarvest(TinyFarmState state, CropId crop)
    {
        if (!Enabled(state))
        {
            return;
        }
        var ledger = state.Slice!.Exchange ?? new ExchangeLedger([]);
        var page = Entry(state, crop);
        int first = page.First == 0 ? TinyFarmCommerce.Today(state) : page.First;
        state.Slice = state.Slice with
        {
            Exchange = ledger.Update(page with { First = first, Picks = page.Picks + 1 })
        };
    }

    public static void Validate(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        var log = state.Slice?.Exchange;
        if (!Enabled(state))
        {
            if (log is not null)
            {
                throw new InvalidDataException("Unexpected seed exchange.");
            }
            return;
        }

        int opened = state.Slice!.Ferry?.Opened ?? 0;
        int today = TinyFarmCommerce.Today(state);
        bool Sailing(int day) => opened > 0 && day >= opened && day <= today
            && (day - opened) % TinyFarmFerry.Interval == 0;
        bool WithAmaru(int day) => Sailing(day) && TinyFarmFerry.Passenger(opened, day) == RiverVisitor.Zora;
        if (log is not null)
        {
            var seen = new HashSet<CropId>();
            foreach (var page in log.Entries ?? throw new InvalidDataException("Missing almanac pages."))
            {
                if (page is null || !seen.Add(page.Crop) || !definitions.Crops.Any(crop => crop.Id == page.Crop)
                    || page.First < 0 || page.First > today || page.Picks < 0 || (page.First == 0) != (page.Picks == 0)
                    || page.First > 0 && page.First < page.Arrived
                    || !Imported(page.Crop) && (page.Arrived != 0 || page.Replaced != 0)
                    || TinyFarmGold.IsCrop(page.Crop) && page.Arrived <= 0
                    || page.Crop == Potato && !WithAmaru(page.Arrived)
                    || page.Crop == Tomato && (page.Arrived < 1 || page.Arrived > today)
                    || page.Replaced != 0 && (!WithAmaru(page.Replaced) || page.Replaced < page.Arrived))
                {
                    throw new InvalidDataException("Invalid almanac entry.");
                }
            }
        }

        int met = Entry(state, Potato).Arrived;
        int tomato = Entry(state, Tomato).Arrived;
        bool Valid(SeedShipment parcel) => met > 0 && Sailing(parcel.Day) && parcel.Day >= met
            && parcel.Level is >= 1 and <= 10 && TinyFarmTable.Supports(parcel.ReturnCrop)
            && !Imported(parcel.Sent) && definitions.Crops.Any(crop => crop.Id == parcel.Sent);
        if ((tomato > 0) != (log?.Letter is not null) || tomato > 0 && tomato < met + TinyFarmFerry.Interval)
        {
            throw new InvalidDataException("Tomatoes require a reply from Amaru.");
        }
        if (log?.Letter is { } letter)
        {
            // Only the first reply can have sailed before the tomato page was opened.
            bool first = letter.Day < tomato;
            if (!Valid(letter) || !Ready(state, letter)
                || first && (letter.ReturnCrop != Tomato || tomato < letter.Day + TinyFarmFerry.Interval))
            {
                throw new InvalidDataException("Invalid letter from Amaru.");
            }
        }
        if (log?.Pending is { } pending && (!Valid(pending) || pending.Day < tomato
            || pending.Day < (log.Letter?.Day ?? 0) + TinyFarmFerry.Interval
            || pending.ReturnCrop == (log.Letter?.ReturnCrop ?? Potato)))
        {
            throw new InvalidDataException("Invalid outgoing seed exchange.");
        }
        foreach (var crop in definitions.Crops.Where(crop => Imported(crop.Id)))
        {
            if (state.ShopStock.Any(stock => stock.Product == crop.SeedItemId)
                || !Known(state, crop.Id) && (state.SelectedCrop == crop.Id
                    || state.FarmPlots.Any(plot => plot.Plants().Any(plant => plant.Crop == crop.Id))
                    || state.Slice.Fields?.Seeds.Any(line => line.Crop == crop.Id) == true
                    || state.Items.Any(item => item.Specimen?.Crop == crop.Id)
                    || state.InventoryStacks.Any(stack => stack.Product == crop.SeedItemId
                        || stack.Product == crop.HarvestItemId && stack.Product != TinyFarmKitchen.Pepper
                        || stack.Product == TinyFarmGiants.Seed(crop.Id))))
            {
                throw new InvalidDataException("Unregistered planting stock.");
            }
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveSeedExchange(TinyFarmState state, ActorState actor, IntentEnvelope envelope,
        SeedExchangeIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        if (!actor.IsPlayer || !TinyFarmExchange.Enabled(state) || day != intent.Day
            || definitions?.Crops.SingleOrDefault(row => row.Id == intent.Crop) is not CropDefinition crop)
        {
            return Rejected(envelope, IntentReason.ExchangeUnavailable);
        }
        if (intent.Action != ExchangeAction.SaveSeed && !TinyFarmFerry.AtPier(state))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }

        var log = state.Slice!.Exchange ?? new ExchangeLedger([]);
        var page = TinyFarmExchange.Entry(state, crop.Id);
        ProductId? input = null;
        int count;
        switch (intent.Action)
        {
            case ExchangeAction.Trial:
                return ReceiveTrial(state, actor, envelope, crop.Id, day);
            case ExchangeAction.Meet when TinyFarmExchange.Visiting(state)
                && crop.Id == TinyFarmExchange.Potato && page.Arrived == 0:
                count = 3;
                log = log.Update(page with { Arrived = day });
                break;
            case ExchangeAction.Send when TinyFarmFerry.Visitor(state) is not null
                && TinyFarmExchange.Known(state, TinyFarmExchange.Potato)
                && !TinyFarmExchange.Imported(crop.Id) && log.Pending is null:
                input = crop.SeedItemId;
                count = 0;
                var reply = log.Letter?.ReturnCrop == TinyFarmExchange.Tomato
                    ? TinyFarmExchange.Potato : TinyFarmExchange.Tomato;
                var parcel = new SeedShipment(crop.Id, TinyFarmFields.Level(state, crop.Id), day, reply);
                log = log with { Pending = parcel };
                break;
            case ExchangeAction.Collect when log.Pending is { } pending && pending.ReturnCrop == crop.Id
                && TinyFarmExchange.Ready(state, pending):
                count = 2;
                log = log with { Letter = pending, Pending = null };
                if (page.Arrived == 0)
                {
                    log = log.Update(page with { Arrived = day });
                }
                break;
            case ExchangeAction.SaveSeed when page.Arrived > 0:
                input = crop.HarvestItemId;
                count = TinyFarmGold.Seeds(state, crop.Id);
                break;
            case ExchangeAction.Replace when TinyFarmExchange.Visiting(state)
                && page.Replaced != day && TinyFarmExchange.NeedsStock(state, crop):
                count = 1;
                log = log.Update(page with { Replaced = day });
                break;
            default:
                return Rejected(envelope, IntentReason.ExchangeUnavailable);
        }

        if (input is ProductId required && state.ProductCount(actor.Id, required) < 1)
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        var seed = crop.SeedItemId;
        if (count > 0)
        {
            bool fits = input is ProductId fruit
                ? CraftOutputFits(state, actor.Id, [new CookingRecipeInput(fruit, 1)], seed, count)
                : CanAddProduct(state, actor.Id, seed, count);
            if (!fits)
            {
                return Rejected(envelope, IntentReason.InventoryFull);
            }
            SetProductCount(state, actor.Id, seed, state.ProductCount(actor.Id, seed) + count);
            state.Slice = state.Slice with { SelectedCrop = crop.Id };
            state.SelectedHotbarSlot = 1;
        }
        if (input is ProductId used)
        {
            SetProductCount(state, actor.Id, used, state.ProductCount(actor.Id, used) - 1);
        }
        state.Slice = state.Slice with { Exchange = log };
        return Accepted(envelope, new GameEvent(GameEventKind.SeedExchanged, actor.Id,
            Amount: count > 0 ? count : -1, Crop: crop.Id, Product: seed, Day: day));
    }
}
