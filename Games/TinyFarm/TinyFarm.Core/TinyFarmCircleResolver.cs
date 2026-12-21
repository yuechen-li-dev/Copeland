namespace TinyFarm.Core;

public static partial class TinyFarmCircle
{
    public static string? Closed(TinyFarmState state) => TinyFarmCommerce.Closed(state, TradeAction.Soup);

    public static bool Dry(ActorId guest) => Partners.Any(row => row.Guest == guest && row.Dry);

    public static bool HostedToday(TinyFarmState state) =>
        Progress(state).History.FirstOrDefault()?.Day == TinyFarmCommerce.Today(state);

    public static GiftTaste GiftOpinion(TinyFarmState state, ActorId guest, ProductId product)
    {
        var book = Book(state, guest);
        if (book.Gift is { } last && last.Sample.Product == product && last.Day == TinyFarmCommerce.Today(state))
        {
            return last.Reaction;
        }
        if (state.ProductCount(TinyFarmIds.Player, product) == 0)
        {
            var familiar = book.Tried.FirstOrDefault(row => row.Product == product);
            if (familiar is not null)
            {
                return Judge(Partner(guest), familiar.Sample, familiar.Days);
            }
            if (book.Gift?.Sample.Product == product)
            {
                return book.Gift.Reaction;
            }
            return TinyFarmFriendships.Taste(guest, product);
        }
        return Judge(Partner(guest), Sample(state, product), Days(book, product));
    }

    internal static void Update(TinyFarmState state, GuestBook guest)
    {
        var book = Progress(state);
        var guests = book.Guests.Where(row => row.Guest != guest.Guest).Append(guest)
            .OrderBy(row => row.Guest.Value, StringComparer.Ordinal).ToArray();
        state.Slice = state.Slice! with { Circle = book with { Guests = guests, Revision = book.Revision + 1 } };
    }

    internal static GuestBook TrySample(GuestBook guest, Serving sample, int day)
    {
        var item = sample.Product;
        var prior = guest.Tried.FirstOrDefault(row => row.Product == item);
        if (prior?.Last == day)
        {
            return guest;
        }
        var next = new Familiarity(sample, (prior?.Days ?? 0) + 1, day);
        return guest with { Tried = guest.Tried.Where(row => row.Product != item).Append(next).ToArray() };
    }

    internal static void Remember(TinyFarmState state, ActorId id, Serving sample, GiftTaste reaction)
    {
        int day = TinyFarmCommerce.Today(state);
        var guest = Book(state, id);
        if (reaction != GiftTaste.Dislikes)
        {
            guest = TrySample(guest, sample, day);
        }
        Update(state, guest with { Gift = new GiftKeepsake(day, sample, reaction) });
    }

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Circle is not { } circle)
        {
            return;
        }
        int today = TinyFarmCommerce.Today(state);
        if (!Enabled(state) || circle.Revision is < 1 or int.MaxValue || circle.Guests is null
            || circle.History is null || circle.History.Count > Pages || circle.Guests.Count == 0)
        {
            throw new InvalidDataException("Invalid tasting book.");
        }
        var residents = new HashSet<ActorId>();
        foreach (var guest in circle.Guests)
        {
            if (guest is null || !residents.Add(guest.Guest) || !TinyFarmFriendships.IsResident(state, guest.Guest)
                || guest.Tried is null || guest.Visits < 0 || guest.Visits > today
                || guest.Cooked < 0 || guest.Cooked > today || guest.Cooked > 0 && !CanCook(guest)
                || guest.Visits == 0 && guest.Gift is null || guest.Visits > 0 && guest.Tried.Count == 0)
            {
                throw new InvalidDataException("Invalid tasting guest.");
            }
            var items = new HashSet<ProductId>();
            foreach (var taste in guest.Tried)
            {
                if (taste is null || !ValidSample(taste.Sample) || !items.Add(taste.Product)
                    || taste.Days < 1 || taste.Last > today || taste.Days > taste.Last
                    || Dry(guest.Guest) && TinyFarmVault.IsDrink(taste.Product))
                {
                    throw new InvalidDataException("Invalid tasting history.");
                }
            }
            if (guest.Gift is { } gift)
            {
                var bond = TinyFarmFriendships.Get(state, guest.Guest);
                if (gift.Day < 1 || gift.Day > bond.OfferDay || !Enum.IsDefined(gift.Reaction)
                    || !ValidSample(gift.Sample) || !bond.Discoveries.Contains(gift.Sample.Product)
                    || gift.Reaction != GiftTaste.Dislikes && !items.Contains(gift.Sample.Product)
                    || Dry(guest.Guest) && gift.Sample.Lot > 0)
                {
                    throw new InvalidDataException("Invalid gift keepsake.");
                }
            }
        }
        int previous = today + 1;
        foreach (var meal in circle.History)
        {
            if (meal is null || meal.Day < 1 || meal.Day >= previous || !ValidSample(meal.Sample)
                || meal.Left is null || meal.Right is null || meal.Left.Guest == meal.Right.Guest
                || !ValidVerdict(meal.Left, meal) || !ValidVerdict(meal.Right, meal))
            {
                throw new InvalidDataException("Invalid tasting party.");
            }
            previous = meal.Day;
        }
        foreach (var guest in circle.Guests)
        {
            int visits = circle.History.Count(row => row.Left.Guest == guest.Guest || row.Right.Guest == guest.Guest);
            if (visits > guest.Visits || circle.History.Count < Pages && visits != guest.Visits)
            {
                throw new InvalidDataException("Missing tasting visit.");
            }
        }

        bool ValidVerdict(Verdict verdict, Gathering meal) =>
            residents.Contains(verdict.Guest) && Enum.IsDefined(verdict.Taste) && verdict.Gain is >= 0 and <= 2
            && Book(state, verdict.Guest).Tried.Any(row => row.Product == meal.Sample.Product && row.Last >= meal.Day);

        static bool ValidSample(Serving sample) => sample is not null && Sampleable(sample.Product)
            && sample.Profile.Scores().All(score => score is >= 1 and <= 5)
            && sample.Lot >= 0 && (sample.Lot > 0) == TinyFarmVault.IsDrink(sample.Product)
            && (sample.Lot == 0 ? sample.Label is null : ValidLabel(sample.Label));

        static bool ValidLabel(string? label)
        {
            if (label is not { Length: > 0 and <= 40 })
            {
                return false;
            }
            var parts = label.Replace(" on ice", "", StringComparison.Ordinal).Split(" + ");
            return parts.Length <= 2 && parts.All(part => part == "Unmarked"
                || part.StartsWith('Y') && int.TryParse(part.AsSpan(1), out int year) && year > 0
                && part == $"Y{year}");
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private static IntentResult ResolveTasting(TinyFarmState state, ActorState actor, IntentEnvelope envelope, HostTastingIntent intent)
    {
        var book = TinyFarmCircle.Progress(state);
        var vault = TinyFarmVault.Progress(state);
        if (!actor.IsPlayer || !TinyFarmCircle.Enabled(state) || intent.Day != TinyFarmCommerce.Today(state)
            || intent.Revision != book.Revision || intent.VaultRevision != vault.Revision
            || intent.Left == intent.Right || !TinyFarmFriendships.IsResident(state, intent.Left)
            || !TinyFarmFriendships.IsResident(state, intent.Right) || TinyFarmCircle.HostedToday(state)
            || TinyFarmCircle.Closed(state) is not null)
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        var sample = TinyFarmCircle.Tray(state).FirstOrDefault(row => row.Product == intent.Product && row.Lot == intent.Lot);
        if (sample is null)
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        if (sample.Lot > 0 && (TinyFarmCircle.Dry(intent.Left) || TinyFarmCircle.Dry(intent.Right)))
        {
            return Rejected(envelope, IntentReason.UnsuitableGift);
        }
        ConsumeServing(state, actor.Id, sample, vault);
        var gathering = new Gathering(intent.Day, sample, Invite(intent.Left), Invite(intent.Right));
        var history = book.History.Prepend(gathering).Take(TinyFarmCircle.Pages).ToArray();
        state.Slice = state.Slice! with { Circle = TinyFarmCircle.Progress(state) with { History = history } };
        return Accepted(envelope, new GameEvent(GameEventKind.CellarChanged, actor.Id,
            Product: sample.Product, Amount: -1, Day: intent.Day));

        Verdict Invite(ActorId guest)
        {
            var before = TinyFarmCircle.Book(state, guest);
            int days = TinyFarmCircle.Days(before, sample.Product);
            var taste = TinyFarmCircle.Judge(TinyFarmCircle.Partner(guest), sample, days);
            int gain = taste switch
            {
                GiftTaste.Dislikes => 0,
                GiftTaste.Loves => 2,
                _ => 1
            };
            int points = TinyFarmFriendships.Store(state, TinyFarmFriendships.Get(state, guest), gain);
            var updated = TinyFarmCircle.TrySample(before, sample, intent.Day);
            TinyFarmCircle.Update(state, updated with { Visits = before.Visits + 1 });
            return new Verdict(guest, taste, points, days >= 2);
        }
    }

    private static void ConsumeServing(TinyFarmState state, ActorId actor, Serving sample, VaultProgress vault)
    {
        if (sample.Lot > 0)
        {
            var labels = vault.Bottles.ToList();
            int index = labels.FindIndex(row => row.Store == BottleStore.Bag && row.Lot == sample.Lot);
            labels.RemoveAt(index);
            state.Slice = state.Slice! with { Vault = vault with { Bottles = labels, Revision = vault.Revision + 1 } };
        }
        SetProductCount(state, actor, sample.Product, state.ProductCount(actor, sample.Product) - 1, labelsHandled: true);
    }

    private IntentResult ResolveCollaboration(TinyFarmState state, ActorState actor, IntentEnvelope envelope,
        CookTogetherIntent intent)
    {
        var guest = TinyFarmCircle.Book(state, intent.Partner);
        bool home = guest.Cooked > 0 && state.CurrentScene == TinyFarmSceneIds.Residence;
        if (!actor.IsPlayer || !TinyFarmCircle.Enabled(state) || intent.Day != TinyFarmCommerce.Today(state)
            || intent.Revision != TinyFarmCircle.Progress(state).Revision || !TinyFarmCircle.CanCook(guest)
            || !TinyFarmFriendships.IsResident(state, intent.Partner) || !home && TinyFarmCircle.Closed(state) is not null)
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        var partner = TinyFarmCircle.Partner(intent.Partner);
        var product = partner.Dish.Id;
        if (partner.Ingredients.Any(input => state.ProductCount(actor.Id, input.Product) < input.Count))
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        if (!CraftOutputFits(state, actor.Id, partner.Ingredients, product, 1))
        {
            return Rejected(envelope, IntentReason.InventoryFull);
        }
        foreach (var input in partner.Ingredients)
        {
            SetProductCount(state, actor.Id, input.Product, state.ProductCount(actor.Id, input.Product) - input.Count);
        }
        SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + 1);
        if (guest.Cooked == 0)
        {
            TinyFarmFriendships.Store(state, TinyFarmFriendships.Get(state, intent.Partner), 2);
            guest = guest with { Cooked = intent.Day };
        }
        TinyFarmCircle.Update(state, guest);
        return Accepted(envelope, new GameEvent(GameEventKind.RecipeCooked, actor.Id,
            Product: product, Target: intent.Partner, Amount: 1, Day: intent.Day));
    }
}
