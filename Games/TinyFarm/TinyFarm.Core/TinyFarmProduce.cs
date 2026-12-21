namespace TinyFarm.Core;

public enum ProduceGrade { Standard, Choice, Prime }

// Graded units share the ordinary stack and its capacity. The remainder is
// standard produce, including stock acquired before harvest grades existed.
public readonly record struct ProduceCounts(int Choice, int Prime)
{
    public static ProduceCounts Select(InventoryStack stack, int count, bool bestFirst)
    {
        if (bestFirst)
        {
            int prime = Math.Min(count, stack.Prime);
            return new ProduceCounts(Math.Min(count - prime, stack.Choice), prime);
        }
        int standard = stack.Count - stack.Prime - stack.Choice;
        int graded = Math.Max(0, count - standard);
        int choice = Math.Min(graded, stack.Choice);
        return new ProduceCounts(choice, graded - choice);
    }

    public static ProduceCounts Harvest(TinyFarmState state, FarmPlotId bed, FarmPlant plant, int count)
    {
        if (!TinyFarmCultures.Enabled(state) || !plant.PlantedByPlayer || state.Slice?.Fields is not { } fields)
        {
            return default;
        }
        var soil = fields.Soil(bed);
        if (soil.Tired)
        {
            return default;
        }
        bool rich = soil.Fertility >= 90 && soil.Health >= 80;
        if (plant.SeedLevel >= 5 || rich && plant.SeedLevel >= 2)
        {
            return new ProduceCounts(0, count);
        }
        if (rich || plant.SeedLevel >= 2)
        {
            return new ProduceCounts(count, 0);
        }
        return default;
    }

    public static ProduceGrade Grade(TinyFarmState state, PickleRecipe recipe, bool bestFirst)
    {
        int units = 0;
        int score = 0;
        foreach (var input in recipe.Inputs)
        {
            var stack = state.InventoryStacks.FirstOrDefault(row =>
                row.Actor == TinyFarmIds.Player && row.Product == input.Product);
            if (stack is null || stack.Count < input.Count)
            {
                return ProduceGrade.Standard;
            }
            var used = Select(stack, input.Count, bestFirst);
            units += input.Count;
            score += used.Choice + 2 * used.Prime;
        }
        return (ProduceGrade)((score + units / 2) / units);
    }
}
