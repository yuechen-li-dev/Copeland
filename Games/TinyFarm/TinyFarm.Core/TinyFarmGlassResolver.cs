namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveGlass(TinyFarmState state, ActorState actor, IntentEnvelope envelope, GlassIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        if (!actor.IsPlayer || definitions is null || !TinyFarmGlass.Invited(state)
            || !Enum.IsDefined(intent.Crop) || intent.Day != day)
        {
            return Rejected(envelope, IntentReason.GlassUnavailable);
        }
        if (!TinyFarmGlass.AtHome(state))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }

        var garden = state.Slice!.Glass;
        if (intent.Action == GlassAction.Build && garden is null)
        {
            if (actor.Money < TinyFarmGlass.Construction)
            {
                return Rejected(envelope, IntentReason.InsufficientFunds);
            }
            state.Slice = state.Slice with { Glass = new GlassGarden(day) };
            ReplaceActor(state, actor with { Money = actor.Money - TinyFarmGlass.Construction });
            return Accepted(envelope, new GameEvent(GameEventKind.GlassChanged, actor.Id,
                Amount: -TinyFarmGlass.Construction, Day: day));
        }
        if (garden is null || !TinyFarmGlass.Open(state))
        {
            return Rejected(envelope, IntentReason.GlassUnavailable);
        }

        var crop = intent.Crop;
        var variety = TinyFarmGlass.Plants[(int)crop];
        var plant = garden.Plant(crop);
        var stage = TinyFarmGlass.Stage(state, crop);
        var tray = garden.Tray;
        IReadOnlyList<CookingRecipeInput> inputs = [];
        ProductId? output = null;
        int count = 0;
        switch (intent.Action)
        {
            case GlassAction.Plant when plant is null:
                garden = garden.Set(crop, new GlassPlant(day, day));
                break;
            case GlassAction.Sun when plant is not null && TinyFarmGlass.CanSun(state, crop):
                garden = garden.Set(crop, plant with { Light = plant.Light + 1 }) with { SunDay = day };
                break;
            case GlassAction.Tend when plant is not null && stage == GlassStage.Flowering:
                garden = garden.Set(crop, plant with { Tended = day });
                break;
            case GlassAction.SpecialCare when plant is not null && stage == GlassStage.Flowering:
                if (TinyFarmGlass.Treatments[(int)crop].Supply is ProductId supply)
                {
                    inputs = [new(supply, 1)];
                }
                garden = garden.Set(crop, plant with { Tended = day, Special = true });
                break;
            case GlassAction.Pick when plant is not null && stage == GlassStage.Ripe:
                output = variety.Raw;
                count = TinyFarmGlass.Yield(crop, plant);
                garden = garden.Set(crop, new GlassPlant(plant.Planted, day, Picks: plant.Picks + 1));
                break;
            case GlassAction.Prepare when tray is null:
                inputs = [new(variety.Raw, 1)];
                garden = garden with { Tray = new CuringTray(crop, day) };
                break;
            case GlassAction.Turn when tray?.Crop == crop && TinyFarmGlass.NeedsTurn(tray)
                && day >= TinyFarmGlass.TrayDue(tray):
                garden = garden with { Tray = tray with { Turned = day } };
                break;
            case GlassAction.Collect when tray?.Crop == crop && !TinyFarmGlass.NeedsTurn(tray)
                && day >= TinyFarmGlass.TrayDue(tray):
                var cure = TinyFarmGlass.Cures[(int)crop];
                output = cure.Output;
                count = cure.Count;
                garden = garden with { Tray = null };
                break;
            case GlassAction.Make:
                var recipe = TinyFarmGlass.Sweets[(int)crop];
                inputs = recipe.Ingredients;
                output = recipe.Output;
                count = 1;
                if (garden.FirstSweet == 0)
                {
                    garden = garden with { FirstSweet = day };
                }
                break;
            default:
                return Rejected(envelope, IntentReason.GlassUnavailable);
        }

        int cost = TinyFarmGlass.Spirit(intent.Action, crop);
        if (actor.Rpg is not { } profile || profile.SpiritCurrent < cost)
        {
            return Rejected(envelope, IntentReason.InsufficientSpirit);
        }
        if (inputs.Any(input => state.ProductCount(actor.Id, input.Product) < input.Count))
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        if (output is ProductId item && !CraftOutputFits(state, actor.Id, inputs, item, count))
        {
            return Rejected(envelope, IntentReason.InventoryFull);
        }

        foreach (var input in inputs)
        {
            SetProductCount(state, actor.Id, input.Product, state.ProductCount(actor.Id, input.Product) - input.Count);
        }
        if (output is ProductId product)
        {
            SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + count);
        }
        state.Slice = state.Slice with { Glass = garden };
        ReplaceActor(state, actor with { Rpg = profile with { SpiritCurrent = profile.SpiritCurrent - cost } });
        return Accepted(envelope, new GameEvent(GameEventKind.GlassChanged, actor.Id,
            Product: output ?? inputs.FirstOrDefault()?.Product, Amount: count, Day: day));
    }
}
