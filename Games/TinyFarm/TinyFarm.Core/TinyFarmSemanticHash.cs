using System.Security.Cryptography;
using System.Text;

namespace TinyFarm.Core;

public static class TinyFarmSemanticHash
{
    public static string Compute(TinyFarmState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var canonical = new StringBuilder();
        if (state.Equipment is TinyFarmEquipment equipment)
        {
            canonical.Append("equipment|").Append(equipment.Weapon?.Value ?? "-")
                .Append('|').Append(equipment.Tool?.Value ?? "-").Append(TinyFarmCanonicalText.NewLine);
        }
        canonical.Append("v=").Append(state.Version)
            .Append(";minute=").Append(state.Minute)
            .Append(";favor=").Append(state.Favor).Append(TinyFarmCanonicalText.NewLine);

        foreach (ActorState actor in state.Actors.OrderBy(actor => actor.Id.Value, StringComparer.Ordinal))
        {
            if (actor.Rpg is TinyFarmRpgProfile rpg)
            {
                string profile = System.Text.Json.JsonSerializer.Serialize(rpg.Canonical(),
                    TinyFarmRpgJsonContext.Default.TinyFarmRpgProfile);
                canonical.Append("rpg|").Append(actor.Id.Value).Append('|').Append(profile.Length)
                    .Append('|').Append(profile).Append(TinyFarmCanonicalText.NewLine);
            }
            if (actor.Agent is TinyFarmAgentState agent)
            {
                // Appearance is a presentation choice, not gameplay truth.
                TinyFarmAgentState semantic = agent with
                {
                    Conditions = agent.Conditions.OrderBy(condition => condition, StringComparer.Ordinal).ToArray(),
                    Appearance = new TinyFarmAgentAppearance(TinyFarmAgentSprite.Gardener)
                };
                string json = System.Text.Json.JsonSerializer.Serialize(semantic, TinyFarmAgentJsonContext.Default.TinyFarmAgentState);
                canonical.Append("agent|").Append(actor.Id.Value).Append('|').Append(json.Length)
                    .Append('|').Append(json).Append(TinyFarmCanonicalText.NewLine);
            }
            canonical.Append("actor|").Append(actor.Id.Value)
                .Append('|').Append(actor.Name)
                .Append('|').Append(actor.Location.Value)
                .Append('|').Append(actor.Money)
                .Append('|').Append(actor.IsPlayer ? '1' : '0')
                .Append('|').AppendJoin(',', actor.Inventory
                    .OrderBy(item => item.Value, StringComparer.Ordinal)
                    .Select(item => item.Value))
                .Append(TinyFarmCanonicalText.NewLine);
        }

        foreach (ItemState item in state.Items.OrderBy(item => item.Id.Value, StringComparer.Ordinal))
        {
            canonical.Append("item|").Append(item.Id.Value)
                .Append('|').Append(item.Name)
                .Append('|').Append(item.Price)
                .Append('|').Append(item.Owner?.Value ?? "-")
                .Append('|').Append(item.GroundLocation?.Value ?? "-");
            if (item.Specimen is GiantSpecimen specimen)
            {
                canonical.Append("|specimen=").Append(System.Text.Json.JsonSerializer.Serialize(
                    specimen, TinyFarmSliceJsonContext.Default.GiantSpecimen));
            }
            if (item.EquipmentSlot is EquipmentSlot slot)
            {
                canonical.Append("|equipment-slot=").Append(slot);
            }
            if (item.IsKeyItem)
            {
                canonical.Append("|key-item");
            }
            if (item.TeachesRecipe is CookingRecipeId recipe)
            {
                canonical.Append("|teaches-recipe=").Append(recipe.Value);
            }
            if (state.Version >= TinyFarmState.ItemActionSaveVersion)
            {
                canonical.Append('|').Append(item.GroundScene?.Value ?? "-")
                    .Append('|').Append(item.GroundPosition?.XUnits.ToString() ?? "-")
                    .Append('|').Append(item.GroundPosition?.YUnits.ToString() ?? "-");
            }
            canonical.Append(TinyFarmCanonicalText.NewLine);
        }

        if (state.Version >= TinyFarmState.SaveVersion)
        {
            canonical.Append("definitions|").Append(state.DefinitionSetId).Append(TinyFarmCanonicalText.NewLine);
            IEnumerable<InventoryStack> orderedStacks = state.InventoryStacks
                .OrderBy(stack => stack.Actor.Value, StringComparer.Ordinal)
                .ThenBy(stack => stack.Product.Value, StringComparer.Ordinal);
            foreach (InventoryStack stack in orderedStacks)
            {
                canonical.Append("stack|").Append(stack.Actor.Value)
                    .Append('|').Append(stack.Product.Value)
                    .Append('|').Append(stack.Count);
                if (stack.Choice != 0 || stack.Prime != 0)
                {
                    canonical.Append("|grades=").Append(stack.Choice).Append('|').Append(stack.Prime);
                }
                canonical.Append(TinyFarmCanonicalText.NewLine);
            }

            foreach (ShopStock stock in state.ShopStock.OrderBy(stock => stock.Product.Value, StringComparer.Ordinal))
            {
                canonical.Append("stock|").Append(stock.Product.Value)
                    .Append('|').Append(stock.Count)
                    .Append('|').Append(stock.DailyRestockCount)
                    .Append(TinyFarmCanonicalText.NewLine);
            }

            foreach (FarmPlotState plot in state.FarmPlots.OrderBy(plot => plot.Id.Value, StringComparer.Ordinal))
            {
                canonical.Append("plot|").Append(plot.Id.Value).Append('|').Append(plot.Location.Value).Append('|')
                    .Append(plot.Crop?.Value ?? "-").Append('|').Append(plot.PlantedDay?.ToString() ?? "-").Append('|')
                    .Append(plot.GrowthStage).Append('|').Append(plot.WateredToday ? '1' : '0');
                if (state.Slice is not null)
                {
                    canonical.Append('|').Append(plot.PlantedByPlayer ? '1' : '0');
                    if (plot.Giant is GiantCare giant)
                    {
                        canonical.Append("|giant=").Append(System.Text.Json.JsonSerializer.Serialize(
                            giant, TinyFarmSliceJsonContext.Default.GiantCare));
                    }
                    if (plot.SeedLevel > 1)
                    {
                        canonical.Append("|level=").Append(plot.SeedLevel);
                    }
                    if (plot.Harvests > 0)
                    {
                        canonical.Append("|picks=").Append(plot.Harvests);
                    }
                    if (plot.Anchor is GridPosition anchor)
                    {
                        canonical.Append("|at=").Append(anchor.X).Append(',').Append(anchor.Y);
                    }
                    for (int cell = 1; cell < FarmPlotState.Capacity; cell++)
                    {
                        if (plot.PlantAt(cell) is FarmPlant plant)
                        {
                            canonical.Append("|cell=").Append(cell).Append(',').Append(plant.Crop.Value)
                                .Append(',').Append(plant.PlantedDay).Append(',').Append(plant.GrowthStage)
                                .Append(',').Append(plant.PlantedByPlayer ? '1' : '0');
                            if (plant.SeedLevel > 1)
                            {
                                canonical.Append(",level=").Append(plant.SeedLevel);
                            }
                            if (plant.Harvests > 0)
                            {
                                canonical.Append(",picks=").Append(plant.Harvests);
                            }
                        }
                    }
                }
                canonical.Append(TinyFarmCanonicalText.NewLine);
            }
        }

        if (state.Version >= TinyFarmState.SceneSaveVersion)
        {
            foreach (ActorSceneState placement in state.ActorScenes.OrderBy(item => item.Actor.Value, StringComparer.Ordinal))
            {
                canonical.Append("scene-actor|").Append(placement.Actor.Value)
                    .Append('|').Append(placement.Scene.Value);
                if (state.Version >= TinyFarmState.ContinuousSceneSaveVersion)
                {
                    canonical.Append('|').Append(placement.WorldPosition.XUnits)
                        .Append('|').Append(placement.WorldPosition.YUnits)
                        .Append('|').Append(placement.Facing);
                }
                else
                {
                    canonical.Append('|').Append(placement.Position.X)
                        .Append('|').Append(placement.Position.Y);
                }
                canonical.Append(TinyFarmCanonicalText.NewLine);
            }
        }

        if (state.Version >= TinyFarmState.EnergySaveVersion)
        {
            foreach (ActorEnergyState energy in state.ActorEnergy.OrderBy(item => item.Actor.Value, StringComparer.Ordinal))
            {
                canonical.Append("energy|").Append(energy.Actor.Value)
                    .Append('|').Append(energy.Energy)
                    .Append('|').Append(energy.IsResting ? '1' : '0')
                    .Append(TinyFarmCanonicalText.NewLine);
            }
        }

        if (state.Version >= TinyFarmState.PlayerUiSaveVersion)
        {
            canonical.Append("selected-hotbar-slot|")
                .Append(state.SelectedHotbarSlot)
                .Append(TinyFarmCanonicalText.NewLine);
        }

        if (state.Version >= TinyFarmState.ForageSaveVersion)
        {
            foreach (ForageNodeState node in state.ForageNodes.OrderBy(node => node.Id.Value, StringComparer.Ordinal))
            {
                canonical.Append("forage|").Append(node.Id.Value)
                    .Append('|').Append(node.Availability);
                if (node.Pressure != 0)
                {
                    canonical.Append("|pressure=").Append(node.Pressure);
                }
                canonical.Append(TinyFarmCanonicalText.NewLine);
            }
        }

        if (state.Version >= TinyFarmState.WoodcuttingSaveVersion)
        {
            foreach (TreeState tree in state.Trees.OrderBy(tree => tree.Id.Value, StringComparer.Ordinal))
            {
                canonical.Append("tree|").Append(tree.Id.Value)
                    .Append('|').Append(tree.Availability)
                    .Append(TinyFarmCanonicalText.NewLine);
            }
        }
        if (state.Version >= TinyFarmState.DungeonCombatSaveVersion)
        {
            foreach (EnemyState enemy in state.Enemies.OrderBy(enemy => enemy.Id.Value, StringComparer.Ordinal))
            {
                canonical.Append("enemy|").Append(enemy.Id.Value)
                    .Append('|').Append(enemy.CurrentHealth)
                    .Append(TinyFarmCanonicalText.NewLine);
            }
        }

        if (state.Slice is not null)
        {
            canonical.Append("slice|").Append(System.Text.Json.JsonSerializer.Serialize(
                state.Slice, TinyFarmSliceJsonContext.Default.TinyFarmSliceState));
        }
        canonical.Append("facts|").AppendJoin(',', state.Facts.OrderBy(fact => fact));
        byte[] bytes = Encoding.UTF8.GetBytes(canonical.ToString());
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}
