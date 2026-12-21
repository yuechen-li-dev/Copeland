namespace TinyFarm.Core;

public static class TinyFarmKitchenContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmExchangeContent.Load();
        var items = source.Items.ToList();
        var recipes = source.CookingRecipes.ToList();
        items.Add(new ItemDefinition(TinyFarmKitchen.Pepper, "Bell pepper", 5, 3));

        Add("ember-potato", "Ember Potato", 8, new(4, 6), 0, 3,
            new(KitchenTechnique.Oven, 0, "A warm pocket",
                "Amaru carried these down from the terraces in a coat pocket. The skin kept the heat in.",
                "Amaru bakes a whole potato in its own skin. Let the oven do the work.",
                "The skin crackles open. A curl of steam slips out, carrying the smell of the terraces."),
            "potato");
        Add("tomato-sauce", "Tomato Sauce", 12, null, 0, 3,
            new(KitchenTechnique.Hearth, 1, "A red thread",
                "The cooks of Luma let a single red fruit collapse in its own juice. No extra water.",
                "Luma cooks simmer one ripe tomato on the hearth. Its own juice is enough.",
                "A spoon leaves a trail through the red. Save the jar for a bake or a pot of stew."),
            "tomato");
        Add("salted-fans", "Tomato Fans", 14, new(3, 8), 0, 3,
            new(KitchenTechnique.Board, 2, "A pinch of sea",
                "The shore gardeners spread their ripest slices like a fan. A pinch from the farm outcrop finishes them.",
                "Slice a tomato on the board with rock salt from the farm outcrop.",
                "Salt draws a bright ring of juice around the slices. The last slice tastes the sweetest."),
            "tomato", "rock-salt");
        Add("hill-dumplings", "Hill Dumplings", 18, new(7, 12), 1, 4,
            new(KitchenTechnique.Hearth, 3, "Float to the top",
                "Amaru rolls a mashed tuber in something from the mill. The little balls float when they are done.",
                "Bind potato with flour from Ada. Drop the dumplings into water on the hearth.",
                "One by one they bob to the surface, soft enough to cut with the edge of a spoon."),
            "potato", "stoneground-flour", "water");
        Add("garden-bake", "Garden Bake", 40, new(10, 16), 1, 5,
            new(KitchenTechnique.Oven, 4, "Under a red quilt",
                "Hide a purple summer vegetable under a blanket of the red sauce from Luma. Let the edges catch.",
                "Nestle eggplant under a layer of tomato sauce. Bake until the edges catch.",
                "The corners have gone sticky and dark. Underneath, the eggplant melts into the sauce."),
            "eggplant", "tomato-sauce");
        Add("three-treasures", "Three Treasures", 44, new(12, 18), 1, 5,
            new(KitchenTechnique.Pan, 5, "Winter colours",
                "Gold from the earth, purple from the garden and a green crunch from Sela. Keep the pan hot.",
                "Brown potato and eggplant in the pan. Finish with a sweet bell pepper from Sela.",
                "Golden potato, silky eggplant and crisp green pepper. A hearty winter supper for a table by the fire."),
            "potato", "bell-pepper", "eggplant");
        Add("potato-cakes", "Potato Cakes", 15, new(5, 10), 0, 4,
            new(KitchenTechnique.Pan, 6, "Lace at the edges",
                "Two things hold this cake together. One grows underground in Puna. The other comes in a bag from Ada.",
                "Grate a potato, dust it with stoneground flour and press it into a hot pan.",
                "A thin fringe of golden lace breaks away at the first bite. The middle is still soft."),
            "potato", "stoneground-flour");
        Add("ruby-salad", "Ruby Salad", 26, new(5, 12), 0, 4,
            new(KitchenTechnique.Board, 7, "Cool and sharp",
                "A crunchy red root with a white heart takes the sting out of a juicy red fruit. Serve cold.",
                "No heat. Chop a tomato with a crunchy radish on the board.",
                "The red juice takes the sting out of the radish. A fine lunch in the shade."),
            "radish", "tomato");
        Add("ferry-stew", "Ferry Stew", 46, new(12, 20), 1, 5,
            new(KitchenTechnique.Hearth, 8, "A pot for the crew",
                "Stretch a jar of red sauce with water. The crew like two roots in the pot, one orange and one from Puna.",
                "Thin tomato sauce with water on the hearth. Add potato and carrot for the crossing.",
                "The broth turns sunset orange. Tavi could keep a pot warm all the way to the coast."),
            "tomato-sauce", "water", "potato", "carrot");

        return new TinyFarmDefinitions(TinyFarmKitchen.Prefix + source.Identity, items, source.Crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, recipes, source.Trees,
            source.Enemies);

        void Add(string id, string name, int price, TinyFarmFoodEffect? food, int level, int cost,
            KitchenNote note, params string[] ingredients)
        {
            var output = new ProductId(id);
            items.Add(new ItemDefinition(output, name, 0, price, food));
            var inputs = ingredients.Select(product => new CookingRecipeInput(new ProductId(product), 1)).ToArray();
            ProductId[] supplies = ingredients.Contains("water") ? [TinyFarmCraftingContent.Water] : [];
            var rules = new TinyFarmCraftingRules(level, cost, 22, supplies, []);
            recipes.Add(new CookingRecipeDefinition(new CookingRecipeId(id), CookingStationKind.Cooking,
                inputs, output, 1, rules, note));
        }
    }
}
