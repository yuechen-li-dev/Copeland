namespace TinyFarm.Core;

public static partial class TinyFarmGrand
{
    internal static IEnumerable<WineBottle> Archived(TinyFarmState state)
    {
        if (state.Slice?.Grand is not { } book)
        {
            yield break;
        }
        if (book.Order?.Cargo?.Bottle is { } cargo)
        {
            yield return cargo;
        }
        foreach (var row in book.Album ?? [])
        {
            if (row?.Entry?.Bottle is { } bottle)
            {
                yield return bottle;
            }
        }
    }

    // The graded juice may have been the last one in the bag. Check the
    // recorded taste against both possible grades, never today's stack.
    private static bool MatchesLabel(TinyFarmState state, Serving sample, WineBottle? bottle)
    {
        for (int i = 0; i < TinyFarmVine.Fruits.Count; i++)
        {
            if (TinyFarmVine.Fruits[i].Juice.Id == sample.Product)
            {
                return sample == TinyFarmCircle.JuiceSample(i, false) || sample == TinyFarmCircle.JuiceSample(i, true);
            }
        }
        return sample == TinyFarmCircle.Sample(state, sample.Product, bottle);
    }

    public static void Validate(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        if (state.Slice?.Grand is not { } book)
        {
            return;
        }
        int today = TinyFarmCommerce.Today(state);
        long total = (long)book.Ribbons + book.Delivered + book.Toasts;
        if (!Enabled(state) || book.Album is null || book.Revision is < 1 or int.MaxValue
            || book.Ribbons < 0 || book.Delivered < 0 || book.Toasts < 0 || book.Toasts > today
            || book.Delivered > today / TinyFarmFerry.Interval || book.Ribbons > 2 * (today / TinyFarmCalendar.SeasonLength + 1)
            || total + 2L * book.Delivered > book.Revision || book.Album.Count != Math.Min(Pages, total))
        {
            throw new InvalidDataException("Invalid Grand Vintage register.");
        }
        int lastOrder = today;
        if (book.Order is { } order)
        {
            CheckOrder(order);
            if ((order.Sent == 0) != (order.Cargo is null))
            {
                throw new InvalidDataException("Missing cellar shipment.");
            }
            if (order.Cargo is { } cargo)
            {
                CheckEntry(cargo, order.Sent);
                if (!Matches(order, cargo))
                {
                    throw new InvalidDataException("Wrong cellar shipment.");
                }
            }
            lastOrder = order.Signed;
        }
        int previous = today;
        var seen = new HashSet<(int, GrandPage)>();
        int cups = 0;
        int letters = 0;
        int toasts = 0;
        foreach (var row in book.Album)
        {
            if (row is null || row.Day < 1 || row.Day > previous || !seen.Add((row.Day, row.Page))
                || (row.Page == GrandPage.Letters) != (row.Letter is not null)
                || (row.Page == GrandPage.Toast) != (row.Guest is not null) || row.Guest is null && row.Gain != 0)
            {
                throw new InvalidDataException("Invalid Grand Vintage date or occasion.");
            }
            previous = row.Day;
            CheckEntry(row.Entry, row.Letter?.Sent ?? row.Day);
            switch (row.Page)
            {
                case GrandPage.Garden:
                case GrandPage.Cellar:
                    if (TinyFarmCalendar.Date(row.Day).Day != TinyFarmFair.ShowDay
                        || (row.Page == GrandPage.Cellar) != (row.Entry.Bottle is not null)
                        || row.Coins != Prize(definitions, row.Entry, row.Day))
                    {
                        throw new InvalidDataException("Invalid fair entry.");
                    }
                    cups++;
                    break;
                case GrandPage.Toast when row.Guest is { } guest:
                    bool fair = TinyFarmCalendar.Date(row.Day).Day == TinyFarmFair.ShowDay
                        && TinyFarmFestival.Guests.Any(choice => choice.Friend == guest);
                    bool feast = state.Slice!.Feast is { } supper && supper.Hosted == row.Day && supper.Menu.Friend == guest;
                    if (!fair && !feast || row.Coins != 0 || row.Gain is < 0 or > 3
                        || !TinyFarmFriendships.IsResident(state, guest) || !Mature(row.Entry, row.Day)
                        || row.Entry.Bottle is not null && TinyFarmCircle.Dry(guest))
                    {
                        throw new InvalidDataException("Invalid toast.");
                    }
                    toasts++;
                    break;
                case GrandPage.Letters when row.Letter is { } receipt:
                    CheckOrder(receipt);
                    if (receipt.Cargo is not null || receipt.Sent == 0 || row.Day <= receipt.Sent
                        || row.Day > lastOrder || !Crossing(row.Day) || !Matches(receipt, row.Entry)
                        || row.Coins != Payment(definitions, receipt, row.Entry))
                    {
                        throw new InvalidDataException("Invalid cellar payment.");
                    }
                    lastOrder = receipt.Signed;
                    letters++;
                    break;
                default:
                    throw new InvalidDataException("Unknown Grand Vintage occasion.");
            }
        }
        if (cups > book.Ribbons || letters > book.Delivered || toasts > book.Toasts)
        {
            throw new InvalidDataException("Invalid Grand Vintage totals.");
        }

        bool Crossing(int day) => (day - state.Slice!.Ferry!.Opened) % TinyFarmFerry.Interval == 0;

        void CheckOrder(GrandOrder request)
        {
            if (!TinyFarmHarbour.Unlocked(state) || !Enum.IsDefined(request.Route)
                || request.Signed < TinyFarmExchange.Entry(state, TinyFarmGold.Pepper).Arrived || request.Signed > today
                || request.Bonus < TinyFarmHarbour.OrderBonus(state, request.Signed - 1)
                || request.Bonus > TinyFarmHarbour.OrderBonus(state, request.Signed) || request.Bonus % 3 != 0
                || request.Sent != 0 && (request.Sent < request.Signed || request.Sent > today
                    || !Crossing(request.Sent) || request.Sent > TinyFarmHarbour.Deadline(state, request.Signed)))
            {
                throw new InvalidDataException("Invalid overseas cellar order.");
            }
        }

        void CheckEntry(GrandEntry entry, int day)
        {
            if (entry?.Sample is not { } sample || !TinyFarmCircle.Sampleable(sample.Product)
                || (entry.Bottle is not null) != TinyFarmVault.IsDrink(sample.Product)
                || entry.Bottle is { } bottle && (state.Slice?.Vault is null || bottle.Store != BottleStore.Bag
                    || bottle.First is null || bottle.Product != sample.Product || bottle.Blended > day
                    || (bottle.First.Cold?.Due ?? bottle.First.Sealed) > day)
                || !MatchesLabel(state, sample, entry.Bottle))
            {
                throw new InvalidDataException("Invalid Grand Vintage label.");
            }
        }
    }
}
