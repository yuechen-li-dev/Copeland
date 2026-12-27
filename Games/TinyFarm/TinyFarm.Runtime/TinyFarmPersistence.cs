using System.Text.Json;
using System.Text.Json.Serialization;
using Dominatus.Core.Persistence;

namespace TinyFarm.Core;

public sealed record TinyFarmRuntimeSave(
    long NextSequence,
    List<GameEvent> RecentEvents);

public sealed record TinyFarmAgentSave(
    string Runtime,
    string DecisionMemory);

public sealed record TinyFarmNarrativeSave(
    string Runtime,
    string AuthorityBoundary);

public sealed record TinyFarmSave(
    string RuntimeVersion,
    TinyFarmState Game,
    TinyFarmRuntimeSave Runtime,
    TinyFarmAgentSave Agents,
    TinyFarmNarrativeSave Narrative);

public static class TinyFarmSaveCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        TypeInfoResolver = TinyFarmSaveJsonContext.Default
    };

    public static string Write(TinyFarmSave save)
    {
        ArgumentNullException.ThrowIfNull(save);
        Validate(save);
        return JsonSerializer.Serialize(save, Options);
    }

    public static TinyFarmSession Read(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        TinyFarmSave save = JsonSerializer.Deserialize<TinyFarmSave>(json, Options)
            ?? throw new InvalidDataException("The TinyFarm save document was empty.");
        Validate(save);
        return new TinyFarmSession(
            save.Game,
            TinyFarmDefinitionLoader.Load(),
            save.Runtime.NextSequence,
            save.Runtime.RecentEvents);
    }

    private static void Validate(TinyFarmSave save)
    {
        if (save.RuntimeVersion != "tiny-farm-m1@1")
        {
            throw new InvalidDataException($"Unsupported runtime version '{save.RuntimeVersion}'.");
        }

        if (save.Game.Version != TinyFarmState.M1SaveVersion)
        {
            throw new InvalidDataException($"Unsupported game save version {save.Game.Version}.");
        }

        string[] actorIds = save.Game.Actors.Select(actor => actor.Id.Value).ToArray();
        if (actorIds.Length != actorIds.Distinct(StringComparer.Ordinal).Count())
        {
            throw new InvalidDataException("Actor identities must be unique.");
        }

        string[] itemIds = save.Game.Items.Select(item => item.Id.Value).ToArray();
        if (itemIds.Length != itemIds.Distinct(StringComparer.Ordinal).Count())
        {
            throw new InvalidDataException("Item identities must be unique.");
        }

        foreach (ItemState item in save.Game.Items)
        {
            bool hasOwner = item.Owner is not null;
            bool isGrounded = item.GroundLocation is not null;
            if (hasOwner == isGrounded)
            {
                throw new InvalidDataException($"Item '{item.Id}' must have exactly one container.");
            }

            if (item.Owner is ActorId owner && !save.Game.Actor(owner).Inventory.Contains(item.Id))
            {
                throw new InvalidDataException($"Item '{item.Id}' disagrees with owner '{owner}'.");
            }
        }
    }
}

public static class TinyFarmChunkedSaveCodec
{
    public const string RuntimeVersion = "tiny-farm-m2@2";
    public const string SceneRuntimeVersion = "tiny-farm-m4@3";
    public const string ContinuousSceneRuntimeVersion = "tiny-farm-m5@4";
    public const string EnergyRuntimeVersion = "tiny-farm-m12@5";
    public const string PlayerUiRuntimeVersion = "tiny-farm-m16@6";
    public const string ItemActionRuntimeVersion = "tiny-farm-m17@7";
    public const string ForageRuntimeVersion = "tiny-farm-m18@8";
    public const string WoodcuttingRuntimeVersion = "tiny-farm-m20@9";
    public const string DungeonCombatRuntimeVersion = "tiny-farm-m21@10";
    public static readonly ChunkId WorldChunk = new("tinyfarm.world");
    public static readonly ChunkId RuntimeChunk = new("tinyfarm.runtime");
    public static readonly ChunkId AgentChunk = new("tinyfarm.agents");
    public static readonly ChunkId NarrativeChunk = new("tinyfarm.narrative");

    internal static readonly JsonSerializerOptions ChunkOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        TypeInfoResolver = TinyFarmSaveJsonContext.Default
    };

    public static byte[] Write(TinyFarmSession session, TinyFarmDefinitions definitions)
    {
        ValidateWorld(session.State, definitions);
        var context = new SaveWriteContext();
        string runtimeVersion = RuntimeVersionFor(session.State.Version);
        var world = new WorldChunkModel(runtimeVersion, definitions.Identity, session.State);
        var runtime = new TinyFarmRuntimeSave(session.NextSequence, session.RecentEvents.ToList());
        var agents = new TinyFarmAgentSave(
            "dominatus-1.0.0",
            "observation-pure schedule; no duplicated world truth");
        var narrative = new TinyFarmNarrativeSave(
            "ariadne-1.0.0",
            "semantic topics in world events; prose derived");
        context.AddUtf8Json(WorldChunk, JsonSerializer.Serialize(world, ChunkOptions));
        context.AddUtf8Json(RuntimeChunk, JsonSerializer.Serialize(runtime, ChunkOptions));
        context.AddUtf8Json(AgentChunk, JsonSerializer.Serialize(agents, ChunkOptions));
        context.AddUtf8Json(NarrativeChunk, JsonSerializer.Serialize(narrative, ChunkOptions));
        return WriteContainer(context.Chunks);
    }

    public static TinyFarmSession Read(byte[] bytes, TinyFarmDefinitions definitions)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        IReadOnlyList<SaveChunk> chunks = ReadContainer(bytes);
        var context = new SaveReadContext(chunks);
        WorldChunkModel world = ReadRequired<WorldChunkModel>(context, WorldChunk);
        TinyFarmRuntimeSave runtime = ReadRequired<TinyFarmRuntimeSave>(context, RuntimeChunk);
        _ = ReadRequired<TinyFarmAgentSave>(context, AgentChunk);
        _ = ReadRequired<TinyFarmNarrativeSave>(context, NarrativeChunk);
        string expectedRuntimeVersion = RuntimeVersionFor(world.Game.Version);
        if (world.RuntimeVersion != expectedRuntimeVersion)
        {
            throw new InvalidDataException(
                $"Unsupported TinyFarm runtime version '{world.RuntimeVersion}'. Expected '{expectedRuntimeVersion}'.");
        }

        if (world.DefinitionSetId != definitions.Identity)
        {
            throw new InvalidDataException(
                $"TinyFarm definition set mismatch. Save uses '{world.DefinitionSetId}', runtime uses '{definitions.Identity}'.");
        }

        ValidateWorld(world.Game, definitions);
        return new TinyFarmSession(world.Game, definitions, runtime.NextSequence, runtime.RecentEvents);
    }

    private static T ReadRequired<T>(SaveReadContext context, ChunkId id)
    {
        if (!context.TryGetUtf8Json(id, out string json))
        {
            throw new InvalidDataException($"Required TinyFarm save chunk '{id}' is missing.");
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, ChunkOptions)
                ?? throw new InvalidDataException($"TinyFarm save chunk '{id}' was empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"TinyFarm save chunk '{id}' contains malformed JSON.", exception);
        }
    }

    internal static void ValidateWorld(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        if (state.Version != TinyFarmState.SaveVersion
            && state.Version != TinyFarmState.SceneSaveVersion
            && state.Version != TinyFarmState.ContinuousSceneSaveVersion
            && state.Version != TinyFarmState.EnergySaveVersion
            && state.Version != TinyFarmState.PlayerUiSaveVersion
            && state.Version != TinyFarmState.ItemActionSaveVersion
            && state.Version != TinyFarmState.ForageSaveVersion
            && state.Version != TinyFarmState.WoodcuttingSaveVersion
            && state.Version != TinyFarmState.DungeonCombatSaveVersion
            && state.Version != TinyFarmState.SliceSaveVersion
            && state.Version != TinyFarmState.EquipmentSaveVersion
            && state.Version != TinyFarmState.AgentAuthoringSaveVersion
            && state.Version != TinyFarmState.RpgProfileSaveVersion
            && state.Version != TinyFarmState.CraftingSaveVersion
            && state.Version != TinyFarmState.ContainerSaveVersion
            && state.Version != TinyFarmState.CalendarSaveVersion
            && state.Version != TinyFarmState.EconomySaveVersion
            && state.Version != TinyFarmState.FieldSaveVersion
            && state.Version != TinyFarmState.GiantSaveVersion
            && state.Version != TinyFarmState.FairSaveVersion)
        {
            throw new InvalidDataException($"Unsupported TinyFarm game save version {state.Version}.");
        }

        if (state.DefinitionSetId != definitions.Identity)
        {
            throw new InvalidDataException("TinyFarm world definition provenance is incompatible with the loaded content.");
        }

        if (state.Actors.Select(actor => actor.Id).Distinct().Count() != state.Actors.Count
            || state.Items.Select(item => item.Id).Distinct().Count() != state.Items.Count
            || state.FarmPlots.Select(plot => plot.Id).Distinct().Count() != state.FarmPlots.Count
            || state.ForageNodes.Select(node => node.Id).Distinct().Count() != state.ForageNodes.Count
            || state.Trees.Select(tree => tree.Id).Distinct().Count() != state.Trees.Count
            || state.Enemies.Select(enemy => enemy.Id).Distinct().Count() != state.Enemies.Count
            || state.ShopStock.Select(stock => stock.Product).Distinct().Count() != state.ShopStock.Count
            || state.InventoryStacks.Select(stack => (stack.Actor, stack.Product)).Distinct().Count() != state.InventoryStacks.Count)
        {
            throw new InvalidDataException("TinyFarm save contains duplicate semantic identities.");
        }

        foreach (ActorState actor in state.Actors)
        {
            if (actor.Agent?.Container is TinyFarmContainerState container)
            {
                if (state.Version < TinyFarmState.ContainerSaveVersion || !TinyFarmAgentPolicy.IsObject(actor)
                    || container.LastCollectionDay < 0 || container.LastCollectionDay > state.Day
                    || container.LastCollectionDay == state.Day && state.Minute % 1440 < TinyFarmContainers.CollectionMinute
                    || container.LastCollectionCoins < 0 || container.LastCollectionItems < 0
                    || container.Shipping && (container.Beneficiary is not ActorId beneficiary
                        || beneficiary == actor.Id || !state.Actors.Any(candidate => candidate.Id == beneficiary))
                    || (container.OpenedBy is null) != (actor.Agent.ObjectPose == TinyFarmObjectPose.Closed)
                    || container.OpenedBy is ActorId opener && (opener == actor.Id
                        || !state.Actors.Any(candidate => candidate.Id == opener)))
                {
                    throw new InvalidDataException($"Container '{actor.Id}' has invalid ownership, pose or collection state.");
                }
            }
            if (actor.Rpg is not null)
            {
                if (state.Version < TinyFarmState.RpgProfileSaveVersion
                    || actor.Agent?.Kind == TinyFarmAgentKind.Object)
                {
                    throw new InvalidDataException("Character RPG profiles require save version 14 or later.");
                }
                actor.Rpg.Validate();
                if (actor.Rpg.Crafting is not null || actor.Rpg.ActiveConditions is not null)
                {
                    if (state.Version < TinyFarmState.CraftingSaveVersion
                        || actor.Rpg.Crafting?.KnownRecipes.Any(known => !definitions.CookingRecipes.Any(recipe => recipe.Id == known.Recipe && recipe.Crafting is not null
                            && TinyFarmKitchen.Available(state, recipe))) == true
                        || actor.Rpg.ActiveConditions?.Any(condition => !definitions.Scenes.All.Any(scene => scene.Objects.Any(item => item.Id == condition.SourceStation && item.Kind == SceneObjectKind.CookingStation))) == true)
                    {
                        throw new InvalidDataException("Invalid crafting progression or condition provenance.");
                    }
                }
            }
            if (actor.Agent is not null)
            {
                if (state.Version < TinyFarmState.AgentAuthoringSaveVersion)
                {
                    throw new InvalidDataException("Authored agents require save version 13 or later.");
                }
                TinyFarmAgentAuthoring.ValidateAgent(actor);
                ValidateAgentEquipment(actor.Agent.Equipment.Weapon, EquipmentSlot.Weapon);
                ValidateAgentEquipment(actor.Agent.Equipment.Tool, EquipmentSlot.Tool);
                if (TinyFarmAgentPolicy.IsScheduled(actor))
                {
                    _ = definitions.Schedules.ForActor(actor.Id);
                }
            }
            if (!TinyFarmContent.Locations.Any(location => location.Id == actor.Location))
            {
                throw new InvalidDataException($"Actor '{actor.Id}' references unknown location '{actor.Location}'.");
            }
            if (actor.Inventory.Distinct().Count() != actor.Inventory.Count
                || actor.Inventory.Any(itemId => state.Items.SingleOrDefault(item => item.Id == itemId)?.Owner != actor.Id))
            {
                throw new InvalidDataException($"Actor '{actor.Id}' inventory disagrees with identity-item ownership.");
            }
        }

        foreach (ItemState item in state.Items)
        {
            if (item.TeachesRecipe is CookingRecipeId recipeId
                && (state.Version < TinyFarmState.CraftingSaveVersion
                    || !definitions.CookingRecipes.Any(recipe => recipe.Id == recipeId && recipe.Crafting is not null)))
            {
                throw new InvalidDataException("Invalid recipe card provenance.");
            }
            if (item.EquipmentSlot is not null && (state.Version < TinyFarmState.AgentAuthoringSaveVersion
                || item.EquipmentSlot is not EquipmentSlot.Weapon and not EquipmentSlot.Tool))
            {
                throw new InvalidDataException($"Item '{item.Id}' has invalid authored equipment capability.");
            }
            bool hasOwner = item.Owner is not null;
            bool isGrounded = item.GroundLocation is not null;
            if (hasOwner == isGrounded)
            {
                throw new InvalidDataException($"Item '{item.Id}' must have exactly one container.");
            }
            if (item.Owner is ActorId owner
                && state.Actors.SingleOrDefault(actor => actor.Id == owner)?.Inventory.Contains(item.Id) != true)
            {
                throw new InvalidDataException($"Item '{item.Id}' disagrees with owner '{owner}'.");
            }
            if (state.Version >= TinyFarmState.ItemActionSaveVersion)
            {
                bool hasScene = item.GroundScene is not null;
                bool hasPosition = item.GroundPosition is not null;
                if (isGrounded != hasScene || isGrounded != hasPosition)
                {
                    throw new InvalidDataException(
                        $"Item '{item.Id}' scene placement must agree with its ground container.");
                }
                if (hasScene)
                {
                    SceneDefinition scene;
                    try
                    {
                        scene = definitions.Scenes.Get(item.GroundScene!.Value);
                    }
                    catch (KeyNotFoundException exception)
                    {
                        throw new InvalidDataException(
                            $"Item '{item.Id}' references unknown scene '{item.GroundScene}'.",
                            exception);
                    }
                    if (!TinyFarmScenes.IsInBounds(scene, item.GroundPosition!.Value))
                    {
                        throw new InvalidDataException($"Item '{item.Id}' has invalid scene placement.");
                    }
                }
            }
        }

        if (state.Version >= TinyFarmState.SliceSaveVersion && state.Slice is not null
            || state.Version == TinyFarmState.SliceSaveVersion)
        {
            TinyFarmSliceState slice = state.Slice ?? throw new InvalidDataException("Opening slice state is missing.");
            if (slice.Tick < 0 || slice.Health is < 1 or > 12 || slice.HurtTicks is < 0 or > 90
                || slice.SwordTicks is < 0 or > 18 || slice.DodgeTicks is < 0 or > 15
                || slice.DodgeCooldown is < 0 or > 36 || slice.Defeats < 0
                || slice.SlimeTicks is < 0 or > 90 || slice.SlimePhase is < SlimePhase.Rest or > SlimePhase.Recover
                || Math.Abs((long)slice.DodgeDirection.XUnits) > 1 || Math.Abs((long)slice.DodgeDirection.YUnits) > 1
                || !TinyFarmScenes.IsInBounds(definitions.Scenes.Get(TinyFarmSceneIds.DungeonEntrance), slice.SlimePosition))
            {
                throw new InvalidDataException("Opening slice combat state is outside its legal bounds.");
            }
        }
        else if (state.Slice is not null)
        {
            throw new InvalidDataException("Opening slice data requires save version 11 or later.");
        }

        if (state.Version == TinyFarmState.EquipmentSaveVersion && state.Equipment is null
            || state.Version < TinyFarmState.EquipmentSaveVersion && state.Equipment is not null)
        {
            throw new InvalidDataException("Explicit equipment requires save version 12.");
        }
        if (state.Equipment is TinyFarmEquipment equipment)
        {
            ValidateEquipmentItem(equipment.Weapon, EquipmentSlot.Weapon);
            ValidateEquipmentItem(equipment.Tool, EquipmentSlot.Tool);
        }

        void ValidateEquipmentItem(ItemId? item, EquipmentSlot slot)
        {
            if (item is ItemId id && (TinyFarmEquipmentRules.Slot(state, id) != slot
                || !TinyFarmEquipmentRules.IsEquipped(state, id)))
            {
                throw new InvalidDataException("Equipment slot disagrees with player ownership or item kind.");
            }
        }

        void ValidateAgentEquipment(ItemId? item, EquipmentSlot slot)
        {
            if (item is ItemId id && TinyFarmEquipmentRules.Slot(state, id) != slot)
            {
                throw new InvalidDataException($"Authored equipment '{id}' has the wrong slot capability.");
            }
        }

        foreach (InventoryStack stack in state.InventoryStacks)
        {
            if (stack.Choice < 0 || stack.Prime < 0 || (long)stack.Choice + stack.Prime > stack.Count
                || (stack.Choice != 0 || stack.Prime != 0) && (!TinyFarmCultures.Enabled(state)
                    || !definitions.Crops.Any(crop => crop.HarvestItemId == stack.Product)
                        && !(TinyFarmWild.Enabled(state) && TinyFarmNaturalist.Wild(stack.Product))
                        && !(TinyFarmVine.Enabled(state) && TinyFarmVine.Graded(stack.Product) && stack.Prime == 0)))
            {
                throw new InvalidDataException($"Invalid harvest grades for '{stack.Product}'.");
            }
            if (!state.Actors.Any(actor => actor.Id == stack.Actor) || !definitions.Items.Any(item => item.Id == stack.Product) || stack.Count <= 0)
            {
                throw new InvalidDataException($"Invalid inventory stack '{stack.Actor}/{stack.Product}'.");
            }
        }

        ValidateFields(state, definitions);
        ValidateGiants(state, definitions);
        if (state.Version >= TinyFarmState.CalendarSaveVersion)
        {
            if (state.Slice?.SelectedCrop is not CropId selected || !definitions.Crops.Any(crop => crop.Id == selected)
                || definitions.Crops.Any(crop => crop.Seasons is null || !TinyFarmExchange.Imported(crop.Id)
                    && !state.ShopStock.Any(stock => stock.Product == crop.SeedItemId)))
            {
                throw new InvalidDataException("The calendar has an unknown seed packet or missing crop stock.");
            }
        }
        else if (state.Slice?.SelectedCrop is not null)
        {
            throw new InvalidDataException("Seed selection requires the calendar.");
        }
        foreach (FarmPlotState plot in state.FarmPlots)
        {
            if (plot.SeedLevel < 1 || plot.Crop is null && plot.SeedLevel != 1)
            {
                throw new InvalidDataException("Invalid seed level.");
            }
            if (plot.Harvests != 0 && (plot.Crop is null || state.Slice is null))
            {
                throw new InvalidDataException($"Invalid harvest count on bed '{plot.Id}'.");
            }
            if (state.Slice is null && (plot.Anchor is not null || plot.NorthEast is not null
                || plot.SouthWest is not null || plot.SouthEast is not null))
            {
                throw new InvalidDataException("Extra planting cells require a campaign save.");
            }
            if (state.Slice is not null)
            {
                SceneDefinition farm = definitions.Scenes.Get(TinyFarmSceneIds.Farm);
                bool validSite = plot.Anchor is GridPosition tile
                    ? TinyFarmCultivation.IsMeadow(farm, tile) && plot.Id == TinyFarmCultivation.MeadowId(tile)
                    : plot.Id == TinyFarmIds.PlotOne || plot.Id == TinyFarmIds.PlotTwo;
                if (!validSite || plot.Location != TinyFarmIds.Farmhouse)
                {
                    throw new InvalidDataException($"Invalid farm site '{plot.Id}'.");
                }
                foreach (FarmPlant plant in plot.Plants())
                {
                    CropDefinition? definition = definitions.Crops.SingleOrDefault(candidate => candidate.Id == plant.Crop);
                    if (definition is not null && plot.Giant is not null)
                    {
                        definition = TinyFarmGiants.Cycle(definition);
                    }
                    if (definition is null || plant.GrowthStage < 0 || plant.GrowthStage > definition.RequiredGrowth
                        || plant.SeedLevel < 1 || plant.SeedLevel > TinyFarmFields.Level(state, plant.Crop)
                        || plant.Harvests < 0 || plant.Harvests >= definition.Picks
                        || plant.Harvests > 0 && (state.Version < TinyFarmState.EconomySaveVersion
                            || plant.GrowthStage < definition.RegrowthStart)
                        || plant.PlantedDay < 1 || plant.PlantedDay > state.Day)
                    {
                        throw new InvalidDataException($"Invalid plant on bed '{plot.Id}'.");
                    }
                }
            }
            if (plot.Crop is CropId crop && !definitions.Crops.Any(item => item.Id == crop))
            {
                throw new InvalidDataException($"Farm plot '{plot.Id}' references unknown crop '{crop}'.");
            }
            if (!TinyFarmContent.Locations.Any(location => location.Id == plot.Location) || plot.GrowthStage < 0)
            {
                throw new InvalidDataException($"Farm plot '{plot.Id}' has invalid runtime state.");
            }
        }

        foreach (ShopStock stock in state.ShopStock)
        {
            if (!definitions.Items.Any(item => item.Id == stock.Product) || stock.Count < 0 || stock.DailyRestockCount < 0)
            {
                throw new InvalidDataException($"Invalid shop stock '{stock.Product}'.");
            }
        }

        if (state.Version >= TinyFarmState.ForageSaveVersion)
        {
            ForageNodeId[] savedNodeIds = state.ForageNodes
                .Select(node => node.Id)
                .OrderBy(id => id.Value, StringComparer.Ordinal)
                .ToArray();
            ForageNodeId[] definitionNodeIds = definitions.ForageNodes
                .Select(node => node.Id)
                .OrderBy(id => id.Value, StringComparer.Ordinal)
                .ToArray();
            if (!savedNodeIds.SequenceEqual(definitionNodeIds))
            {
                throw new InvalidDataException("TinyFarm forage state must match the authored forage definitions exactly.");
            }
        }

        if (state.Version >= TinyFarmState.WoodcuttingSaveVersion)
        {
            TreeId[] savedTreeIds = state.Trees
                .Select(tree => tree.Id)
                .OrderBy(id => id.Value, StringComparer.Ordinal)
                .ToArray();
            TreeId[] definitionTreeIds = definitions.Trees
                .Select(tree => tree.Id)
                .OrderBy(id => id.Value, StringComparer.Ordinal)
                .ToArray();
            if (!savedTreeIds.SequenceEqual(definitionTreeIds))
            {
                throw new InvalidDataException("TinyFarm tree state must match the authored tree definitions exactly.");
            }
        }

        if (state.Version >= TinyFarmState.DungeonCombatSaveVersion)
        {
            EnemyId[] savedEnemyIds = state.Enemies
                .Select(enemy => enemy.Id)
                .OrderBy(id => id.Value, StringComparer.Ordinal)
                .ToArray();
            EnemyId[] definitionEnemyIds = definitions.Enemies
                .Select(enemy => enemy.Id)
                .OrderBy(id => id.Value, StringComparer.Ordinal)
                .ToArray();
            if (!savedEnemyIds.SequenceEqual(definitionEnemyIds))
            {
                throw new InvalidDataException("TinyFarm enemy state must match authored enemy definitions exactly.");
            }
            foreach (EnemyState enemy in state.Enemies)
            {
                EnemyDefinition definition = definitions.Enemy(enemy.Id);
                if (enemy.CurrentHealth < 0 || enemy.CurrentHealth > definition.MaxHealth)
                {
                    throw new InvalidDataException($"Enemy '{enemy.Id}' has invalid health.");
                }
            }
        }


        if (state.Version >= TinyFarmState.SceneSaveVersion)
        {
            if (state.ActorScenes.Select(item => item.Actor).Distinct().Count() != state.Actors.Count
                || state.ActorScenes.Count != state.Actors.Count)
            {
                throw new InvalidDataException("TinyFarm scene state requires one placement per actor.");
            }

            foreach (ActorSceneState placement in state.ActorScenes)
            {
                SceneDefinition scene;
                try
                {
                    scene = definitions.Scenes.Get(placement.Scene);
                }
                catch (KeyNotFoundException exception)
                {
                    throw new InvalidDataException(
                        $"Actor '{placement.Actor}' references unknown scene '{placement.Scene}'.",
                        exception);
                }

                bool validPosition = state.Version >= TinyFarmState.ContinuousSceneSaveVersion
                    ? TinyFarmScenes.IsInBounds(scene, placement.WorldPosition)
                        && !TinyFarmScenes.IsBlocked(scene, placement.WorldPosition)
                    : TinyFarmScenes.IsInBounds(scene, placement.Position)
                        && !TinyFarmScenes.IsBlocked(scene, placement.Position);
                ActorState? actor = state.Actors.SingleOrDefault(candidate => candidate.Id == placement.Actor);
                bool sceneAgreesWithLocation = state.Version < TinyFarmState.ContinuousSceneSaveVersion
                    || actor is not null
                    && TinyFarmScenes.SceneAgreesWithLocation(placement.Scene, actor.Location);
                if (actor is null || !validPosition || !sceneAgreesWithLocation)
                {
                    throw new InvalidDataException($"Actor '{placement.Actor}' has invalid scene placement.");
                }
            }
        }

        if (state.Version >= TinyFarmState.EnergySaveVersion)
        {
            ActorId[] npcActors = state.Actors.Where(actor => !actor.IsPlayer).Select(actor => actor.Id).ToArray();
            if (state.ActorEnergy.Count != npcActors.Length
                || state.ActorEnergy.Select(item => item.Actor).Distinct().Count() != npcActors.Length
                || state.ActorEnergy.Any(item => !npcActors.Contains(item.Actor)
                    || item.Energy is < TinyFarmEnergy.MinimumUnits or > TinyFarmEnergy.MaximumUnits))
            {
                throw new InvalidDataException("TinyFarm Energy state requires one finite, bounded row per NPC.");
            }
        }

        if (state.Version >= TinyFarmState.PlayerUiSaveVersion
            && state.SelectedHotbarSlot is < 1 or > HotbarSlotId.Count)
        {
            throw new InvalidDataException("TinyFarm player UI state requires a selected hotbar slot from 1 through 8.");
        }
    }

    private static void ValidateGiants(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        int serial = state.Slice?.GiantSerial ?? 0;
        if (serial < 0 || serial == int.MaxValue || state.Version < TinyFarmState.GiantSaveVersion && serial != 0)
        {
            throw new InvalidDataException("Invalid giant serial number.");
        }
        var used = new HashSet<int>();
        int today = TinyFarmCalendar.FarmDay(state.Minute);
        foreach (FarmPlotState plot in state.FarmPlots)
        {
            if (plot.Giant is not GiantCare care)
            {
                continue;
            }
            if (plot.Count != 1 || plot.PlantAt(0) is not FarmPlant plant || !plant.PlantedByPlayer || plant.Harvests != 0
                || !definitions.Crops.Any(row => row.Id == plant.Crop))
            {
                throw new InvalidDataException("A giant requires the whole bed.");
            }
            ValidateCare(care, plot.Id, plant.Crop, plant.PlantedDay);
            int required = TinyFarmGiants.Cycle(definitions.Crop(plant.Crop)).RequiredGrowth;
            if (plant.GrowthStage < required && care.Wet + care.Dry != today - plant.PlantedDay
                || plant.GrowthStage < care.Wet || plant.GrowthStage > care.Wet * 16)
            {
                throw new InvalidDataException("Giant growth disagrees with its care history.");
            }
        }
        foreach (ItemState item in state.Items)
        {
            if (item.Specimen is not GiantSpecimen specimen)
            {
                if (item.Id.Value.StartsWith("giant-", StringComparison.Ordinal))
                {
                    throw new InvalidDataException("Missing giant specimen data.");
                }
                continue;
            }
            if (specimen.Care is null || specimen.Care.Wet < 1 || specimen.Site.Value is null
                || !definitions.Crops.Any(crop => crop.Id == specimen.Crop)
                || specimen.Level < 1 || specimen.Level > TinyFarmFields.Level(state, specimen.Crop)
                || item.Id != TinyFarmGiants.Id(specimen.Care.Number)
                || item.Owner != TinyFarmIds.Player && item.Owner != TinyFarmIds.ShippingChest)
            {
                throw new InvalidDataException("Invalid giant specimen identity.");
            }
            ValidateCare(specimen.Care, specimen.Site, specimen.Crop, specimen.PlantedDay);
            CropDefinition crop = definitions.Crop(specimen.Crop);
            if (specimen.Grams != TinyFarmGiants.Grams(specimen.Crop, specimen.Care, specimen.Level)
                || item.Price != TinyFarmGiants.Value(definitions, crop, specimen.Level, specimen.Grams))
            {
                throw new InvalidDataException("Invalid giant weight or value.");
            }
        }

        TinyFarmFriendships.Validate(state, definitions);
        TinyFarmCommerce.Validate(state, definitions);
        TinyFarmFestival.Validate(state);
        TinyFarmLane.Validate(state);
        TinyFarmFerry.Validate(state);
        TinyFarmExchange.Validate(state, definitions);
        TinyFarmTable.Validate(state, definitions);
        TinyFarmGold.Validate(state);
        TinyFarmHarbour.Validate(state);
        TinyFarmGlass.Validate(state);
        TinyFarmFeast.Validate(state, definitions);
        TinyFarmCellar.Validate(state);
        TinyFarmBrewing.Validate(state);
        TinyFarmVine.Validate(state);
        TinyFarmVault.Validate(state);
        TinyFarmMaster.Validate(state);
        TinyFarmCircle.Validate(state);
        TinyFarmGrand.Validate(state, definitions);
        TinyFarmProvisioner.Validate(state);
        TinyFarmPasture.Validate(state);
        TinyFarmNursery.Validate(state);
        TinyFarmBarn.Validate(state);
        TinyFarmDairy.Validate(state);
        TinyFarmWild.Validate(state);
        TinyFarmNaturalist.Validate(state);
        TinyFarmWool.Validate(state);
        TinyFarmGuild.Validate(state);
        TinyFarmContests.Validate(state, definitions);
        FairProgress? fair = state.Slice?.Fair;
        if ((state.Version >= TinyFarmState.FairSaveVersion) != (fair is not null))
        {
            throw new InvalidDataException("Campaign and fair record disagree.");
        }
        if (fair is null)
        {
            return;
        }
        if (fair.DeliveryDay < 0 || fair.DeliveryDay > today || fair.Ribbons < 0 || fair.Ribbons > serial
            || (fair.Last is null) != (fair.Ribbons == 0)
            || fair.Display is ItemId id && !state.Items.Any(item => item.Id == id && item.Specimen?.Ship == false))
        {
            throw new InvalidDataException("Invalid fair display or request record.");
        }
        if (fair.Last is FairResult result)
        {
            GiantSpecimen entry = result.Entry;
            if (result.Day < 1 || result.Day > today || !TinyFarmEvents.Harvest.FallsOn(result.Day)
                || fair.Ribbons > 1 + (result.Day - 1) / TinyFarmCalendar.SeasonLength
                || entry?.Care is null || entry.Ship || entry.Site.Value is null || entry.Care.Wet < 1
                || !definitions.Crops.Any(row => row.Id == entry.Crop)
                || entry.Level < 1 || entry.Level > TinyFarmFields.Level(state, entry.Crop)
                || entry.Care.Wet + (long)entry.Care.Dry > result.Day - entry.PlantedDay)
            {
                throw new InvalidDataException("Invalid fair entry.");
            }
            ValidateCare(entry.Care, entry.Site, entry.Crop, entry.PlantedDay);
            FairScore score = TinyFarmFair.Judge(definitions, entry, result.Day);
            if (entry.Grams != TinyFarmGiants.Grams(entry.Crop, entry.Care, entry.Level)
                || result.Ribbon != score.Ribbon
                || result.Coins != TinyFarmGiants.Value(definitions, definitions.Crop(entry.Crop), entry.Level, entry.Grams) + score.Bonus)
            {
                throw new InvalidDataException("Invalid fair award.");
            }
        }

        void ValidateCare(GiantCare care, FarmPlotId site, CropId crop, int planted)
        {
            if (care.Number < 1 || care.Number > serial || !used.Add(care.Number)
                || planted < 1 || planted > today || care.Dry < 0 || care.Wet < 0
                || care.Wet + (long)care.Dry > today - planted
                || care.Variation != TinyFarmGiants.Variation(site, crop, planted, care.Number)
                || care.SoilTotal < -20 * care.Wet || care.SoilTotal > 13 * care.Wet
                || Math.Abs((long)care.SeasonTotal) > 6 * care.Wet || care.SeasonTotal % 6 != 0)
            {
                throw new InvalidDataException("Invalid giant care history.");
            }
        }
    }

    private static void ValidateFields(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        FarmProgress? fields = state.Slice?.Fields;
        if ((state.Version >= TinyFarmState.FieldSaveVersion) != (fields is not null))
        {
            throw new InvalidDataException("Field progression does not match the campaign.");
        }
        if (fields is null)
        {
            return;
        }
        var crops = definitions.Crops.Select(crop => crop.Id).ToHashSet();
        if (fields.Irrigation is < 0 or > 3 || fields.Irrigation > 0 && !TinyFarmSpring.IsRestored(state)
            || fields.Seeds is null || fields.Sites is null || state.Actor(TinyFarmIds.Player).Rpg is null
            || fields.Seeds.Any(line => line is null || !crops.Contains(line.Crop) || line.Level is < 2 or > 10)
            || fields.Seeds.Select(line => line.Crop).Distinct().Count() != fields.Seeds.Count)
        {
            throw new InvalidDataException("Invalid irrigation or seed registry.");
        }
        SceneDefinition farm = definitions.Scenes.Get(TinyFarmSceneIds.Farm);
        var sites = new HashSet<FarmPlotId> { TinyFarmIds.PlotOne, TinyFarmIds.PlotTwo };
        for (int y = 0; y < farm.Height; y++)
        {
            for (int x = 0; x < farm.Width; x++)
            {
                var tile = new GridPosition(x, y);
                if (TinyFarmCultivation.IsMeadow(farm, tile))
                {
                    sites.Add(TinyFarmCultivation.MeadowId(tile));
                }
            }
        }
        int day = TinyFarmCalendar.FarmDay(state.Minute);
        foreach (SoilSite site in fields.Sites)
        {
            if (site is null || !sites.Remove(site.Id) || site.Experience is < 0 or > 80
                || site.Health is < 0 or > 100 || site.Fertility is < 0 or > 100
                || site.Previous is null || site.Previous.Count != FarmPlotState.Capacity
                || site.Previous.Any(crop => crop.HasValue && !crops.Contains(crop.Value))
                || site.CompostDay < 0 || site.CompostDay > day
                || site.CloverUntil != 0 && (site.CloverUntil <= day || site.CloverUntil > day + 2
                    || !state.FarmPlots.Any(plot => plot.Id == site.Id && plot.Count == 0)))
            {
                throw new InvalidDataException("Invalid soil history or cover crop.");
            }
        }
    }

    internal static string RuntimeVersionFor(int gameVersion)
    {
        if (gameVersion >= TinyFarmState.FairSaveVersion)
        {
            return "tiny-farm-village@21";
        }
        if (gameVersion >= TinyFarmState.GiantSaveVersion)
        {
            return "tiny-farm-giants@20";
        }
        if (gameVersion >= TinyFarmState.FieldSaveVersion)
        {
            return "tiny-farm-fields@19";
        }
        if (gameVersion >= TinyFarmState.EconomySaveVersion)
        {
            return "tiny-farm-economy@18";
        }
        if (gameVersion >= TinyFarmState.CalendarSaveVersion)
        {
            return "tiny-farm-calendar@17";
        }
        if (gameVersion >= TinyFarmState.ContainerSaveVersion)
        {
            return "tiny-farm-containers@16";
        }
        if (gameVersion >= TinyFarmState.CraftingSaveVersion)
        {
            return "tiny-farm-crafting@15";
        }
        if (gameVersion >= TinyFarmState.RpgProfileSaveVersion)
        {
            return "tiny-farm-rpg-profile@14";
        }
        if (gameVersion >= TinyFarmState.AgentAuthoringSaveVersion)
        {
            return "tiny-farm-agents@13";
        }
        if (gameVersion >= TinyFarmState.EquipmentSaveVersion)
        {
            return "tiny-farm-equipment@12";
        }
        if (gameVersion >= TinyFarmState.SliceSaveVersion)
        {
            return "tiny-farm-slice-a@11";
        }
        if (gameVersion >= TinyFarmState.DungeonCombatSaveVersion)
        {
            return DungeonCombatRuntimeVersion;
        }
        if (gameVersion >= TinyFarmState.WoodcuttingSaveVersion)
        {
            return WoodcuttingRuntimeVersion;
        }
        if (gameVersion >= TinyFarmState.ForageSaveVersion)
        {
            return ForageRuntimeVersion;
        }
        if (gameVersion >= TinyFarmState.ItemActionSaveVersion)
        {
            return ItemActionRuntimeVersion;
        }
        if (gameVersion >= TinyFarmState.PlayerUiSaveVersion)
        {
            return PlayerUiRuntimeVersion;
        }
        if (gameVersion >= TinyFarmState.EnergySaveVersion)
        {
            return EnergyRuntimeVersion;
        }
        if (gameVersion >= TinyFarmState.ContinuousSceneSaveVersion)
        {
            return ContinuousSceneRuntimeVersion;
        }
        return gameVersion >= TinyFarmState.SceneSaveVersion ? SceneRuntimeVersion : RuntimeVersion;
    }

    private static byte[] WriteContainer(IReadOnlyList<SaveChunk> chunks)
    {
        string path = Path.Combine(Path.GetTempPath(), $"tinyfarm-{Guid.NewGuid():N}.save");
        try
        {
            SaveFile.Write(path, chunks);
            return File.ReadAllBytes(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static IReadOnlyList<SaveChunk> ReadContainer(byte[] bytes)
    {
        string path = Path.Combine(Path.GetTempPath(), $"tinyfarm-{Guid.NewGuid():N}.save");
        try
        {
            File.WriteAllBytes(path, bytes);
            return SaveFile.Read(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    internal sealed record WorldChunkModel(string RuntimeVersion, string DefinitionSetId, TinyFarmState Game);
}
