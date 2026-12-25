namespace TinyFarm.Core;

public enum BreakfastFamily { Omelettes, Stews, Custards, Pastries }

// A plate has one alternative per slot. An empty slot is an optional finish
// left off a plain custard. Within a family the slots have disjoint products.
public sealed record BreakfastPlate(string Id, string Name, int Coins, int Hp, int Sp,
    int Difficulty, string Tip, CookingRecipeInput[][] Slots)
{
    public CookingRecipeId Recipe => new(Id);
    public ProductId Product => new(Id);

    public bool Matches(IReadOnlyList<CookingRecipeInput> inputs)
    {
        if (inputs.Count != Slots.Count(slot => slot.Length > 0))
        {
            return false;
        }
        foreach (var slot in Slots)
        {
            if (slot.Length > 0 && !slot.Any(inputs.Contains))
            {
                return false;
            }
        }
        return true;
    }

    public CookingRecipeDefinition Definition()
    {
        var example = Slots.Where(slot => slot.Length > 0).Select(slot => slot[0]).ToArray();
        return new CookingRecipeDefinition(Recipe, CookingStationKind.Cooking, example, Product, 1,
            new TinyFarmCraftingRules(Difficulty, 3, 20 + 5 * Difficulty, [], []));
    }
}

public sealed record BreakfastPage(BreakfastFamily Family, string[] Categories, BreakfastPlate[] Plates)
{
    public CookingRecipeInput?[] Choices(TinyFarmState state, int slot)
    {
        var choices = new List<CookingRecipeInput?>();
        foreach (var plate in Plates)
        {
            var options = plate.Slots[slot];
            if (options.Length == 0 && !choices.Contains(null))
            {
                choices.Add(null);
            }
            foreach (var option in options)
            {
                if (!choices.Contains(option) && TinyFarmBreakfast.Available(state, option.Product))
                {
                    choices.Add(option);
                }
            }
        }
        return choices.ToArray();
    }
}

public static class TinyFarmBreakfast
{
    public const string Prefix = "tinyfarm-breakfast-l2;";

    public static bool Enabled(TinyFarmState state) => TinyFarmPasture.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static CookingRecipeInput[] OneOf(params string[] products) =>
        products.Select(id => new CookingRecipeInput(new ProductId(id), 1)).ToArray();

    private static readonly CookingRecipeInput[] Egg = OneOf("egg");
    private static readonly CookingRecipeInput[] DoubleEgg = [new(new("egg"), 2)];
    private static readonly CookingRecipeInput[] Splash = OneOf("water", "milk", "cream");
    private static readonly CookingRecipeInput[] Greens = OneOf("turnip", "spinach", "cabbage", "tomato", "bell-pepper");
    private static readonly CookingRecipeInput[] Smoked = OneOf("sausage", "bacon", "ham");
    private static readonly CookingRecipeInput[] Vegetables = OneOf("turnip", "carrot", "radish", "potato", "squash", "sweet-potato");
    private static readonly CookingRecipeInput[] Cuts = OneOf("beef", "pork", "chicken", "lamb", "sausage");
    private static readonly CookingRecipeInput[] Dairy = OneOf("milk", "cream");
    private static readonly CookingRecipeInput[] Fruit = OneOf("apple", "pear", "grapes", "pineapple");
    private static readonly CookingRecipeInput[] Flour = OneOf("stoneground-flour");
    private static readonly CookingRecipeInput[] Fat = OneOf("butter", "cream");

    // Page and plate order follow the rows and columns of breakfast.png.
    public static readonly BreakfastPage[] Pages =
    [
        new(BreakfastFamily.Omelettes, ["Eggs", "Splash", "Filling"],
        [
            new("garden-omelette", "Garden Omelette", 12, 6, 14, 0,
                "Fold the greens in just before the eggs set. A splash of water works fine.", [Egg, Splash, Greens]),
            new("smokehouse-omelette", "Smokehouse Omelette", 19, 10, 19, 0,
                "Brown the smoked filling first. Hilda saves the crisp ends for this one.", [Egg, Splash, Smoked]),
            new("cloud-omelette", "Cloud Omelette", 16, 8, 22, 1,
                "Beat a second egg into a cloud. Sweet greens or smoked links both work.", [DoubleEgg, Splash, [.. Greens, .. Smoked]])
        ]),
        new(BreakfastFamily.Stews, ["Protein", "Vegetable", "Broth"],
        [
            new("field-stew", "Field Stew", 14, 7, 15, 0,
                "Let the beans split against the pot to thicken the broth.", [OneOf("soybean", "beans"), Vegetables, Splash]),
            new("drover-stew", "Drover's Stew", 20, 12, 18, 1,
                "Scrape the browned bits into the water. That's the best part of the pot.", [Cuts, Vegetables, OneOf("water")]),
            new("white-stew", "White Stew", 25, 12, 24, 1,
                "Turn down the fire before adding the dairy. Bram serves this on wet days.", [Cuts, Vegetables, Dairy])
        ]),
        new(BreakfastFamily.Custards, ["Egg", "Dairy", "Finish"],
        [
            new("baked-custard", "Baked Custard", 10, 4, 13, 0,
                "Bake until the middle still trembles. Leave the top bare for a golden skin.", [Egg, Dairy, []]),
            new("orchard-custard", "Orchard Custard", 18, 7, 19, 0,
                "Cool the custard before you pile on the fruit. Keep the juice for the last spoonful.", [Egg, Dairy, Fruit]),
            new("amber-flan", "Amber Flan", 21, 8, 23, 1,
                "Perfume the syrup with blossom honey or one of your cured vanilla pods.", [Egg, Dairy, OneOf("blossom-honey", "cured-vanilla")])
        ]),
        new(BreakfastFamily.Pastries, ["Flour", "Pastry fat", "Filling"],
        [
            new("fruit-turnover", "Fruit Turnover", 20, 6, 18, 0,
                "Cut a little window in the pastry so the fruit can bubble through.", [Flour, Fat, Fruit]),
            new("hand-pie", "Drover's Hand Pie", 27, 12, 22, 1,
                "Crimp the seam twice. A good pie survives the whole road to the pass.", [Flour, Fat, [.. Cuts, .. OneOf("ham", "bacon")]]),
            new("cheese-wheels", "Cheese Wheels", 25, 9, 24, 1,
                "Roll up the pastry and slice it thin. Ada likes to count the turns.", [Flour, Fat, OneOf("cheese")])
        ])
    ];

    public static readonly BreakfastPlate[] Plates = Pages.SelectMany(page => page.Plates).ToArray();
    private static readonly Dictionary<CookingRecipeId, BreakfastPlate> ByRecipe =
        Plates.ToDictionary(plate => plate.Recipe);

    public static BreakfastPlate? Find(CookingRecipeId id) => ByRecipe.GetValueOrDefault(id);

    public static bool Available(TinyFarmState state, ProductId product)
    {
        if (product == TinyFarmKitchen.Pepper && TinyFarmKitchen.PepperAvailable(state))
        {
            return true;
        }
        if (product.Value is "pineapple" or "cured-vanilla")
        {
            return TinyFarmGlass.Open(state);
        }
        if (product == TinyFarmHarbour.Honey)
        {
            return TinyFarmHarbour.Unlocked(state);
        }
        return TinyFarmExchange.Known(state, new CropId(product.Value));
    }

    public static int Saving(BreakfastPlate dish, IReadOnlyList<CookingRecipeInput> inputs)
    {
        // Milk replaces water in the pan. Butter saves the extra folding in a pastry.
        bool canUseWater = dish.Slots.Any(slot => slot.Any(input => input.Product.Value == "water"));
        if (inputs.Any(input => input.Product.Value == "butter"))
        {
            return 2;
        }
        if (inputs.Any(input => input.Product.Value == "cream"))
        {
            return canUseWater ? 2 : 1;
        }
        return canUseWater && inputs.Any(input => input.Product.Value == "milk") ? 1 : 0;
    }

    public static BreakfastPlate? Special(TinyFarmState state)
    {
        if (!Enabled(state))
        {
            return null;
        }
        var book = state.Actor(TinyFarmIds.Player).Rpg!.Crafting!;
        var learned = Plates.Where(plate => book.Knows(plate.Recipe)).ToArray();
        return learned.Length == 0 ? null : learned[(TinyFarmCommerce.Today(state) - 1) % learned.Length];
    }
}
