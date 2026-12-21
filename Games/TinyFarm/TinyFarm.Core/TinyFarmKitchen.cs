namespace TinyFarm.Core;

// Home is the original stove. Zero keeps existing craft intents and replays compatible.
public enum KitchenTechnique { Home, Hearth, Oven, Pan, Board }

public sealed record KitchenNote(KitchenTechnique Technique, int Illustration, string Lead, string Hint,
    string Clue, string Story);

public static class TinyFarmKitchen
{
    public const string Prefix = "tinyfarm-experimental-kitchen-e3;";
    public static readonly ProductId Pepper = new("bell-pepper");
    public static readonly ProductId Sauce = new("tomato-sauce");

    public static bool Enabled(TinyFarmState state) =>
        TinyFarmTable.Enabled(state)
        || state.Slice?.Fair is not null && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool Open(TinyFarmState state) => Enabled(state) && TinyFarmExchange.Known(state, TinyFarmExchange.Potato);

    public static bool PepperAvailable(TinyFarmState state) =>
        Enabled(state) && TinyFarmExchange.Known(state, TinyFarmExchange.Tomato);

    public static bool Available(TinyFarmState state, CookingRecipeDefinition recipe)
    {
        if (recipe.Note is null)
        {
            return true;
        }
        if (!Open(state))
        {
            return false;
        }
        return PepperAvailable(state) || !recipe.Inputs.Any(input => input.Product == Pepper
            || input.Product == Sauce || input.Product.Value == TinyFarmExchange.Tomato.Value);
    }

    public static CookingRecipeDefinition[] Pages(TinyFarmState state, TinyFarmDefinitions definitions) =>
        definitions.CookingRecipes.Where(recipe => recipe.Note is not null && Available(state, recipe))
            .OrderBy(recipe => recipe.Note!.Illustration).ToArray();

    // Wrong heat is different from a missing ingredient. Prefer a close match on the
    // chosen station, with the pinned note breaking ties between similar preparations.
    public static string Advice(TinyFarmState state, TinyFarmDefinitions definitions, KitchenTechnique technique,
        IReadOnlyList<CookingRecipeInput> inputs, CookingRecipeId? pinned)
    {
        var pages = Pages(state, definitions);
        var used = inputs.Select(input => input.Product).ToHashSet();
        var target = pages.FirstOrDefault(page => page.Id == pinned);
        if (target?.Note is { } lead && lead.Technique == technique
            && used.IsProperSubsetOf(target.Inputs.Select(input => input.Product)))
        {
            return lead.Clue;
        }
        var exact = pages.FirstOrDefault(recipe => used.SetEquals(recipe.Inputs.Select(input => input.Product)));
        if (exact?.Note is { } note)
        {
            return $"Keep those ingredients. Try the {note.Technique} instead.";
        }

        var closest = pages.Where(recipe => recipe.Note!.Technique == technique)
            .OrderBy(recipe => recipe.Inputs.Count(input => !used.Contains(input.Product))
                + used.Count(id => !recipe.Inputs.Any(input => input.Product == id)))
            .ThenByDescending(recipe => recipe.Id == pinned)
            .FirstOrDefault();
        if (closest is null)
        {
            return "Try an oven potato or a pan of grated potato and flour.";
        }
        var extra = used.FirstOrDefault(id => !closest.Inputs.Any(input => input.Product == id));
        if (extra != default)
        {
            return $"Set aside the {definitions.Item(extra).Name.ToLowerInvariant()}. " + closest.Note!.Clue;
        }
        return closest.Note!.Clue;
    }
}
