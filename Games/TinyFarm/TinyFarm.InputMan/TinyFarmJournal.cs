using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum JournalProgress
{
    Note,
    Needed,
    Packed,
    Done
}

public readonly record struct JournalEntry(string Text, JournalProgress Progress = JournalProgress.Note)
{
    public override string ToString() => Progress switch
    {
        JournalProgress.Needed => "[  ] " + Text,
        JournalProgress.Packed => "[queued] " + Text,
        JournalProgress.Done => "[done] " + Text,
        _ => Text
    };
}

public sealed partial class TinyFarmGame
{
    private string MaraLocation => Definitions.Scenes.Get(State.ActorScene(TinyFarmIds.Mara).Scene).Name;

    private bool InEastLane => TinyFarmLane.Enabled(State)
        && State.CurrentScene == TinyFarmSceneIds.Town && State.ActorScene(TinyFarmIds.Player).Position.X >= 20;

    private string HouseholdLine(LaneHouse house)
    {
        var work = TinyFarmLane.Work(State, house);
        if (work is null)
        {
            return $"{house.Title}   {house.Price}c";
        }
        if (work.Opens > TinyFarmCommerce.Today(State))
        {
            return $"{house.Name} arrives {TinyFarmCalendar.Date(work.Opens)}";
        }
        return $"{house.Name} / {TinyFarmLane.Title(work.Project)}";
    }

    private JournalEntry[] WildJournal(SceneId scene)
    {
        int day = TinyFarmCalendar.FarmDay(State.Minute);
        var weather = WildWeather.At(scene, day);
        string soil = weather.Moisture switch
        {
            0 => "dry",
            1 => "lightly damp",
            2 => "damp",
            _ => "soaked"
        };
        var rows = new List<JournalEntry> { new($"{weather.Temperature} C   /   {soil} ground") };
        bool doublesTomorrow = false;
        bool flushToday = false;
        bool thin = false;
        foreach (var patch in TinyFarmWild.Patches.Where(p => p.Node.Scene == scene))
        {
            var growth = WildGrowth.Observe(State, patch);
            bool wait = growth.DoublesTomorrow(patch, day);
            doublesTomorrow |= wait;
            flushToday |= growth.Stage == WildStage.Flush;
            thin |= growth.Pressure > 0 && growth.Stage == WildStage.Ready;
            string detail = growth.Stage switch
            {
                WildStage.Frozen => "frozen",
                WildStage.Hot => "hot",
                WildStage.Dry => "dry",
                WildStage.Dormant => NextSeason(patch, day),
                WildStage.Resting => $"rest {growth.Pressure - WildGrowth.PickCost + 1}d",
                WildStage.Flush => $"x2  {patch.Item.SellPrice * 2}c",
                _ when wait => "x2 soon",
                _ when growth.Pressure > 0 => "thin",
                _ => $"{patch.Item.SellPrice}c"
            };
            rows.Add(new JournalEntry($"{TinyFarmNaturalist.Name(State, patch.Item)}  /  {detail}",
                growth.Yield > 0 ? JournalProgress.Done : JournalProgress.Needed));
        }
        string tip = "Green dots mark ripe patches.";
        if (doublesTomorrow)
        {
            tip = "x2 soon = double at dawn.";
        }
        else if (flushToday)
        {
            tip = "Twin clumps give two today.";
        }
        else if (thin)
        {
            tip = "Leave thin patches to recover.";
        }
        else if (weather.Temperature < 0)
        {
            tip = "Come back after the thaw.";
        }
        rows.Add(new JournalEntry(tip));
        return rows.ToArray();
    }

    private static string NextSeason(WildPatch patch, int day)
    {
        for (int offset = 1; offset <= 3; offset++)
        {
            var season = TinyFarmCalendar.Date(day + offset * TinyFarmCalendar.SeasonLength).Season;
            if (patch.GrowsIn(season))
            {
                return season.ToString();
            }
        }
        return "dormant";
    }

    private bool RiverGathering => State.CurrentScene == TinyFarmSceneIds.Riverside
        && TinyFarmWild.Enabled(State) && TinyFarmSupper.IsComplete(State);

    public string JournalTitle
    {
        get
        {
            if (State.CurrentScene == TinyFarmProvisioner.Shop && TinyFarmGuild.Enabled(State))
            {
                return "THE SALT & CLEAVER";
            }
            if (State.CurrentScene == TinyFarmNursery.Common)
            {
                return "WILLOW COMMON";
            }
            if (State.CurrentScene == TinyFarmGuild.Yard)
            {
                return "THE SMOKE YARD";
            }
            if (State.CurrentScene == TinyFarmSceneIds.DungeonEntrance && TinyFarmGuild.Enabled(State))
            {
                return "OLD BURROW";
            }
            if (State.CurrentScene == TinyFarmWool.Green)
            {
                return "Spinner's Green";
            }
            if (State.CurrentScene == TinyFarmWoodland.Wood)
            {
                return "WHISPER WOOD";
            }
            if (RiverGathering)
            {
                return "RIVERBANK HERBS";
            }
            if (State.CurrentScene == TinyFarmWild.Glade)
            {
                return "BRAMBLE GLADE";
            }
            if (State.CurrentScene == TinyFarmBarn.Yard)
            {
                return "The Barnyard";
            }
            if (State.CurrentScene == TinyFarmPasture.Meadow)
            {
                return "The Old Pasture";
            }
            if (State.CurrentScene == TinyFarmVine.Room)
            {
                return "THE ORCHARD";
            }
            if (State.CurrentScene == TinyFarmVault.Room)
            {
                return "THE PASSING YEARS";
            }
            if (State.CurrentScene == TinyFarmMaster.Room)
            {
                return "COOL CHAMBER";
            }
            if (State.CurrentScene == TinyFarmBrewing.Room)
            {
                return "GRAIN & HONEY";
            }
            if (State.CurrentScene == TinyFarmCellar.Room)
            {
                return "FARMHOUSE CELLAR";
            }
            if (State.CurrentScene == TinyFarmFerry.Landing)
            {
                return "WILLOW LANDING";
            }
            if (InEastLane)
            {
                return "EAST LANE";
            }
            if (TinyFarmFestival.Playing(State))
            {
                return "FAIR PROGRAMME";
            }
            if (TinyFarmSpring.IsRestored(State))
            {
                return "SPRING RESTORED";
            }
            if (TinyFarmSpring.IsActive(State))
            {
                return "REOPEN THE SPRING";
            }
            return TinyFarmSupper.IsRequested(State) ? "SUPPER WITH MARA" : "THE SLEEPING SPRING";
        }
    }

    public string[] Objectives() => JournalEntries().Select(entry => entry.ToString()).ToArray();

    /// <summary>Project the journal from the saved world. Deposits remain reversible until pickup.</summary>
    public JournalEntry[] JournalEntries()
    {
        if (State.CurrentScene == TinyFarmMaster.Room)
        {
            var master = TinyFarmMaster.Progress(State);
            string culture = master.Line is null ? "No starter" : TinyFarmMaster.Roots[master.Line.Root].Name;
            string ice = master.Bath == 0 ? "Not installed" : "Empty";
            if (master.Cooling is { } cold)
            {
                ice = TinyFarmCommerce.Today(State) >= cold.Due ? "Ready" : TinyFarmCalendar.Date(cold.Due).ToString();
            }
            return
            [
                new JournalEntry($"{culture}   /   {master.Batches} batches"),
                new JournalEntry($"Trade   /   {master.Trade}"),
                new JournalEntry($"Ice bath   /   {ice}"),
                new JournalEntry("TAB   Cellarmaster")
            ];
        }
        if (State.CurrentScene == TinyFarmVault.Room)
        {
            var vault = TinyFarmVault.Progress(State);
            int today = TinyFarmCommerce.Today(State);
            string Age(Vintage? wine) => wine is null ? "Empty" : $"{today - wine.Drawn} dawns";
            return
            [
                new JournalEntry($"Oak   /   {Age(vault.Oak)}"),
                new JournalEntry($"Mulberry   /   {Age(vault.Mulberry)}"),
                new JournalEntry($"Racks   {vault.Count(BottleStore.West)} west   {vault.Count(BottleStore.East)} east"),
                new JournalEntry($"Reserve   /   {vault.Count(BottleStore.Reserve)}")
            ];
        }
        if (State.CurrentScene == TinyFarmProvisioner.Shop && TinyFarmGuild.Enabled(State))
        {
            var guild = TinyFarmGuild.Progress(State);
            bool supplied = guild.Delivered == TinyFarmCommerce.Today(State);
            return
            [
                new JournalEntry("M   Butcher   /   Guild"),
                new JournalEntry("East   Smoke yard"),
                new JournalEntry(supplied ? "Scouts away until dawn" : "Scouts need a roll or pie"),
                new JournalEntry("South   Willowmere")
            ];
        }
        if (State.CurrentScene == TinyFarmNursery.Common)
        {
            var book = TinyFarmNursery.Book(State);
            string due = "Nursery open";
            if (book.Pending is { } pair)
            {
                int arrival = TinyFarmNursery.Due(pair);
                due = arrival <= TinyFarmCommerce.Today(State) ? "Youngster ready" : "Due   " + TinyFarmCalendar.Date(arrival);
            }
            int visitor = VisitingElder >= 0 && VisitingElder < book.Retired.Count ? VisitingElder : book.Retired.Count - 1;
            string name = visitor < 0 ? "No retirees yet" : "Willow   " + book.Retired[visitor].Animal.Name;
            return [new JournalEntry("E   Family register"), new JournalEntry(due),
                new JournalEntry(name), new JournalEntry("South   Old Pasture")];
        }
        if (State.CurrentScene == TinyFarmGuild.Yard
            || State.CurrentScene == TinyFarmSceneIds.DungeonEntrance && TinyFarmGuild.Enabled(State))
        {
            return GuildJournal();
        }
        if (State.CurrentScene is SceneId habitat &&
            (RiverGathering || habitat == TinyFarmWild.Glade || TinyFarmWild.OnFoot(State)))
        {
            return WildJournal(habitat);
        }
        if (State.CurrentScene == TinyFarmWoodland.Wood)
        {
            return HuntJournal();
        }
        if (State.CurrentScene == TinyFarmWool.Green)
        {
            var wool = TinyFarmWool.Progress(State);
            var lines = new List<JournalEntry> { new("E   Wool & Whiskers") };
            foreach (var animal in wool.Animals)
            {
                string text = animal.Ready ? animal.Profile.Chore : $"{animal.Goal}   Feed {animal.Rack.Count}";
                lines.Add(new JournalEntry($"{animal.Name}   {text}"));
            }
            if (wool.Bath is { } bath)
            {
                lines.Add(new JournalEntry(bath.Dyed < TinyFarmCommerce.Today(State) ? "Dye ready" : "Dye soaking"));
            }
            return lines.ToArray();
        }
        if (State.CurrentScene == TinyFarmBarn.Yard)
        {
            var stalls = new List<JournalEntry>();
            if (State.Slice?.Barn is { } barn)
            {
                foreach (var animal in barn.Herd)
                {
                    stalls.Add(new JournalEntry($"{animal.Name}  /  {animal.Goal}"));
                    stalls.Add(new JournalEntry($"Feed {animal.Meals.Count}   Milk {animal.Yield(TinyFarmCommerce.Today(State))}"));
                }
            }
            else
            {
                stalls.Add(new JournalEntry(TinyFarmBarn.Ready(State) ? "18c   Restore barn" : "First raise a laying hen"));
            }
            stalls.Add(new JournalEntry("E   Stall book"));
            return stalls.ToArray();
        }
        if (State.CurrentScene == TinyFarmPasture.Meadow && State.Slice?.Pasture is { } yard)
        {
            if (yard.Coop == 0)
            {
                return [new JournalEntry("E   Repair the roof"), new JournalEntry("1 wood or 6 coins")];
            }
            return
            [
                new JournalEntry($"Flock   {yard.Flock.Count} / 3"),
                new JournalEntry($"Feed   {yard.Feed.Count} / 12"),
                new JournalEntry($"Eggs   {yard.Eggs}"),
                new JournalEntry("E   Visit the coop"),
                new JournalEntry("West   /   Spinner's Green"),
                new JournalEntry("East   /   Barnyard"),
                new JournalEntry("NW   /   Willow Common")
            ];
        }

        if (State.CurrentScene == TinyFarmVine.Room)
        {
            var rows = new List<JournalEntry>();
            int day = TinyFarmCommerce.Today(State);
            for (int i = 0; i < TinyFarmVine.Sites; i++)
            {
                var fruit = (Fruit)i;
                var plant = TinyFarmVine.Progress(State).Get(fruit);
                rows.Add(new JournalEntry($"{fruit}   /   {TinyFarmVine.Stage(fruit, plant, day)}"));
            }
            rows.Add(new JournalEntry("TAB   Fruit book"));
            return rows.ToArray();
        }
        if (State.CurrentScene == TinyFarmBrewing.Room)
        {
            var brewing = TinyFarmBrewing.Progress(State);
            var entries = new List<JournalEntry>();
            for (int i = 0; i < TinyFarmBrewing.Capacity; i++)
            {
                var batch = brewing.Get(i);
                var stage = TinyFarmBrewing.Stage(batch, TinyFarmCommerce.Today(State));
                string name = batch is null ? "Vat" : TinyFarmBrewing.Recipes[(int)batch.Recipe].Drink.Name;
                entries.Add(new JournalEntry($"{i + 1}   {name} / {stage}"));
            }
            entries.Add(new JournalEntry("TAB then B   Vault"));
            return entries.ToArray();
        }
        if (State.CurrentScene == TinyFarmCellar.Room)
        {
            var cellar = TinyFarmCellar.Progress(State);
            var rows = new List<JournalEntry>();
            for (int i = 0; i < TinyFarmCellar.Capacity; i++)
            {
                var batch = cellar.Get(i);
                string label = "Empty";
                if (batch is not null)
                {
                    var recipe = TinyFarmCellar.Recipes[(int)batch.Recipe];
                    var stage = TinyFarmCellar.Stage(batch, TinyFarmCommerce.Today(State));
                    label = $"{recipe.Name}   /   {stage}";
                }
                rows.Add(new JournalEntry($"{i + 1}   {label}"));
            }
            rows.Add(new JournalEntry("TAB   Cellar book"));
            return rows.ToArray();
        }
        if (State.CurrentScene == TinyFarmFerry.Landing)
        {
            var stage = TinyFarmFerry.Stage(State);
            string next = stage switch
            {
                LandingStage.Ruins => "Search the broken pier",
                LandingStage.Crew => "Y   Find the crew",
                LandingStage.Beam => "Bring 1 wood or 6c",
                LandingStage.Framing => "Work until dawn",
                LandingStage.Supper => "Bring 2 turnips and 8c",
                LandingStage.Decking => "Deck ready tomorrow",
                LandingStage.Bell => "Ring twice   09:00-17:00",
                _ => $"Ferry   /   {TinyFarmCalendar.Date(TinyFarmFerry.NextVisit(State))}"
            };
            string route = "West to East Lane";
            if (stage == LandingStage.Open && TinyFarmExchange.Enabled(State))
            {
                route = TinyFarmExchange.Visiting(State) ? "U   Meet Amaru" : "U   Seed exchange";
                if (State.Slice?.Exchange?.Pending is { } parcel && TinyFarmExchange.Ready(State, parcel))
                {
                    route = "U   Parcel at the pier";
                }
            }
            return
            [
                new JournalEntry(next),
                new JournalEntry(TinyFarmFerry.AtPier(State) ? "E   Open ferry log" : "E   At the pier"),
                new JournalEntry(route)
            ];
        }
        if (InEastLane)
        {
            var lane = State.Slice?.Lane;
            string hint = "L   Cottage plans";
            if (TinyFarmLane.Built(State, LaneProject.Glasshouse) && lane!.PacketDay != TinyFarmCommerce.Today(State))
            {
                hint = "L   Seed packet ready";
            }
            return
            [
                new JournalEntry(HouseholdLine(TinyFarmLane.Orchard)),
                new JournalEntry(HouseholdLine(TinyFarmLane.Harbour)),
                new JournalEntry(hint),
                new JournalEntry("East to ferry   /   Y   Log")
            ];
        }
        if (TinyFarmFestival.Playing(State))
        {
            var day = Celebration;
            var programme = new List<JournalEntry>
            {
                TaskEntry(day.Rang, "06:00   Nell's bells"),
                TaskEntry(day.Guest is not null, "12:00   Bram's table"),
                TaskEntry(day.Wish is not null, "18:00   Wish lanterns"),
                new JournalEntry(EnteredToday ? "Ribbon awarded" : "Judging until 22:00")
            };
            if (TinyFarmShow.Enabled(State))
            {
                programme.Add(new JournalEntry("H then X   Show 9-18"));
            }
            return programme.ToArray();
        }
        if (State.Version >= TinyFarmState.EconomySaveVersion && TinyFarmSpring.IsRestored(State)
            && State.CurrentScene == TinyFarmSceneIds.Farm)
        {
            int pickup = TinyFarmMarket.NextPickup(State);
            int next = TinyFarmMarket.NextWeek(pickup);
            ItemDefinition featured = Definitions.Item(TinyFarmMarket.Featured(pickup));
            ItemDefinition upcoming = Definitions.Item(TinyFarmMarket.Featured(next));
            return
            [
                new JournalEntry(State.Slice?.Fields?.Irrigation switch
                {
                    0 => "F  Add a channel for 24c",
                    1 => "F  Add a wheel for 48c",
                    2 => "F  Add a reservoir for 80c",
                    3 => "All beds are spring fed.",
                    _ => "The two fence beds stay wet."
                }),
                new JournalEntry($"09:00  /  {featured.Name} {TinyFarmMarket.Price(featured, pickup)}c each"),
                new JournalEntry($"{TinyFarmCalendar.Date(next)}  /  {upcoming.Name} {TinyFarmMarket.Price(upcoming, next)}c each")
            ];
        }
        if (State.Slice is not TinyFarmSliceState slice || TinyFarmSpring.IsRestored(State))
        {
            return [];
        }
        bool tended = slice.OwnHarvest || State.FarmPlots.Any(plot =>
            plot.Plants().Any(plant => plant.PlantedByPlayer && (plot.WateredToday || plant.GrowthStage > 0)));
        JournalEntry[] garden = [];
        if (!slice.LoopComplete)
        {
            string kitchen = State.Version >= TinyFarmState.CraftingSaveVersion
                ? "Turnip Soup / turnip + water"
                : "Cook turnip broth at home";
            garden =
            [
                TaskEntry(slice.CookedBroth, kitchen),
                TaskEntry(slice.Defeats > 0, "Go east to clear Old Burrow"),
                TaskEntry(slice.ReturnedHome, "Return to the garden"),
                TaskEntry(tended, "Plant / 1 + K, then water / E"),
                TaskEntry(slice.OwnHarvest, "Sleep and harvest your crop"),
            ];
        }

        // Keep unfinished garden work visible without counting it towards another chapter.
        var reminders = garden.Where(entry => entry.Progress == JournalProgress.Needed)
            .Select(entry => new JournalEntry("Garden / " + entry.Text));
        if (TinyFarmSpring.IsActive(State))
        {
            return [.. SpringObjectives(), .. reminders];
        }
        if (TinyFarmSupper.IsRequested(State))
        {
            return
            [
                TaskEntry(TinyFarmSupper.SeedPlanted(State), "Plant a seed / 1 + K"),
                TaskEntry(TinyFarmSupper.HasCookedMushrooms(State), "Saute river mushrooms at home"),
                TaskEntry(TinyFarmSupper.HasMint(State), "Pick wild mint by the river"),
                TaskEntry(TinyFarmSupper.HasClearedBurrow(State), "Clear Old Burrow"),
                TaskEntry(false, Chapter == TinyFarmChapter.Village ? $"Supper for Mara / {MaraLocation}" : "Bring supper to Mara / E"),
                .. reminders,
            ];
        }
        if (TinyFarmSupper.CanRequest(State, Definitions))
        {
            string hint = Chapter == TinyFarmChapter.Village ? $"Talk to Mara / {MaraLocation}" : "Talk to Mara by the garden / E";
            return [.. garden, new JournalEntry(hint)];
        }
        return garden;
    }

    private static JournalEntry TaskEntry(bool done, string text)
    {
        return new JournalEntry(text, done ? JournalProgress.Done : JournalProgress.Needed);
    }

    private JournalEntry[] SpringObjectives()
    {
        var lines = new List<JournalEntry> { new("Ship one of each by 09:00.") };
        foreach (TinyFarmSpringDelivery delivery in TinyFarmSpring.Deliveries)
        {
            JournalProgress progress = JournalProgress.Needed;
            if (State.Facts.Contains(delivery.Fact))
            {
                progress = JournalProgress.Done;
            }
            else if (delivery.IsQueued(State))
            {
                progress = JournalProgress.Packed;
            }
            lines.Add(new JournalEntry(delivery.Name, progress));
        }
        lines.Add(new JournalEntry($"Repair for {TinyFarmSpring.RepairCost} coins to water the two fence beds."));
        lines.Add(new JournalEntry(SpringHint()));
        return lines.ToArray();
    }

    private string SpringHint()
    {
        if (TinyFarmSpring.DeliveredAll(State))
        {
            return State.Actor(TinyFarmIds.Player).Money >= TinyFarmSpring.RepairCost
                ? "Ready! Choose Repair."
                : "Ship extra crops for coins.";
        }
        if (State.FarmPlots.Any(plot => !plot.WateredToday
            && plot.Plants().Any(plant => plant.GrowthStage < Definitions.Crop(plant.Crop).RequiredGrowth)))
        {
            return "Water dry seedlings before bed.";
        }
        if (TinyFarmSpring.Deliveries.All(delivery => State.Facts.Contains(delivery.Fact) || delivery.IsQueued(State)))
        {
            return "Packed! Sleep or wait for pickup.";
        }
        return "Mushrooms regrow each morning.";
    }
}
