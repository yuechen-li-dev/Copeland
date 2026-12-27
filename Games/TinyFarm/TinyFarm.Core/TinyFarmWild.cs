using static TinyFarm.Core.WildSeason;

namespace TinyFarm.Core;

[Flags]
public enum WildSeason
{
    Spring = 1,
    Summer = 2,
    Autumn = 4,
    Winter = 8,
    All = Spring | Summer | Autumn | Winter
}

public sealed record WildPatch(ItemDefinition Item, ForageNodeDefinition Node, ActorId Favourite,
    WildSeason Seasons, int Moisture, int MaxHeat)
{
    public bool GrowsIn(FarmSeason season) => (Seasons & (WildSeason)(1 << (int)season)) != 0;
}

/// <summary>Walking and hunting share the same clearing and harvest state. Only the basket brings a hog.</summary>
public static class TinyFarmWild
{
    public const string Prefix = "tinyfarm-into-the-green-w1;";
    public static readonly SceneId Glade = new("bramble-glade");

    public static readonly IReadOnlyList<WildPatch> Patches =
    [
        Patch(TinyFarmSceneIds.Riverside, 7, 7, "watercress", "Watercress", 1, TinyFarmIds.Elias, All, 2),
        Patch(TinyFarmSceneIds.Riverside, 2, 3, "wild-garlic", "Wild garlic", 1, TinyFarmFestival.Bram, Spring | Autumn | Winter, 1),
        Patch(TinyFarmSceneIds.Riverside, 2, 7, "sorrel", "Sorrel", 1, TinyFarmIds.Mara, Spring | Summer | Autumn, 2, maxHeat: 23),
        Patch(TinyFarmSceneIds.Riverside, 6, 3, "fiddlehead", "Fiddlehead", 2, TinyFarmIds.Sela, Spring, 2),
        Patch(Glade, 4, 6, "wild-strawberry", "Wild strawberry", 2, TinyFarmIds.Mara, Spring | Summer, 1, new(1, 3)),
        Patch(Glade, 11, 6, "blackberry", "Blackberry", 2, TinyFarmIds.Sela, Summer | Autumn, 0, new(1, 3)),
        Patch(Glade, 5, 3, "elderflower", "Elderflower", 1, TinyFarmFestival.Nell, Spring | Summer, 1, maxHeat: 23),
        Patch(Glade, 10, 3, "wild-thyme", "Wild thyme", 1, TinyFarmFestival.Bram, All, 0),
        Patch(TinyFarmWoodland.Wood, 6, 5, "porcini", "Porcini", 3, TinyFarmFestival.Bram, Summer | Autumn, 3, maxHeat: 21),
        Patch(TinyFarmWoodland.Wood, 3, 4, "oyster-mushroom", "Oyster mushroom", 2, TinyFarmIds.Mara, All, 1, maxHeat: 22),
        Patch(TinyFarmWoodland.Wood, 12, 4, "morel", "Morel", 3, TinyFarmFestival.Ada, Spring, 4),
        Patch(TinyFarmWoodland.Wood, 10, 7, "hazelnut", "Hazelnut", 2, TinyFarmFestival.Nell, Autumn | Winter, 0, new(1, 4))
    ];

    private static WildPatch Patch(SceneId scene, int x, int y, string id, string name, int price,
        ActorId favourite, WildSeason seasons, int moisture, TinyFarmFoodEffect? food = null, int maxHeat = 30)
    {
        var item = new ItemDefinition(new ProductId(id), name, 0, price, food);
        var position = ScenePosition.FromGrid(new GridPosition(x, y));
        return new WildPatch(item, new ForageNodeDefinition(new("patch-" + id), scene, position, item.Id, 1),
            favourite, seasons, moisture, maxHeat);
    }

    public static bool Enabled(TinyFarmState state) =>
        state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool OnFoot(TinyFarmState state) => state.Slice?.WoodWalk == true;

    public static WildPatch? Find(ForageNodeId id) => Patches.FirstOrDefault(p => p.Node.Id == id);

    // Old saves only know whether today's pick was spent. Never grant a second pick on import.
    public static void Initialise(TinyFarmState state)
    {
        if (Enabled(state))
        {
            Refresh(state, TinyFarmCalendar.FarmDay(state.Minute), importing: true);
        }
    }

    internal static void Refresh(TinyFarmState state, int day, bool importing = false)
    {
        for (int i = 0; i < state.ForageNodes.Count; i++)
        {
            var node = state.ForageNodes[i];
            if (Find(node.Id) is not { } patch)
            {
                continue;
            }
            int pressure = Math.Max(0, node.Pressure - 1);
            if (importing)
            {
                pressure = node.Availability == ForageNodeAvailability.Depleted ? WildGrowth.PickCost : 0;
            }
            var growth = WildGrowth.At(patch, day, pressure);
            state.MutableForageNodes[i] = new ForageNodeState(node.Id, growth.Availability, pressure);
        }
    }

    public static void Validate(TinyFarmState state)
    {
        foreach (var node in state.ForageNodes)
        {
            if (node.Pressure is < 0 or > WildGrowth.MaxPressure
                || node.Pressure > 0 && (!Enabled(state) || Find(node.Id) is null)
                || node.Pressure >= WildGrowth.PickCost && node.Availability != ForageNodeAvailability.Depleted)
            {
                throw new InvalidDataException($"Invalid harvest pressure at {node.Id.Value}.");
            }
        }
        if (OnFoot(state) && state.CurrentScene != TinyFarmWoodland.Wood)
        {
            throw new InvalidDataException("The woodland walking route ends at the clearing.");
        }
        if ((OnFoot(state) || state.CurrentScene == Glade) &&
            (!Enabled(state) || !TinyFarmSupper.IsRequested(state)))
        {
            throw new InvalidDataException("The riverside trail is closed.");
        }
    }
}
