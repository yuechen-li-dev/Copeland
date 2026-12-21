namespace TinyFarm.Core;

public sealed record CellarForecast(string Product, JarCulture Culture, BatchCraft? Craft,
    CellarStyle Method, ProduceGrade Grade, Flavour Taste, Flavour Target, int Days, int Coins, string Finish)
{
    public int Marks()
    {
        int[] scores = Taste.Scores();
        int[] goals = Target.Scores();
        return Enumerable.Range(0, goals.Length).Count(i => goals[i] > 0 && scores[i] >= goals[i]);
    }
}

public static class TinyFarmForecast
{
    // Use the same recipes and grade selection as the two fill actions.
    // Compare both lift windows, favouring Bram's marks, then earlier returns.
    public static CellarForecast Best(TinyFarmState state, int index)
    {
        int day = TinyFarmCommerce.Today(state);
        int level = TinyFarmCultures.Level(TinyFarmCultures.Experience(state));
        var forecasts = new List<CellarForecast>();
        foreach (var culture in Enum.GetValues<JarCulture>())
        {
            if (!TinyFarmCultures.Known(state, culture))
            {
                continue;
            }
            for (int i = 0; i < level; i++)
            {
                var style = (CellarStyle)i;
                if (index < TinyFarmCellar.Recipes.Count)
                {
                    var recipe = TinyFarmCellar.Recipes[index];
                    var grade = ProduceCounts.Grade(state, recipe, true);
                    var craft = TinyFarmMaster.Capture(state, culture, false);
                    var batch = new CrockBatch(1, (Pickle)index, day, culture, style, grade, craft);
                    int mature = TinyFarmCultures.MatureDay(batch);
                    foreach (int age in new[] { recipe.YoungDay, mature })
                    {
                        var jar = TinyFarmCellar.Ready(batch, day + age)!;
                        var note = TinyFarmCultures.Taste(batch, day + age);
                        forecasts.Add(new CellarForecast(jar.Name, culture, craft, style, grade, note.Profile,
                            TinyFarmCultures.Goal(batch.Recipe), age, note.Tip, age == mature ? "Mature" : "Young"));
                    }
                }
                else
                {
                    int brew = index - TinyFarmCellar.Recipes.Count;
                    var recipe = TinyFarmBrewing.Recipes[brew];
                    var batch = TinyFarmBrewing.Plan(state, (Brew)brew, culture, style);
                    forecasts.Add(new CellarForecast(recipe.Drink.Name, culture, batch.Craft, style, batch.Grade,
                        TinyFarmBrewing.Profile(batch), recipe.Goal, TinyFarmBrewing.Due(batch) - day,
                        TinyFarmBrewing.Tip(batch), "Vat"));
                }
            }
        }
        return forecasts.OrderByDescending(row => row.Marks()).ThenBy(row => row.Days)
            .ThenByDescending(row => row.Coins).First();
    }
}
