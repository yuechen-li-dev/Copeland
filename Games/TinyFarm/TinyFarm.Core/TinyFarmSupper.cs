namespace TinyFarm.Core;

/// <summary>
/// "Supper with Mara", derived from resolver-owned world state. It began as a stand-alone prototype on the M21 world
/// and is now a chapter of the Sleeping Spring: once Old Burrow is cleared and the player is home again, Mara asks for
/// a proper supper (riverside mushrooms cooked at the stove, wild mint, a seed planted for tomorrow, and one fewer
/// slime), which opens the river road.
/// </summary>
public static class TinyFarmSupper
{
    public static bool IsComplete(TinyFarmState state) => state.Facts.Contains(WorldFact.SupperCompleted);

    public static bool IsRequested(TinyFarmState state) => state.Facts.Contains(WorldFact.SupperRequested);

    public static bool HasMint(TinyFarmState state) =>
        state.Items.FirstOrDefault(item => item.Id == TinyFarmIds.WildMint)?.Owner == TinyFarmIds.Player;

    public static bool HasCookedMushrooms(TinyFarmState state) =>
        state.ProductCount(TinyFarmIds.Player, TinyFarmIds.SauteedHenOfTheWoods) > 0;

    public static bool SeedPlanted(TinyFarmState state)
    {
        // Earlier saves only recorded plantings made after the invitation.
        return state.Facts.Contains(WorldFact.SupperSeedPlanted)
            || state.Slice?.OwnHarvest == true
            || state.FarmPlots.Any(plot => plot.Plants().Any(plant => plant.PlantedByPlayer));
    }

    public static bool BurrowCleared(TinyFarmState state) =>
        state.Enemies.Any(enemy => enemy.Id == TinyFarmIds.DungeonSlime && enemy.Lifecycle == EnemyLifecycle.Defeated);

    public static bool HasClearedBurrow(TinyFarmState state) =>
        BurrowCleared(state) || TinyFarmGuild.Enabled(state) && state.Slice is { Defeats: > 0 };

    public static bool IsReady(TinyFarmState state)
    {
        return IsRequested(state)
            && HasMint(state)
            && HasCookedMushrooms(state)
            && SeedPlanted(state)
            && HasClearedBurrow(state);
    }

    /// <summary>The Sleeping Spring content that carries the chapter: a craftable mushroom recipe for the stove.</summary>
    public static bool IsAuthored(TinyFarmDefinitions? definitions)
    {
        return definitions is not null
            && definitions.CookingRecipes.Any(recipe => recipe.Id == TinyFarmIds.SauteedHenOfTheWoodsRecipe && recipe.Crafting is not null);
    }

    /// <summary>Mara asks once the burrow is cleared and the player has come home from it.</summary>
    public static bool CanRequest(TinyFarmState state, TinyFarmDefinitions? definitions)
    {
        return state.Slice is { Defeats: > 0, ReturnedHome: true }
            && !IsRequested(state)
            && IsAuthored(definitions);
    }
}

/// <summary>Which roads the Sleeping Spring has opened for the player. Everything else is unfinished in this slice.</summary>
public static class TinyFarmOpeningRoutes
{
    // The same southern exit in Whisper Wood leads back to the trail or to the pasture.
    // Other closed exits remain visible so their prompts can explain the unlock.
    public static IEnumerable<SceneRoute> Visible(TinyFarmState state, SceneDefinition scene)
    {
        if (scene.Id != TinyFarmWoodland.Wood)
        {
            return scene.Routes;
        }
        return scene.Routes.Where(route => IsOpen(state, route.TargetScene));
    }

    public static SceneRoute? AtPortal(TinyFarmState state, SceneDefinition scene, SceneObjectId? trigger)
    {
        return Visible(state, scene)
            .Where(route => route.TriggerObject == trigger)
            .OrderBy(route => route.Id.Value, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    public static bool IsOpen(TinyFarmState state, SceneId target)
    {
        if (state.Slice is null)
        {
            return true;
        }
        if (target == TinyFarmWild.Glade)
        {
            return TinyFarmWild.Enabled(state) && TinyFarmSupper.IsRequested(state)
                && (state.CurrentScene == TinyFarmSceneIds.Riverside || TinyFarmWild.OnFoot(state));
        }
        if (target == TinyFarmWoodland.Wood && state.CurrentScene == TinyFarmWild.Glade)
        {
            return TinyFarmWild.Enabled(state) && TinyFarmSupper.IsRequested(state);
        }
        if (target == TinyFarmWool.Green && TinyFarmWild.OnFoot(state))
        {
            return false;
        }
        if (target == TinyFarmLane.Orchard.Home || target == TinyFarmLane.Harbour.Home)
        {
            var house = target == TinyFarmLane.Orchard.Home ? TinyFarmLane.Orchard : TinyFarmLane.Harbour;
            return TinyFarmLane.MovedIn(state, house);
        }
        if (target == TinyFarmSceneIds.Farm || target == TinyFarmSceneIds.Residence
            || target == TinyFarmMaster.Room && TinyFarmMaster.Enabled(state)
            || target == TinyFarmVault.Room && TinyFarmVault.Enabled(state)
            || target == TinyFarmWoodland.Wood && TinyFarmWool.Enabled(state) && TinyFarmWoodland.Closed(state) is null
            || target == TinyFarmNursery.Common && TinyFarmNursery.Enabled(state) && state.Slice.Pasture is { Coop: > 0 }
            || target == TinyFarmWool.Green && state.Slice.Pasture is { Coop: > 0 }
            || target == TinyFarmBarn.Yard && state.Slice.Pasture is { Coop: > 0 }
            || target == TinyFarmPasture.Meadow && state.Slice.Pasture is { Gate: > 0 }
            || target == TinyFarmVine.Room && TinyFarmVine.Enabled(state)
            || target == TinyFarmBrewing.Room && TinyFarmBrewing.Enabled(state)
            || target == TinyFarmCellar.Room && TinyFarmCellar.Enabled(state)
            || target == TinyFarmFerry.Landing && TinyFarmFerry.Enabled(state)
            || target == TinyFarmSceneIds.Town || TinyFarmSceneIds.IsVillageInterior(target)
            || target == TinyFarmSceneIds.Overworld || target == TinyFarmSceneIds.DungeonEntrance)
        {
            return true;
        }
        // Mara's supper request sends the player to the river.
        return target == TinyFarmSceneIds.Riverside && TinyFarmSupper.IsRequested(state);
    }
}
