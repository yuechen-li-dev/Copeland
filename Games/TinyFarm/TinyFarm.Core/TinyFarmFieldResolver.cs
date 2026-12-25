namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private static void Practice(TinyFarmState state, ActorId id, int experience)
    {
        if (state.Slice?.Fields is null || id != TinyFarmIds.Player)
        {
            return;
        }
        ActorState actor = state.Actor(id);
        ReplaceActor(state, actor with { Rpg = TinyFarmCrafting.Award(actor.Rpg!, TinyFarmSkill.Farming, experience) });
    }

    private static void Sow(TinyFarmState state, FarmPlotId id, int cell, CropId crop)
    {
        if (state.Slice?.Fields is not FarmProgress fields)
        {
            return;
        }
        SoilSite site = fields.Soil(id).AfterSowing(cell, crop);
        CropId?[] previous = site.Previous.ToArray();
        previous[cell] = crop;
        state.Slice = state.Slice with { Fields = fields.Update(site with { Previous = previous }) };
    }

    private static void Pick(TinyFarmState state, ActorState actor, FarmPlotId id, FarmPlant plant)
    {
        if (state.Slice?.Fields is not FarmProgress fields || !plant.PlantedByPlayer)
        {
            return;
        }
        int fertility = plant.Crop == TinyFarmProvisioner.Soy ? 4 : -4;
        state.Slice = state.Slice with { Fields = fields.Update(fields.Soil(id).Adjust(fertility, 0, 1)) };
        Practice(state, actor.Id, 5);
    }

    private static void FinishCover(TinyFarmState state, int day)
    {
        if (state.Slice?.Fields is not FarmProgress fields)
        {
            return;
        }
        foreach (SoilSite site in fields.Sites)
        {
            if (site.CloverUntil == day)
            {
                fields = fields.Update(site.Adjust(40, 50, 12) with
                {
                    Previous = new CropId?[FarmPlotState.Capacity],
                    CloverUntil = 0
                });
            }
        }
        state.Slice = state.Slice with { Fields = fields };
    }

    private IntentResult ResolveField(TinyFarmState state, ActorState actor, IntentEnvelope envelope, FieldIntent intent)
    {
        if (!actor.IsPlayer || state.Slice?.Fields is not FarmProgress fields || actor.Rpg is null)
        {
            return Rejected(envelope, IntentReason.FieldUnavailable);
        }
        FieldQuote quote = TinyFarmFields.Quote(state, definitions!, intent);
        if (quote.Reason != IntentReason.None)
        {
            return Rejected(envelope, quote.Reason);
        }
        int day = GrowthDay(state);
        if (intent.Action >= FieldAction.Channel)
        {
            fields = fields with { Irrigation = fields.Irrigation + 1 };
            foreach (FarmPlotState plot in state.FarmPlots.ToArray())
            {
                if (plot.Anchor is GridPosition tile && TinyFarmFields.Supplied(tile, fields.Irrigation))
                {
                    ReplacePlot(state, plot with { WateredToday = true });
                }
            }
        }
        else
        {
            FarmPlotState bed = TinyFarmCultivation.Preview(state, Scenes).Bed!;
            SoilSite site = fields.Soil(bed.Id);
            switch (intent.Action)
            {
                case FieldAction.Compost:
                    if (state.Slice.Barn is { Grazing: { Compost: > 0 } land } barn)
                    {
                        state.Slice = state.Slice with
                        {
                            Barn = barn with
                            {
                                Grazing = land with { Compost = land.Compost - 1 },
                                Revision = checked(barn.Revision + 1)
                            }
                        };
                    }
                    fields = fields.Update(site.Adjust(32, 12, 0) with { CompostDay = day });
                    break;
                case FieldAction.Clover:
                    fields = fields.Update(site with { CloverUntil = day + 2 });
                    break;
                case FieldAction.Sickle:
                    FarmPlant plant = bed.PlantAt(quote.Cell)!;
                    ProductId packet = definitions!.Crop(plant.Crop).SeedItemId;
                    if (!CanAddProduct(state, actor.Id, packet, 1))
                    {
                        return Rejected(envelope, IntentReason.InventoryFull);
                    }
                    SetProductCount(state, actor.Id, packet, state.ProductCount(actor.Id, packet) + 1);
                    ReplacePlot(state, bed.WithPlant(quote.Cell, null));
                    fields = fields.Register(plant.Crop, plant.SeedLevel + 1).Update(site.Adjust(-4, 0, 1));
                    break;
            }
        }
        state.Slice = state.Slice with { Fields = fields };
        ReplaceActor(state, actor with
        {
            Money = actor.Money - quote.Price,
            Rpg = actor.Rpg with { SpiritCurrent = actor.Rpg.SpiritCurrent - quote.Spirit }
        });
        if (intent.Action == FieldAction.Sickle)
        {
            Practice(state, actor.Id, 5);
        }
        return Accepted(envelope, new GameEvent(GameEventKind.FieldTended, actor.Id));
    }

    private IntentResult ResolveCharge(TinyFarmState state, ActorState actor, IntentEnvelope envelope, ChargeIntent intent)
    {
        if (!actor.IsPlayer || state.Slice?.Fields is null || actor.Rpg is null || intent.Tier is not (1 or 2))
        {
            return Rejected(envelope, IntentReason.FieldUnavailable);
        }
        int rank = TinyFarmFields.Skill(state).Rank;
        if (rank < (intent.Tier == 1 ? 1 : 3))
        {
            return Rejected(envelope, IntentReason.FieldUnavailable);
        }
        FarmPlotState[] targets = TinyFarmFields.Targets(state, Scenes, intent.Tier).ToArray();
        if (targets.Length == 0)
        {
            return Rejected(envelope, IntentReason.NoToolTargets);
        }
        int cost = TinyFarmFields.ChargeCost(intent.Tier, rank, state.Slice.Commerce?.Forged == true);
        if (actor.Rpg.SpiritCurrent < cost)
        {
            return Rejected(envelope, IntentReason.InsufficientSpirit);
        }
        ReplaceActor(state, actor with { Rpg = actor.Rpg with { SpiritCurrent = actor.Rpg.SpiritCurrent - cost } });
        bool hoe = state.SelectedHotbarSlot == TinyFarmCultivation.HoeSlot;
        foreach (FarmPlotState bed in targets)
        {
            if (hoe)
            {
                bool wet = TinyFarmCalendar.AutoWater(state, bed, GrowthDay(state));
                state.MutableFarmPlots.Add(bed with { WateredToday = wet });
            }
            else
            {
                ReplacePlot(state, bed with { WateredToday = true });
            }
        }
        if (!hoe)
        {
            Practice(state, actor.Id, targets.Length * 2);
        }
        return Accepted(envelope, new GameEvent(GameEventKind.ToolCharged, actor.Id, Amount: targets.Length));
    }
}
