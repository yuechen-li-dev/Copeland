using static TinyFarm.Core.TinyFarmNursery;

namespace TinyFarm.Core;

// Names on old labels are historical. Use the occupied pen and arrival
// together to follow an animal through renames and retirement.
public sealed record ShowAnimal(AnimalHome Home, int HomeDay, string Name, int SourceDay);

public static class TinyFarmShow
{
    public const string Prefix = "tinyfarm-livestock-show-l10;";
    public const string Id = "livestock";
    public const string Ring = "animal";
    public const string Produce = "produce";
    public const string Artisan = "artisan";
    public static readonly VillageContest Programme = new(
        new VillageEvent(Id, "Willowmere Livestock Show", TinyFarmEvents.Harvest.Venue,
            TinyFarmEvents.Harvest.SeasonDay, 9 * 60, TinyFarmFestival.Dusk),
        [
            new(Ring, "Animals", TinyFarmProvisioner.Hilda,
                "Feed an adult, then tend it today. I judge trust and care. Every breed can win.",
                "Trust", "Care", "Work", 10, 15, Animals, Valid, RingRemarks, new SceneAnchorId("hilda.fair")),
            new(Produce, "Produce", TinyFarmFestival.Bram,
                "Leave an egg in the nest or bring labelled milk or raw fibre. Freshness and quality count.",
                "Farm", "Fresh", "Grade", 11, 15, (state, defs) => Goods(state, defs, false), Valid, ProduceRemarks),
            new(Artisan, "Artisan goods", TinyFarmFestival.Ada,
                "Bring labelled yarn or dairy from your animals. Try dye, mature cultures or aged cheese.",
                "Craft", "Finish", "Grade", 11, 15, (state, defs) => Goods(state, defs, true), Valid, ArtisanRemarks)
        ]);

    private static string RingRemarks(FestivalAward award)
    {
        string name = award.Entry.Title;
        if (award.Ribbon == FairRibbon.Gold)
        {
            return $"{name} picked your voice out of that whole crowd. You earn that kind of trust one morning at a time.";
        }
        return award.Entry.Score.Second == 0
            ? $"Give {name} a little attention before the walk over. It makes all the difference in the ring."
            : $"I like the way {name} follows you. Keep visiting every day and come back next season.";
    }

    private static string ProduceRemarks(FestivalAward award)
    {
        if (award.Entry.Score.Second < 6)
        {
            return "Good hands behind this one. Next time, put aside a fresh sample the morning of the fair.";
        }
        return award.Ribbon == FairRibbon.Gold
            ? "Straight from the farm. Pass me the little gold pin, will you? I want everyone to see who raised this."
            : "Beautifully fresh. Try a balanced ration before the next fair for a finer grade.";
    }

    private static string ArtisanRemarks(FestivalAward award)
    {
        if (award.Entry.Image.StartsWith("yarn-", StringComparison.Ordinal))
        {
            return award.Entry.Score.Second == 6
                ? "Hold it up to the window. See how the light catches every strand? I could weave a whole summer out of this."
                : "A lovely natural thread. A dip in the dye bath would bring out another side of it.";
        }
        return award.Ribbon == FairRibbon.Gold
            ? "A finish like that takes patience. I've put the batch number beside your name in the book."
            : "Keep a spoonful of starter for the next batch. A little more time in the press room works wonders.";
    }

    public static bool Enabled(TinyFarmState state) => state.Slice?.Fair is not null
        && (TinyFarmWild.Enabled(state) || state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true);

    public static Retirement? Retired(TinyFarmState state, ShowAnimal animal) =>
        Book(state).Retired.FirstOrDefault(row => row.Animal.Home == animal.Home && row.Animal.HomeDay == animal.HomeDay);

    public static IEnumerable<FestivalAward> Wins(TinyFarmState state) =>
        TinyFarmContests.Album(state).Where(row => row.Event == Id && row.Ribbon == FairRibbon.Gold);

    public static int Titles(TinyFarmState state, Resident resident) => Wins(state).Count(row =>
        row.Class == Ring && row.Entry.Producer is { } source && source.Home == resident.Home && source.HomeDay == resident.HomeDay);

    private static bool Tended(TinyFarmState state, AnimalHome home, int day)
    {
        if (Hen(home))
        {
            return state.Slice!.Pasture!.Flock[(int)home].Tended == day;
        }
        if (home is AnimalHome.Cow or AnimalHome.Goat)
        {
            return state.Slice!.Barn!.Herd.Single(row => Home(row.Kind) == home).Brushed == day;
        }
        return state.Slice!.Wool!.Animals.Single(row => Home(row.Kind) == home).Tended == day;
    }

    private static IEnumerable<ContestOffer> Animals(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        int day = TinyFarmCommerce.Today(state);
        foreach (var animal in Residents(state))
        {
            if (!animal.Adult || !animal.Fed)
            {
                continue;
            }
            var origin = new ShowAnimal(animal.Home, animal.HomeDay, animal.Name, day);
            var score = new ScoreCard(animal.Trust, Tended(state, animal.Home, day) ? 6 : 0, animal.Output > 0 ? 4 : 0);
            var line = Line(state, animal.Home);
            string care = line.Generation == 1 ? "Raised by you" : $"Bred by you   G{line.Generation}";
            yield return new ContestOffer(new FestivalExhibit($"pen-{animal.Home}", animal.Name,
                $"{Species(animal.Home)}   /   {care}", "resident", 0, score, origin));
        }
    }

    private static ShowAnimal Source(TinyFarmState state, AnimalHome home, string name, int produced)
    {
        var elder = Book(state).Retired.FirstOrDefault(row => row.Animal.Home == home && produced <= row.Moved);
        var animal = elder?.Animal ?? Residents(state).Single(row => row.Home == home);
        return new ShowAnimal(home, animal.HomeDay, name, produced);
    }

    private static int Fresh(int age) => age switch { <= 1 => 6, <= 4 => 4, _ => 2 };

    private static IEnumerable<ContestOffer> Goods(TinyFarmState state, TinyFarmDefinitions definitions, bool artisan)
    {
        int day = TinyFarmCommerce.Today(state);
        if (!artisan && state.Slice?.Pasture is { } yard)
        {
            for (int i = 0; i < yard.Flock.Count; i++)
            {
                var bird = yard.Flock[i];
                if (bird.Eggs == 0)
                {
                    continue;
                }
                var home = (AnimalHome)i;
                var origin = new ShowAnimal(home, bird.HomeDay, bird.Name, day);
                int fresh = bird.Morning is HenMorning.Laid or HenMorning.Double ? 6 : 2;
                var score = new ScoreCard(4, fresh, Math.Min(8, bird.Trust));
                var egg = new FestivalExhibit($"nest-{home}", "Nest egg", $"Nest of {bird.Name}", "show-eggs",
                    definitions.Item(TinyFarmPasture.Egg).SellPrice, score, origin);
                yield return new ContestOffer(egg, world =>
                {
                    var birds = yard.Flock.ToArray();
                    birds[(int)home] = bird with { Eggs = bird.Eggs - 1 };
                    world.Slice = world.Slice! with
                    {
                        Pasture = yard with { Birds = birds, Revision = yard.Revision + 1 }
                    };
                });
            }
        }

        var wool = TinyFarmWool.Progress(state);
        foreach (var label in wool.Labels)
        {
            var lot = label.Lot;
            if (label.Owner != TinyFarmIds.Player || (lot.Stage != YarnStage.Raw) != artisan)
            {
                continue;
            }
            var origin = Source(state, Home(lot.Kind), lot.Producer, lot.Gathered);
            int grade = lot.Soft ? 8 : 4;
            var score = artisan
                ? new ScoreCard(5, lot.Dyed > 0 ? 6 : 2, grade)
                : new ScoreCard(4, Fresh(day - lot.Gathered), grade);
            string image = artisan ? "yarn-" + lot.Stage : "raw-" + lot.Kind;
            string quality = lot.Soft ? "Soft" : "Standard";
            var entry = new FestivalExhibit("fibre-" + lot.Number, definitions.Item(lot.Product).Name,
                $"{quality}   /   Bundle #{lot.Number}", image, lot.Price, score, origin);
            yield return new ContestOffer(entry, world =>
            {
                var labels = wool.Labels.ToList();
                labels.Remove(label);
                world.Slice = world.Slice! with { Wool = wool with { Labels = labels, Revision = wool.Revision + 1 } };
                TinyFarmResolver.DonateLabelledUnit(world, lot.Product);
            });
        }

        var dairy = TinyFarmDairy.Progress(state);
        foreach (var label in dairy.Labels.Distinct())
        {
            if (label.Owner != TinyFarmIds.Player || (label.Note is not null) != artisan
                || (label.Milk ?? label.Note?.Batch.Source) is not { } milk)
            {
                continue;
            }
            var origin = Source(state, Home(milk.Kind), milk.Name, milk.Produced);
            int grade = milk.Rich || milk.Kind == DairyKind.Goat ? 7 : 5;
            var score = new ScoreCard(4, Fresh(day - milk.Produced), grade);
            string image = "milk-bottle";
            string key = $"milk-{milk.Kind}-{milk.Produced}";
            string detail = $"{milk.Kind}   /   {milk.Diet}";
            if (label.Note is { } note)
            {
                var batch = note.Batch;
                int age = batch.Age(note.Finished);
                int finish = Math.Min(7, batch.Generation + 1 + Math.Min(4, age / 7));
                score = new ScoreCard(6, finish, grade);
                image = "milk-" + batch.Recipe;
                if (batch.Pressed > 0)
                {
                    image = age >= 28 ? "milk-aged" : "milk-wheel";
                }
                key = $"dairy-{batch.Number}";
                detail = $"{batch.Culture} G{batch.Generation}   /   Batch #{batch.Number}";
            }
            int value = definitions.Item(label.Product).SellPrice + (label.Note?.Bonus ?? 0);
            var entry = new FestivalExhibit(key, definitions.Item(label.Product).Name, detail, image, value, score, origin);
            yield return new ContestOffer(entry, world =>
            {
                var labels = dairy.Labels.ToList();
                labels.Remove(label);
                world.Slice = world.Slice! with { Dairy = dairy with { Labels = labels, Revision = dairy.Revision + 1 } };
                TinyFarmResolver.DonateLabelledUnit(world, label.Product);
            });
        }
    }

    private static bool Valid(TinyFarmState state, TinyFarmDefinitions definitions, FestivalAward award)
    {
        var entry = award.Entry;
        if (entry.Producer is not { } source || !Enum.IsDefined(source.Home) || !TinyFarmPasture.ValidName(source.Name)
            || source.SourceDay > award.Day || source.SourceDay - source.HomeDay < Maturity(source.Home)
            || string.IsNullOrEmpty(entry.Key) || string.IsNullOrEmpty(entry.Image) || string.IsNullOrEmpty(entry.Detail))
        {
            return false;
        }
        var elder = Retired(state, source);
        var resident = elder?.Animal ?? Residents(state).FirstOrDefault(row => row.Home == source.Home);
        if (resident is null || resident.HomeDay != source.HomeDay || elder?.Moved < source.SourceDay)
        {
            return false;
        }
        var score = entry.Score;
        if (award.Class == Ring)
        {
            return entry.Image == "resident" && entry.Value == 0 && entry.Title == source.Name
                && (score.Third == 0 || resident.Output > 0)
                && source.SourceDay == award.Day && score.First <= resident.Trust
                && score.Second is 0 or 6 && score.Third is 0 or 4 && entry.Key == $"pen-{source.Home}";
        }
        if (entry.Image == "show-eggs")
        {
            return award.Class == Produce && Hen(source.Home) && source.SourceDay == award.Day
                && entry.Key == $"nest-{source.Home}" && entry.Title == "Nest egg" && score.Third <= resident.Trust
                && entry.Value == definitions.Item(TinyFarmPasture.Egg).SellPrice && score.First == 4
                && score.Second is 2 or 6 && score.Third <= 8;
        }
        if (source.Home >= AnimalHome.Duck)
        {
            var kind = (FibreKind)(source.Home - AnimalHome.Duck);
            var stage = entry.Image switch
            {
                "yarn-Natural" => YarnStage.Natural,
                "yarn-Leaf" => YarnStage.Leaf,
                "yarn-Rose" => YarnStage.Rose,
                _ => YarnStage.Raw
            };
            if (kind == FibreKind.Pig && stage != YarnStage.Raw)
            {
                return false;
            }
            var product = TinyFarmWool.Item(kind, stage);
            if (product.Name != entry.Title || score.Third is not (4 or 8)
                || entry.Value != product.SellPrice + (score.Third == 8 ? 3 : 0))
            {
                return false;
            }
            if (award.Class == Produce)
            {
                return entry.Image == "raw-" + kind && score.First == 4 && score.Second == Fresh(award.Day - source.SourceDay);
            }
            return stage != YarnStage.Raw
                && score.First == 5 && score.Second == (entry.Image == "yarn-Natural" ? 2 : 6);
        }
        if (source.Home is not (AnimalHome.Cow or AnimalHome.Goat) || score.Third is not (5 or 7)
            || source.SourceDay > resident.Milked || source.Home == AnimalHome.Goat && score.Third != 7)
        {
            return false;
        }
        if (award.Class == Produce)
        {
            var milk = definitions.Item(TinyFarmBarn.Milk);
            return entry.Image == "milk-bottle" && entry.Title == milk.Name && entry.Value == milk.SellPrice
                && score.First == 4 && score.Second == Fresh(award.Day - source.SourceDay);
        }
        ItemDefinition? dish = entry.Image switch
        {
            "milk-Yogurt" => TinyFarmDairy.Yogurt,
            "milk-Butter" => definitions.Item(new ProductId("butter")),
            "milk-Curd" => definitions.Item(new ProductId("cheese")),
            "milk-wheel" => TinyFarmDairy.Young,
            "milk-aged" when entry.Title == TinyFarmDairy.Reserve.Name => TinyFarmDairy.Reserve,
            "milk-aged" => TinyFarmDairy.Aged,
            _ => null
        };
        int bonus = source.Home == AnimalHome.Cow && score.Third == 7 ? 2 : 0;
        return dish is not null && entry.Title == dish.Name && entry.Value == dish.SellPrice + bonus
            && score.First == 6 && score.Second is >= 2 and <= 7;
    }
}

public sealed partial class TinyFarmResolver
{
    internal static void DonateLabelledUnit(TinyFarmState state, ProductId product)
    {
        var player = TinyFarmIds.Player;
        SetProductCount(state, player, product, state.ProductCount(player, product) - 1, labelsHandled: true);
    }
}
