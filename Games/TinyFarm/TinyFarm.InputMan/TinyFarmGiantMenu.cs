using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum GiantChoice { Breed, Sow, Previous, Next, Mark }

public sealed partial class TinyFarmGame
{
    private int giantRow;
    private int specimenIndex;

    public CropDefinition GiantCrop => Definitions.Crops.Single(crop => crop.Seasons?.ArtRow == giantRow);
    public int GiantOffset => Math.Clamp(giantRow - 4, 0, Math.Max(0, KnownCropCount - 8));
    public IEnumerable<CropDefinition> GiantRows => Definitions.Crops
        .Where(crop => TinyFarmExchange.Known(State, crop.Id))
        .OrderBy(crop => crop.Seasons!.ArtRow).Skip(GiantOffset).Take(8);

    public GiantChoice GiantFocus { get; private set; }
    public string GiantNotice { get; private set; } = "";

    public ItemState[] Specimens(CropId crop)
    {
        return State.Items.Where(item => item.Specimen?.Crop == crop)
            .OrderByDescending(item => item.Specimen!.Care.Number).ToArray();
    }

    public ItemState? SelectedSpecimen => Specimens(GiantCrop.Id).ElementAtOrDefault(specimenIndex);

    private void OpenGiants()
    {
        FarmPlotState? bed = FieldBed;
        CropId crop = Packet.Id;
        if (bed?.Giant is not null)
        {
            crop = bed.Crop!.Value;
        }
        else if (bed is not null && bed.Count == 0)
        {
            GiantSpecimen? last = State.Items.Select(item => item.Specimen)
                .Where(prize => prize?.Site == bed.Id)
                .MaxBy(prize => prize!.Care.Number);
            if (last is not null && State.ProductCount(TinyFarmIds.Player, TinyFarmGiants.Seed(crop)) == 0)
            {
                crop = last.Crop;
            }
        }
        SelectGiant(crop);
        uiFlow.Push(TinyFarmScreen.Giants);
    }

    private void SelectGiant(CropId crop)
    {
        if (!TinyFarmExchange.Known(State, crop))
        {
            return;
        }
        giantRow = Definitions.Crop(crop).Seasons!.ArtRow;
        specimenIndex = 0;
        GiantNotice = "";
        GiantFocus = State.ProductCount(TinyFarmIds.Player, TinyFarmGiants.Seed(crop)) > 0
            ? GiantChoice.Sow : GiantChoice.Breed;
    }

    private void HandleGiantInput(InputFrame input)
    {
        int count = KnownCropCount;
        if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int step = input.WasPressed(GameControls.UiDown) ? 1 : -1;
            int row = (giantRow + count + step) % count;
            SelectGiant(Definitions.Crops.Single(crop => crop.Seasons?.ArtRow == row).Id);
        }
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            int step = input.WasPressed(GameControls.UiRight) ? 1 : -1;
            int choices = SelectedSpecimen is null ? 2 : 5;
            GiantFocus = (GiantChoice)(((int)GiantFocus + choices + step) % choices);
            GiantNotice = "";
        }
        if (input.WasPressed(GameControls.UiConfirm))
        {
            HandleGiantMessage(new TinyFarmMenuMessage.GiantAction(GiantFocus));
        }
    }

    private void HandleGiantMessage(TinyFarmMenuMessage message)
    {
        if (message is TinyFarmMenuMessage.GiantCrop selected)
        {
            SelectGiant(selected.Crop);
            return;
        }
        if (message is not TinyFarmMenuMessage.GiantAction action)
        {
            return;
        }
        GiantFocus = action.Choice;
        GiantNotice = "";
        switch (action.Choice)
        {
            case GiantChoice.Breed:
                if (ShowGiantRequirement(TinyFarmGiants.CanBreed(State, GiantCrop)))
                {
                    return;
                }
                Execute(new BreedGiantIntent(GiantCrop.Id));
                GiantFocus = GiantChoice.Sow;
                break;
            case GiantChoice.Sow:
                FarmPlotState? bed = FieldBed;
                if (ShowGiantRequirement(TinyFarmGiants.CanSow(State, bed, GiantCrop.Id)) || bed is null)
                {
                    return;
                }
                Execute(new SowGiantIntent(bed.Id, GiantCrop.Id));
                break;
            case GiantChoice.Previous:
            case GiantChoice.Next:
                int count = Specimens(GiantCrop.Id).Length;
                if (count > 0)
                {
                    int step = action.Choice == GiantChoice.Next ? 1 : -1;
                    specimenIndex = (specimenIndex + count + step) % count;
                }
                return;
            case GiantChoice.Mark when SelectedSpecimen is ItemState item:
                if (State.Slice?.Fair?.Display == item.Id)
                {
                    GiantNotice = "On display. Open H and take it down before marking for sale.";
                    return;
                }
                Execute(new MarkSpecimenIntent(item.Id, !item.Specimen!.Ship));
                break;
            default:
                return;
        }
        GiantNotice = Status;
    }

    private bool ShowGiantRequirement(IntentReason reason)
    {
        GiantNotice = reason switch
        {
            IntentReason.None => "",
            IntentReason.GiantLocked => "Reach Farming 1 by tending regular crops.",
            IntentReason.MissingIngredient => "Bring four matching packets. Sela sells a set in the chest catalogue.",
            IntentReason.InventoryFull => "Make room for one giant seed in your pockets.",
            IntentReason.InsufficientSpirit => "Breeding needs 3 SP. Eat or sleep first.",
            IntentReason.ItemNotOwned => "Breed a giant seed or withdraw one from the chest.",
            IntentReason.SoilResting => "Clover is restoring this bed. Check F for the return date.",
            _ => "Face a tilled bed with all four spots empty."
        };
        return reason != IntentReason.None;
    }
}
