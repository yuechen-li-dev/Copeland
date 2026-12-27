namespace TinyFarm.Core;

public enum InventoryCategory
{
    All,
    Weapons,
    Tools,
    Seeds,
    Ingredients,
    Food,
    Materials,
    Keepsakes
}

public sealed record TinyFarmInventoryRow(TinyFarmInventoryKey Key, string Name, InventoryCategory Category,
    int Quantity, int Value, string Description, ItemId? Item, ProductId? Product,
    EquipmentSlot? Slot, bool Equipped);

/// <summary>Read-only projection of the existing two inventory containers; no duplicate inventory store.</summary>
public static class TinyFarmInventory
{
    public static IReadOnlyList<TinyFarmInventoryRow> Project(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        return Project(state, definitions, TinyFarmIds.Player);
    }

    public static IReadOnlyList<TinyFarmInventoryRow> Project(TinyFarmState state, TinyFarmDefinitions definitions, ActorId owner)
    {
        var rows = new List<TinyFarmInventoryRow>();
        ActorState actor = state.Actor(owner);
        foreach (ItemId id in actor.Inventory)
        {
            ItemState item = state.Item(id);
            if (item.Specimen is GiantSpecimen specimen)
            {
                int price = TinyFarmGiants.SalePrice(definitions, specimen, TinyFarmMarket.NextPickup(state));
                string label = specimen.Ship ? "Marked for sale" : "Safe in storage";
                string info = $"{TinyFarmGiants.Weight(specimen.Grams)} / Lv{specimen.Level} / {specimen.Care.Wet} wet dawns. {label}. V on farm to change.";
                if (state.Slice?.Fair?.Display == id)
                {
                    info = $"{TinyFarmGiants.Weight(specimen.Grams)} / Lv{specimen.Level} / On display. Press H on the farm to take it down.";
                }
                rows.Add(new TinyFarmInventoryRow(new TinyFarmInventoryKey.Item(id), item.Name,
                    InventoryCategory.Keepsakes, 1, price, info, id, null, null, false));
                continue;
            }
            EquipmentSlot? slot = TinyFarmEquipmentRules.Slot(state, id);
            bool equipped = owner == TinyFarmIds.Player && TinyFarmEquipmentRules.IsEquipped(state, id);
            if (actor.Agent is TinyFarmAgentState agent)
            {
                if (agent.Equipment.Weapon == id)
                {
                    slot = EquipmentSlot.Weapon;
                    equipped = true;
                }
                if (agent.Equipment.Tool == id)
                {
                    slot = EquipmentSlot.Tool;
                    equipped = true;
                }
            }
            InventoryCategory category = InventoryCategory.Keepsakes;
            string description = "A keepsake in your pockets. Nearby conversations handle gifts and delivery.";
            if (slot == EquipmentSlot.Weapon)
            {
                category = InventoryCategory.Weapons;
                description = id == TinyFarmIds.Sword
                    ? "A trusty sword. Equip it to strike with J; each opening-slice hit deals 2 damage."
                    : "An authored weapon. Its combat move is not configured in this opening slice.";
            }
            else if (slot == EquipmentSlot.Tool || id == TinyFarmIds.FishingRod)
            {
                category = InventoryCategory.Tools;
                if (id == TinyFarmIds.Axe)
                {
                    description = "Equip this axe, select tool 3, then K beside a tree to gather firewood.";
                }
                else if (id == TinyFarmIds.FishingRod)
                {
                    description = "A fishing rod. Fishing is outside this opening slice.";
                }
                else
                {
                    description = "An authored tool. Its gameplay use is not configured in this opening slice.";
                }
            }
            if (item.TeachesRecipe is not null)
            {
                description = "Read to learn a cooking recipe. The card is retained.";
            }
            rows.Add(new TinyFarmInventoryRow(new TinyFarmInventoryKey.Item(id), item.Name, category, 1, Math.Max(1, item.Price / 2),
                owner == TinyFarmIds.Player ? description : "Owned by " + actor.Name + ".",
                id, null, slot, equipped));
        }
        foreach (InventoryStack stack in state.InventoryStacks.Where(stack => stack.Actor == owner))
        {
            ItemDefinition definition = definitions.Item(stack.Product);
            InventoryCategory category = ProductCategory(definitions, stack.Product);
            string description = category switch
            {
                InventoryCategory.Seeds => "Plant with tool 1 + K beside an empty plot. E waters it; sleep at home to grow it.",
                InventoryCategory.Ingredients => "Bring this ingredient to the house stove.",
                InventoryCategory.Food when stack.Product.Value == "turnip-broth" => "Warm turnip broth restores 4 health, up to 12. It is consumed only when you need healing.",
                InventoryCategory.Food => "Food from your kitchen. Keep it for a neighbour or a later adventure.",
                InventoryCategory.Materials => "Gathered material. Keep it for future crafting; crafting is not part of this menu yet.",
                _ => "An item in your pockets."
            };
            CropDefinition? crop = definitions.Crops.FirstOrDefault(candidate =>
                candidate.SeedItemId == stack.Product || candidate.HarvestItemId == stack.Product);
            if (crop?.Seasons is CropSeasons seasons && crop.SeedItemId == stack.Product)
            {
                string fast = seasons.Favoured.ToString();
                if (seasons.AlsoFavoured is FarmSeason second)
                {
                    fast += $" and {second}";
                }
                description = $"{crop.GrowthDays} days with water. Faster in {fast}. Slower in {seasons.Slow}.";
            }
            else if (crop?.Seasons is not null && crop.Id != TinyFarmIds.TurnipCrop)
            {
                description = $"Next pickup pays {TinyFarmMarket.NextPrice(state, definition)} coins each. Collect at 09:00.";
            }
            if (definitions.Crops.Any(row => TinyFarmGiants.Seed(row.Id) == stack.Product))
            {
                category = InventoryCategory.Seeds;
                description = "Press V facing an empty bed to sow. One giant occupies all four spots.";
            }
            if (stack.Product == TinyFarmCommerce.Wheat)
            {
                description = "Take a sack to Willow Mill. M starts a batch of two flour for 2c.";
            }
            if (stack.Product == TinyFarmCommerce.Flour)
            {
                description = TinyFarmKitchen.Open(state)
                    ? "Bring flour to Bram for mill pie or cook with potatoes at your stove."
                    : "Bring flour and a turnip to the Copper Kettle. Bram bakes them into a mill pie.";
            }
            if (crop?.HarvestItemId == stack.Product && TinyFarmGold.Crops.FirstOrDefault(row => row.Id == crop.Id) is { } trial)
            {
                description = trial.Advice;
            }
            if (stack.Product == TinyFarmProcessing.Meal)
            {
                description = "Cook with beans and squash at the Copper Kettle. Press M at the tavern.";
            }
            if (stack.Product == TinyFarmProcessing.Oil)
            {
                description = "Pack with two sweet bell peppers in the farmhouse crock. Press M indoors.";
            }
            if (stack.Product == TinyFarmKitchen.Pepper && !TinyFarmExchange.Known(state, TinyFarmGold.Pepper))
            {
                description = "A sweet pepper from Zora. Try it in the pan with golden and purple vegetables.";
            }
            if (TinyFarmHarbour.Partners.FirstOrDefault(person => person.Import == stack.Product) is { } partner)
            {
                description = partner.Use;
            }
            if (TinyFarmGlass.Plants.Any(row => row.Raw == stack.Product))
            {
                description = "A harvest from the Glass Gardens. Press O at home to start a batch on the curing tray.";
            }
            if (TinyFarmGlass.Cures.Any(row => row.Output == stack.Product))
            {
                description = "Ready for confectionery. Press O at home to open Lale's recipes.";
            }
            if (stack.Product == TinyFarmKitchen.Sauce)
            {
                description = "A jar for the oven or hearth. Use it in a bake or a pot of stew.";
            }
            if (definition.Food is TinyFarmFoodEffect food)
            {
                description = $"Restores {food.HealthRestore} HP and {food.SpiritRestore} SP. Consumed only when either is needed.";
            }
            if (TinyFarmBrewing.Enabled(state))
            {
                var brew = TinyFarmBrewing.Recipes.FirstOrDefault(recipe => recipe.Drink.Id == stack.Product);
                if (brew?.Order is not null)
                {
                    string buyer = brew.Order == TradeAction.MillBrew ? "Ada at Willow Mill" : "Bram at the Copper Kettle";
                    description = $"Ship for {brew.Drink.SellPrice}c or deliver to {buyer} for {brew.Price}c. One order a day per counter.";
                }
                else if (brew is not null)
                {
                    description = "Ship the bottle or lay down vinegar at the brewhouse press. TAB then P.";
                }
                else if (stack.Product == TinyFarmVine.Vinegar)
                {
                    description = "Add an apple for Orchard Slaw at the farmhouse stove.";
                }
                else if (stack.Product == TinyFarmCommerce.Wheat)
                {
                    description = "Mill for flour, or brew wheat ale through the cellar's wheat door. TAB then V for brews.";
                }
                else if (stack.Product == TinyFarmHarbour.Honey)
                {
                    description = "Bake honey cake at the tavern or brew blossom mead in the cellar.";
                }
            }
            if (stack.Choice > 0 || stack.Prime > 0)
            {
                int standard = stack.Count - stack.Choice - stack.Prime;
                description = $"Standard {standard}   Choice {stack.Choice}   Prime {stack.Prime}. The cellar takes the best first unless you save it.";
            }
            if (TinyFarmVine.Enabled(state))
            {
                var fruit = TinyFarmVine.Fruits.FirstOrDefault(row => row.Raw.Id == stack.Product || row.Juice.Id == stack.Product);
                if (fruit is not null)
                {
                    string grade = stack.Choice > 0 ? $"Choice x{stack.Choice}. " : "";
                    if (stack.Product == fruit.Juice.Id)
                    {
                        string drink = TinyFarmBrewing.Recipes[(int)fruit.Brew].Drink.Name;
                        description = grade + $"Gift or ship this jug, or brew {drink}. Vats use the best juice first.";
                    }
                    else if (fruit.Brew == Brew.Pineapple)
                    {
                        description = "Dry into rings under glass or take it fresh to the brewhouse press for pineapple juice.";
                    }
                    else
                    {
                        description = grade + "Gift or ship this fruit, or press it in the brewhouse. Best fruit goes first.";
                    }
                }
            }
            int value = TinyFarmMarket.NextPrice(state, definition);
            if (stack.Product == TinyFarmGuild.Sample)
            {
                description = "Sealed dungeon sample. Have Hilda identify it at the Guild counter before use.";
            }
            else if (stack.Product == TinyFarmGuild.Pheasant)
            {
                description = "Take to Hilda's Guild counter for 10c or a free fillet.";
            }
            else if (stack.Product == TinyFarmGuild.Cut)
            {
                description = "Smoke over alder for one night. Enter the yard under Hilda's green banner.";
            }
            else if (stack.Product == TinyFarmGuild.Jelly)
            {
                description = "Hilda pays 12c for the sealed jar. Smoke with pork over oak for two nights.";
            }
            if (TinyFarmWild.Enabled(state) && TinyFarmWild.Patches.FirstOrDefault(p => p.Item.Id == stack.Product) is { } patch)
            {
                string place = definitions.Scenes.Get(patch.Node.Scene).Name;
                string recipient = state.Actor(patch.Favourite).Name;
                string wildSeasons = patch.Seasons == WildSeason.All ? "All seasons" : patch.Seasons.ToString();
                string grades = $"Standard {stack.Count - stack.Choice - stack.Prime}   Choice {stack.Choice}   Prime {stack.Prime}";
                description = $"{place}   /   {wildSeasons}. {recipient} likes this gift. {grades}.";
                if (TinyFarmNaturalist.Unknown(state, stack.Product))
                {
                    category = InventoryCategory.Ingredients;
                    description = $"Unidentified. Study the sketch with Rowan in Bramble Glade before eating or gifting. {grades}.";
                }
                else if (definition.Food is { } snack)
                {
                    description += $" Restores {snack.HealthRestore} HP and {snack.SpiritRestore} SP.";
                }
            }
            int hits = TinyFarmGuild.Protection(stack.Product);
            if (hits > 0)
            {
                string blocks = hits == 1 ? "one hit" : "two hits";
                description = $"Restores {definition.Food!.HealthRestore} HP and {definition.Food.SpiritRestore} SP. Blocks {blocks}. No stacking.";
            }
            if (state.Slice?.Wool is { } wool && wool.Labels.FirstOrDefault(label =>
                label.Owner == owner && label.Lot.Product == stack.Product)?.Lot is { } fibre)
            {
                string grade = fibre.Soft ? "Soft   +3c" : "Standard";
                description = $"{fibre.Producer}   /   {TinyFarmDairy.Stamp(fibre.Gathered)}   {fibre.Feed}   {grade}.";
            }
            if (state.Slice?.Dairy is { } dairy && TinyFarmDairy.Tracks(stack.Product))
            {
                var labels = TinyFarmDairy.Stack(dairy, owner, stack.Product).ToArray();
                if (labels.Length > 0)
                {
                    var nextLabel = labels[0];
                    var origin = nextLabel.Milk ?? nextLabel.Note?.Batch.Source;
                    string source = origin is null ? "Plain milk" : $"{origin.Name}   {TinyFarmDairy.Stamp(origin.Produced)}";
                    string detail = nextLabel.Note is { } note
                        ? $"{note.Batch.Culture}   {note.Batch.Age(note.Finished)} days aged   +{note.Bonus}c"
                        : "TAB then Y to choose a milking.";
                    description = $"{stack.Count - labels.Length} plain first.   {source}   {detail}";
                }
            }
            if (state.Slice?.Vault is { } vault && TinyFarmVault.IsDrink(stack.Product)
                && TinyFarmVault.Stack(vault, owner, stack.Product).FirstOrDefault() is { } next)
            {
                value = next.Price;
                string label = $"{next.Name}   Lot {next.Lot}   {next.First.Year}   {value}c.";
                description = label + " Lowest price first. Store special bottles in the vault beyond the vats.";
            }
            rows.Add(new TinyFarmInventoryRow(new TinyFarmInventoryKey.Product(stack.Product),
                TinyFarmNaturalist.Name(state, definition), category,
                stack.Count, value, description, null, stack.Product, null, false));
        }
        return rows;
    }

    private static InventoryCategory ProductCategory(TinyFarmDefinitions definitions, ProductId product)
    {
        if (definitions.Crops.Any(crop => crop.SeedItemId == product))
        {
            return InventoryCategory.Seeds;
        }
        if (product == TinyFarmIds.Wood)
        {
            return InventoryCategory.Materials;
        }
        if (product == TinyFarmKitchen.Sauce)
        {
            return InventoryCategory.Ingredients;
        }
        if (definitions.Item(product).Food is not null || definitions.CookingRecipes.Any(recipe => recipe.OutputProduct == product))
        {
            return InventoryCategory.Food;
        }
        return InventoryCategory.Ingredients;
    }
}
