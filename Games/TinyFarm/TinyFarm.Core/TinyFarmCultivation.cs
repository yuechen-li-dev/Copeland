using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public sealed record FarmPlant(CropId Crop, int PlantedDay, int GrowthStage, bool PlantedByPlayer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Harvests = 0,
    int SeedLevel = 1);

// The original save fields are the north-west plant. Keep that wire format and the
// single-plant milestone simulations intact. Gameplay addresses all plants by cell.
public sealed record FarmPlotState(
    FarmPlotId Id, LocationId Location, CropId? Crop, int? PlantedDay, int GrowthStage, bool WateredToday,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool PlantedByPlayer = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GridPosition? Anchor = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FarmPlant? NorthEast = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FarmPlant? SouthWest = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FarmPlant? SouthEast = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Harvests = 0,
    int SeedLevel = 1,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GiantCare? Giant = null)
{
    public const int Capacity = 4;

    public FarmPlant? PlantAt(int cell) => cell switch
    {
        0 => Crop is CropId crop ? new FarmPlant(crop, PlantedDay ?? 0, GrowthStage, PlantedByPlayer, Harvests, SeedLevel) : null,
        1 => NorthEast,
        2 => SouthWest,
        3 => SouthEast,
        _ => throw new ArgumentOutOfRangeException(nameof(cell))
    };

    public FarmPlotState WithPlant(int cell, FarmPlant? plant) => cell switch
    {
        0 => this with
        {
            Crop = plant?.Crop,
            PlantedDay = plant?.PlantedDay,
            GrowthStage = plant?.GrowthStage ?? 0,
            PlantedByPlayer = plant?.PlantedByPlayer ?? false,
            Harvests = plant?.Harvests ?? 0,
            SeedLevel = plant?.SeedLevel ?? 1
        },
        1 => this with { NorthEast = plant },
        2 => this with { SouthWest = plant },
        3 => this with { SouthEast = plant },
        _ => throw new ArgumentOutOfRangeException(nameof(cell))
    };

    [JsonIgnore]
    public int Count => (Crop is null ? 0 : 1) + (NorthEast is null ? 0 : 1)
        + (SouthWest is null ? 0 : 1) + (SouthEast is null ? 0 : 1);

    public IEnumerable<FarmPlant> Plants()
    {
        for (int cell = 0; cell < Capacity; cell++)
        {
            if (PlantAt(cell) is FarmPlant plant)
            {
                yield return plant;
            }
        }
    }

    public int FirstEmpty()
    {
        if (Giant is not null)
        {
            return -1;
        }
        for (int cell = 0; cell < Capacity; cell++)
        {
            if (PlantAt(cell) is null)
            {
                return cell;
            }
        }
        return -1;
    }

    public int FirstRipe(TinyFarmDefinitions definitions)
    {
        for (int cell = 0; cell < Capacity; cell++)
        {
            if (PlantAt(cell) is FarmPlant plant && plant.GrowthStage >= GrowthCrop(definitions, plant).RequiredGrowth)
            {
                return cell;
            }
        }
        return -1;
    }

    public CropDefinition GrowthCrop(TinyFarmDefinitions definitions, FarmPlant plant)
    {
        CropDefinition crop = definitions.Crop(plant.Crop);
        return Giant is null ? crop : TinyFarmGiants.Cycle(crop);
    }

    public GridPosition Position(SceneDefinition farm)
    {
        if (Anchor is GridPosition tile)
        {
            return tile;
        }
        SceneLayoutRow row = farm.Layout.Single(row => farm.Object(row.ObjectId).SemanticReference == Id.Value);
        return new GridPosition(row.X, row.Y);
    }
}

public enum HoeAction { Till, Lift, Occupied, Blocked }

public readonly record struct HoePreview(GridPosition Tile, HoeAction Action, FarmPlotState? Bed = null);

public static class TinyFarmCultivation
{
    public const int HoeSlot = 2;

    public static bool HasSpringWater(TinyFarmState state, FarmPlotState bed)
    {
        return TinyFarmSpring.IsRestored(state) && (bed.Anchor is not GridPosition tile
            || TinyFarmFields.Supplied(tile, state.Slice?.Fields?.Irrigation ?? 0));
    }

    // Leave the road, doorstep, spring path and a clear approach along each edge.
    public static bool IsMeadow(SceneDefinition scene, GridPosition tile)
    {
        bool south = tile.X is >= 5 and <= 12 && tile.Y is >= 8 and <= 10;
        bool west = tile.X is >= 1 and <= 3 && tile.Y is >= 5 and <= 9;
        return scene.Id == TinyFarmSceneIds.Farm && (south || west)
            && TinyFarmScenes.IsInBounds(scene, tile) && !scene.Layout.Any(row => row.Contains(tile));
    }

    public static FarmPlotId MeadowId(GridPosition tile) => new($"bed-{tile.X}-{tile.Y}");

    public static GridPosition FacingTile(ActorSceneState player)
    {
        GridPosition here = player.Position;
        return player.Facing switch
        {
            ActorFacing.Up => here with { Y = here.Y - 1 },
            ActorFacing.Down => here with { Y = here.Y + 1 },
            ActorFacing.Left => here with { X = here.X - 1 },
            _ => here with { X = here.X + 1 }
        };
    }

    public static HoePreview Preview(TinyFarmState state, TinyFarmSceneCatalog scenes)
    {
        ActorSceneState player = state.ActorScene(TinyFarmIds.Player);
        return PreviewAt(state, scenes, FacingTile(player));
    }

    public static HoePreview PreviewAt(TinyFarmState state, TinyFarmSceneCatalog scenes, GridPosition tile)
    {
        ActorSceneState player = state.ActorScene(TinyFarmIds.Player);
        if (state.Slice is null || player.Scene != TinyFarmSceneIds.Farm)
        {
            return new HoePreview(tile, HoeAction.Blocked);
        }
        SceneDefinition farm = scenes.Get(player.Scene);
        FarmPlotState? bed = state.FarmPlots.FirstOrDefault(plot => plot.Position(farm) == tile);
        if (bed is not null)
        {
            return new HoePreview(tile, bed.Count == 0 && !TinyFarmFields.Covered(state, bed.Id) ? HoeAction.Lift : HoeAction.Occupied, bed);
        }
        if (state.ActorScenes.Any(actor => actor.Scene == player.Scene && actor.Position == tile)
            || state.Items.Any(item => item.GroundScene == player.Scene && item.GroundPosition?.Tile == tile))
        {
            return new HoePreview(tile, HoeAction.Blocked);
        }
        SceneLayoutRow? site = farm.Layout.FirstOrDefault(row => row.Contains(tile)
            && farm.Object(row.ObjectId).Kind == SceneObjectKind.Plot);
        if (site is not null)
        {
            var id = new FarmPlotId(farm.Object(site.ObjectId).SemanticReference!);
            bed = new FarmPlotState(id, TinyFarmIds.Farmhouse, null, null, 0, false);
        }
        else if (IsMeadow(farm, tile))
        {
            bed = new FarmPlotState(MeadowId(tile), TinyFarmIds.Farmhouse, null, null, 0, false, Anchor: tile);
        }
        return new HoePreview(tile, bed is null ? HoeAction.Blocked : HoeAction.Till, bed);
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveHoe(TinyFarmState state, ActorState actor, IntentEnvelope envelope)
    {
        HoePreview preview = TinyFarmCultivation.Preview(state, Scenes);
        switch (preview.Action)
        {
            case HoeAction.Lift:
                state.MutableFarmPlots.Remove(preview.Bed!);
                return Accepted(envelope, new GameEvent(GameEventKind.BedLifted, actor.Id, Plot: preview.Bed!.Id));
            case HoeAction.Till:
                bool wet = state.Version >= TinyFarmState.CalendarSaveVersion
                    && TinyFarmCalendar.AutoWater(state, preview.Bed!, GrowthDay(state));
                state.MutableFarmPlots.Add(preview.Bed! with { WateredToday = wet });
                return Accepted(envelope, new GameEvent(GameEventKind.BedTilled, actor.Id, Plot: preview.Bed!.Id));
            case HoeAction.Occupied:
                return Rejected(envelope, TinyFarmFields.Covered(state, preview.Bed!.Id)
                    ? IntentReason.SoilResting : IntentReason.PlotOccupied);
            default:
                return Rejected(envelope, IntentReason.UncultivableGround);
        }
    }
}
