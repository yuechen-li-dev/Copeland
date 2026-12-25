namespace TinyFarm.Core;

public static partial class TinyFarmNursery
{
    public static void Validate(TinyFarmState state)
    {
        if ((state.Slice?.Nursery is not null || state.CurrentScene == Common)
            && (!Enabled(state) || state.Slice?.Pasture is not { Coop: > 0 }))
        {
            throw new InvalidDataException("Willow Common has no approach.");
        }
        var book = Book(state);
        if (book.Retired is null)
        {
            throw new InvalidDataException("Missing family register.");
        }
        int day = TinyFarmCommerce.Today(state);
        int last = 0;
        var lines = new Dictionary<AnimalHome, Heritage>();
        var moved = new Dictionary<AnimalHome, int>();

        void CheckPair(Pairing pair)
        {
            if (pair is null || !Enum.IsDefined(pair.Home) || !Enum.IsDefined(pair.Mate)
                || pair.Started < last || pair.Started > day || pair.HomeDay < state.Slice!.Pasture!.Coop
                || pair.Started - pair.HomeDay < Maturity(pair.Home))
            {
                throw new InvalidDataException("Invalid nursery dates or pairing.");
            }
        }

        void CheckResident(Resident animal)
        {
            if (animal.Temper != lines.GetValueOrDefault(animal.Home, Founder).Temper
                || moved.TryGetValue(animal.Home, out int date) && date != animal.HomeDay)
            {
                throw new InvalidDataException("Resident does not match the family register.");
            }
        }

        foreach (var row in book.Retired)
        {
            if (row?.Animal is not { } animal || !TinyFarmPasture.ValidName(animal.Name)
                || !TinyFarmPasture.ValidName(row.Young))
            {
                throw new InvalidDataException("Invalid retired animal.");
            }
            CheckPair(row.Pair);
            CheckResident(animal);
            int mornings = row.Moved - animal.HomeDay - Maturity(animal.Home);
            if (row.Pair.Home != animal.Home || row.Pair.HomeDay != animal.HomeDay
                || row.Moved < Due(row.Pair) || row.Moved > day || !animal.Adult || animal.Collect
                || animal.Trust < 0 || animal.Trust > MaxTrust(row.Moved, animal.HomeDay, animal.Temper)
                || row.Pair.Mate != Match.Foster && animal.Trust < Trust
                || animal.Output < 0 || animal.Output > mornings * 3L
                || animal.Milked != 0 && (animal.Home is not (AnimalHome.Cow or AnimalHome.Goat)
                    || animal.Milked > row.Moved || animal.Milked <= animal.HomeDay + Maturity(animal.Home)))
            {
                throw new InvalidDataException("Invalid retirement or incomplete handover.");
            }
            lines[animal.Home] = Child(lines.GetValueOrDefault(animal.Home, Founder), row.Pair.Mate);
            moved[animal.Home] = row.Moved;
            last = row.Moved;
        }

        if (state.Slice?.Barn is { } barn && (barn.Herd is null || barn.Herd.Any(row => row is null))
            || state.Slice?.Wool is { } wool && (wool.Animals is null || wool.Animals.Any(row => row is null)))
        {
            throw new InvalidDataException("Missing livestock in the family register.");
        }
        var residents = Residents(state);
        foreach (var resident in residents)
        {
            CheckResident(resident);
            moved.Remove(resident.Home);
        }
        if (moved.Count > 0)
        {
            throw new InvalidDataException("Missing successor.");
        }
        if (book.Pending is { } pair)
        {
            CheckPair(pair);
            if (!residents.Any(animal => animal.Home == pair.Home && animal.HomeDay == pair.HomeDay
                && animal.Adult && (pair.Mate == Match.Foster || animal.Trust >= Trust)))
            {
                throw new InvalidDataException("Missing nursery parent.");
            }
        }
    }
}
