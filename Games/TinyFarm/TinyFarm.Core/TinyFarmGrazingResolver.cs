namespace TinyFarm.Core;

public static class PaddockWork
{
    public static string? Blocked(TinyFarmState state, GrazingIntent intent)
    {
        if (!TinyFarmGrazing.Enabled(state) || state.Slice?.Barn is not { } barn
            || intent.Day != TinyFarmCommerce.Today(state) || intent.Revision != barn.Revision
            || !Enum.IsDefined(intent.Action) || !Enum.IsDefined(intent.Side) || !Enum.IsDefined(intent.Crop))
        {
            return "Check the herd and date again.";
        }
        if (intent.Action == GrazingAction.Divide)
        {
            return barn.Grazing is null ? null : "The fences are already in place.";
        }
        if (barn.Grazing is not { } land)
        {
            return "Divide the barnyard first.";
        }
        var plot = land.Get(intent.Side);
        return intent.Action switch
        {
            GrazingAction.Sow when plot.Portions != 0 => "Cut the standing forage or let the herd finish it first.",
            GrazingAction.Sow when plot.Crop == intent.Crop => "The roots are alive. Close the gate to let them regrow.",
            GrazingAction.Cut when plot.Portions == 0 => "Wait for forage to grow on a resting morning.",
            GrazingAction.Cut when land.Hay == TinyFarmGrazing.SiloSize => "The silo is full. Leave this forage standing.",
            GrazingAction.Cut when TinyFarmCalendar.Date(intent.Day).Season == FarmSeason.Winter
                && plot.Crop != ForageCrop.WinterRye => "Only winter rye can be cut in the snow.",
            GrazingAction.Open when plot.Crop is null => "Sow this paddock before opening its gate.",
            GrazingAction.Compost when land.ReadyDay > 0 => $"The heap is curing until {TinyFarmCalendar.Date(land.ReadyDay)}.",
            GrazingAction.Compost when land.Compost == TinyFarmGrazing.CompostLimit => "Use some finished compost first.",
            GrazingAction.Compost when land.Manure < TinyFarmGrazing.CompostCost => "Four manure make one batch. Each fed animal leaves one at dawn.",
            GrazingAction.Spread when land.Compost == 0 => "Start a heap with four manure. It cures in two dawns.",
            GrazingAction.Spread when plot.Soil == 100 => "The soil is already at full strength.",
            _ => null
        };
    }

    internal static GrazingProgress Apply(BarnProgress barn, GrazingIntent intent)
    {
        if (intent.Action == GrazingAction.Divide)
        {
            return new GrazingProgress(intent.Day, new Paddock(ForageCrop.Grass, 6), new Paddock());
        }
        var land = barn.Grazing!;
        var plot = land.Get(intent.Side);
        switch (intent.Action)
        {
            case GrazingAction.Sow:
                return land.Set(intent.Side, plot with { Crop = intent.Crop });
            case GrazingAction.Cut:
                int cut = Math.Min(plot.Portions, TinyFarmGrazing.SiloSize - land.Hay);
                var stubble = plot with { Portions = plot.Portions - cut, Soil = Math.Max(0, plot.Soil - 10) };
                return land.Set(intent.Side, stubble) with { Hay = land.Hay + cut };
            case GrazingAction.Open:
                var mode = intent.Side == PaddockSide.West ? GrazingMode.West : GrazingMode.East;
                return land with { Mode = mode };
            case GrazingAction.Close:
                return land with { Mode = GrazingMode.Closed };
            case GrazingAction.Rotate:
                return land with { Mode = GrazingMode.Rotate, Next = intent.Side };
            case GrazingAction.Feeder:
                var feeder = land.Feeder switch
                {
                    SiloMode.Hold => SiloMode.Auto,
                    SiloMode.Auto => SiloMode.Winter,
                    _ => SiloMode.Hold
                };
                return land with { Feeder = feeder };
            case GrazingAction.Compost:
                return land with { Manure = land.Manure - TinyFarmGrazing.CompostCost, ReadyDay = intent.Day + 2 };
            case GrazingAction.Spread:
                var improved = plot with { Soil = Math.Min(100, plot.Soil + 36) };
                return land.Set(intent.Side, improved) with { Compost = land.Compost - 1 };
            default:
                throw new ArgumentOutOfRangeException(nameof(intent));
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveGrazing(TinyFarmState state, ActorState actor, IntentEnvelope envelope, GrazingIntent intent)
    {
        if (state.CurrentScene != TinyFarmBarn.Yard)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        if (!actor.IsPlayer || PaddockWork.Blocked(state, intent) is not null)
        {
            return Rejected(envelope, IntentReason.GrazingUnavailable);
        }
        var barn = state.Slice!.Barn!;
        var land = PaddockWork.Apply(barn, intent);
        state.Slice = state.Slice with
        {
            Barn = barn with { Grazing = land, Revision = checked(barn.Revision + 1) }
        };
        int hay = land.Hay - (barn.Grazing?.Hay ?? 0);
        return Accepted(envelope, new GameEvent(GameEventKind.GrazingChanged, actor.Id, Day: intent.Day, Amount: hay));
    }
}
