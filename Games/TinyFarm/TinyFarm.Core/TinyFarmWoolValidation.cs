namespace TinyFarm.Core;

public static partial class TinyFarmWool
{
    public static void Validate(TinyFarmState state)
    {
        bool hunting = state.CurrentScene == TinyFarmWoodland.Wood && !TinyFarmWild.OnFoot(state);
        if ((state.CurrentScene == Green || hunting) && (!Enabled(state) || state.Slice?.Pasture is not { Coop: > 0 }))
        {
            throw new InvalidDataException("Spinner's Green has no approach.");
        }
        var stacks = state.InventoryStacks.Where(stack => Items.Any(item => item.Id == stack.Product))
            .ToDictionary(stack => (stack.Actor, stack.Product), stack => stack.Count);
        if (state.Slice?.Wool is not { } book)
        {
            if (stacks.Count > 0 || hunting)
            {
                throw new InvalidDataException("Unlabelled fibre.");
            }
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        if (!Enabled(state) || state.Slice.Pasture is not { Coop: > 0 } yard
            || book.Revision is < 1 or int.MaxValue || book.Serial < 0
            || book.Animals is not { Count: >= 1 and <= 5 } || book.Labels is null
            || book.Samples is null || book.Samples.Count > Pages)
        {
            throw new InvalidDataException("Invalid spinner's ledger.");
        }
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var kinds = new HashSet<FibreKind>();
        foreach (var animal in book.Animals)
        {
            if (animal is null || !Enum.IsDefined(animal.Kind) || !kinds.Add(animal.Kind)
                || !TinyFarmPasture.ValidName(animal.Name) || !names.Add(animal.Name)
                || animal.HomeDay < yard.Coop || animal.HomeDay > day
                || animal.Growth < 0 || animal.Growth > Math.Min(day - animal.HomeDay, animal.Profile.Maturity)
                || animal.Tended != 0 && (animal.Tended < animal.HomeDay || animal.Tended > day)
                || animal.Trust < 0 || animal.Trust > TinyFarmNursery.MaxTrust(day, animal.HomeDay, animal.Temper)
                || animal.Rack is null || animal.Rack.Count > RackSize || animal.Rack.Any(feed => !ValidFeed(animal.Kind, feed))
                || animal.Meal is { } meal && !ValidFeed(animal.Kind, meal)
                || animal.Coat < 0 || animal.Coat > animal.Profile.Interval || animal.Coat > 0 && !animal.Adult
                || animal.Ready != animal.Finish.HasValue || animal.Finish is { } feed && !ValidFeed(animal.Kind, feed)
                || animal.Gathered < 0 || animal.Gathered % animal.Profile.Yield != 0
                || animal.Gathered > 0 && !animal.Adult || animal.Gathered > (long)(day - animal.HomeDay) * animal.Profile.Yield
                || !Enum.IsDefined(animal.Goal) || !Enum.IsDefined(animal.From)
                || animal.Since > state.Minute || animal.Since < (animal.HomeDay - 1L) * 1440)
            {
                throw new InvalidDataException("Invalid fibre animal, growth or feed.");
            }
        }
        TinyFarmWoodland.Validate(state, book, day);
        var retired = TinyFarmNursery.Book(state).Retired;
        long past = retired.Where(row => row.Animal.Home >= AnimalHome.Duck).Sum(row => (long)row.Animal.Output);
        if (book.Animals.Sum(animal => (long)animal.Gathered) + past != book.Serial)
        {
            throw new InvalidDataException("Invalid bundle count.");
        }
        var lots = new Dictionary<int, FibreLot>();
        foreach (var label in book.Labels)
        {
            if (label?.Lot is not { } lot || !Valid(lot) || !lots.TryAdd(lot.Number, lot)
                || lot.Dyed >= day || !stacks.TryGetValue((label.Owner, lot.Product), out int count) || count <= 0)
            {
                throw new InvalidDataException("Invalid fibre label or duplicate lot.");
            }
            stacks[(label.Owner, lot.Product)] = count - 1;
        }
        if (stacks.Values.Any(count => count != 0))
        {
            throw new InvalidDataException("Fibre stack and labels disagree.");
        }
        if (book.Bath is { } bath && (!Valid(bath) || bath.Dyed == 0 || !lots.TryAdd(bath.Number, bath)))
        {
            throw new InvalidDataException("Invalid dye bath.");
        }
        int next = book.Bath?.Dyed ?? day;
        foreach (var sample in book.Samples)
        {
            if (sample is null || !Valid(sample) || sample.Dyed <= 0 || sample.Dyed >= next
                || lots.TryGetValue(sample.Number, out var existing) && existing != sample)
            {
                throw new InvalidDataException("Invalid yarn samples.");
            }
            next = sample.Dyed;
        }

        bool Valid(FibreLot lot)
        {
            var previous = retired.FirstOrDefault(row => row.Animal.Home == TinyFarmNursery.Home(lot.Kind)
                && lot.Gathered <= row.Moved);
            if (lot.Number < 1 || lot.Number > book.Serial || book.Find(lot.Kind) is not { } animal
                || !TinyFarmPasture.ValidName(lot.Producer)
                || lot.Gathered <= (previous?.Animal.HomeDay ?? animal.HomeDay) + animal.Profile.Maturity
                || lot.Gathered > day || !ValidFeed(lot.Kind, lot.Feed) || !Enum.IsDefined(lot.Stage))
            {
                return false;
            }
            if (lot.Stage == YarnStage.Raw)
            {
                return lot.Spun == 0 && lot.Dyed == 0 && lot.Plant is null;
            }
            if (lot.Kind == FibreKind.Pig || lot.Spun < lot.Gathered || lot.Spun > day)
            {
                return false;
            }
            if (lot.Stage == YarnStage.Natural)
            {
                return lot.Dyed == 0 && lot.Plant is null;
            }
            return lot.Plant is { } plant && Enum.IsDefined(plant) && Colour(plant) == lot.Stage
                && lot.Dyed >= lot.Spun && lot.Dyed <= day;
        }
    }

    private static bool ValidFeed(FibreKind kind, WoolFeed feed) =>
        Enum.IsDefined(feed) && (kind is not (FibreKind.Duck or FibreKind.Pig) || feed != WoolFeed.Hay);
}
