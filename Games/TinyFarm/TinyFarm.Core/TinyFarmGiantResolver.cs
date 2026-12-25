namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveBreedGiant(TinyFarmState state, ActorState actor, IntentEnvelope envelope, BreedGiantIntent intent)
    {
        CropDefinition? crop = definitions?.Crops.SingleOrDefault(row => row.Id == intent.Crop);
        if (!actor.IsPlayer || crop is null || !TinyFarmExchange.Known(state, intent.Crop))
        {
            return Rejected(envelope, IntentReason.UnknownCrop);
        }
        IntentReason reason = TinyFarmGiants.CanBreed(state, crop);
        if (reason != IntentReason.None)
        {
            return Rejected(envelope, reason);
        }
        ProductId seed = TinyFarmGiants.Seed(crop.Id);
        int remaining = state.ProductCount(actor.Id, crop.SeedItemId) - FarmPlotState.Capacity;
        SetProductCount(state, actor.Id, crop.SeedItemId, remaining);
        SetProductCount(state, actor.Id, seed, state.ProductCount(actor.Id, seed) + 1);
        TinyFarmRpgProfile profile = actor.Rpg!;
        ReplaceActor(state, actor with { Rpg = profile with { SpiritCurrent = profile.SpiritCurrent - TinyFarmGiants.SpiritCost } });
        return Accepted(envelope, new GameEvent(GameEventKind.GiantSeedBred, actor.Id, Crop: crop.Id, Product: seed, Amount: 1));
    }

    private IntentResult ResolveSowGiant(TinyFarmState state, ActorState actor, IntentEnvelope envelope, SowGiantIntent intent)
    {
        if (!actor.IsPlayer || !TinyFarmExchange.Known(state, intent.Crop)
            || definitions?.Crops.Any(row => row.Id == intent.Crop) != true)
        {
            return Rejected(envelope, IntentReason.UnknownCrop);
        }
        FarmPlotState? plot = state.FarmPlots.SingleOrDefault(row => row.Id == intent.Plot);
        IntentReason reason = TinyFarmGiants.CanSow(state, plot, intent.Crop);
        if (reason != IntentReason.None || plot is null)
        {
            return Rejected(envelope, reason);
        }
        if (TinyFarmCultivation.Preview(state, Scenes).Bed?.Id != plot.Id)
        {
            return Rejected(envelope, IntentReason.NotAdjacent);
        }
        TinyFarmSliceState slice = state.Slice!;
        FarmProgress fields = slice.Fields!;
        SoilSite soil = TinyFarmGiants.Prepare(fields.Soil(plot.Id), intent.Crop);
        int serial = checked(slice.GiantSerial + 1);
        int day = GrowthDay(state);
        int variation = TinyFarmGiants.Variation(plot.Id, intent.Crop, day, serial);
        int level = TinyFarmFields.Level(state, intent.Crop);
        ProductId seed = TinyFarmGiants.Seed(intent.Crop);
        SetProductCount(state, actor.Id, seed, state.ProductCount(actor.Id, seed) - 1);
        state.Slice = slice with { Fields = fields.Update(soil), GiantSerial = serial };
        ReplacePlot(state, plot.WithPlant(0, new FarmPlant(intent.Crop, day, 0, true, SeedLevel: level)) with
        {
            Giant = new GiantCare(serial, variation),
            WateredToday = plot.WateredToday || TinyFarmCalendar.AutoWater(state, plot, day)
        });
        Practice(state, actor.Id, 4);
        if (state.Facts.Contains(WorldFact.SupperRequested))
        {
            AddFact(state, WorldFact.SupperSeedPlanted);
        }
        return Accepted(envelope, new GameEvent(GameEventKind.CropPlanted, actor.Id, Crop: intent.Crop, Plot: plot.Id));
    }

    private IntentResult HarvestGiant(TinyFarmState state, ActorState actor, IntentEnvelope envelope,
        FarmPlotState bed, FarmPlant plant, GiantCare care)
    {
        if (!actor.IsPlayer)
        {
            return Rejected(envelope, IntentReason.ItemNotOwned);
        }
        CropDefinition crop = definitions!.Crop(plant.Crop);
        int grams = TinyFarmGiants.Grams(plant.Crop, care, plant.SeedLevel);
        var specimen = new GiantSpecimen(plant.Crop, bed.Id, plant.SeedLevel, plant.PlantedDay, care, grams);
        ItemId id = TinyFarmGiants.Id(care.Number);
        string name = $"Giant {crop.Id.Value} #{care.Number}";
        int price = TinyFarmGiants.Value(definitions, crop, plant.SeedLevel, grams);
        state.MutableItems.Add(new ItemState(id, name, price, null, actor.Id, Specimen: specimen));
        AddInventoryItem(state, actor.Id, id);
        ReplacePlot(state, bed.WithPlant(0, null) with { Giant = null });
        FarmProgress fields = state.Slice!.Fields!;
        int fertility = crop.Id == TinyFarmProvisioner.Soy ? 16 : -16;
        SoilSite soil = fields.Soil(bed.Id).Adjust(fertility, 0, 4);
        state.Slice = state.Slice with { OwnHarvest = true, Fields = fields.Update(soil) };
        TinyFarmExchange.RecordHarvest(state, crop.Id);
        Practice(state, actor.Id, 20);
        AddFact(state, WorldFact.FirstCropHarvested);
        return Accepted(envelope, new GameEvent(GameEventKind.GiantHarvested, actor.Id,
            Item: id, Crop: plant.Crop, Plot: bed.Id, Amount: grams));
    }

    private static IntentResult ResolveMarkSpecimen(TinyFarmState state, ActorState actor,
        IntentEnvelope envelope, MarkSpecimenIntent intent)
    {
        ItemState? item = FindItem(state, intent.Item);
        if (!actor.IsPlayer || state.CurrentScene != TinyFarmSceneIds.Farm || item?.Specimen is not GiantSpecimen specimen
            || item.Owner != actor.Id && item.Owner != TinyFarmIds.ShippingChest)
        {
            return Rejected(envelope, IntentReason.ItemNotOwned);
        }
        if (intent.Ship && state.Slice?.Fair?.Display == intent.Item)
        {
            return Rejected(envelope, IntentReason.SpecimenDisplayed);
        }
        ReplaceItem(state, item with { Specimen = specimen with { Ship = intent.Ship } });
        return Accepted(envelope, new GameEvent(GameEventKind.SpecimenMarked, actor.Id, Item: intent.Item));
    }
}
