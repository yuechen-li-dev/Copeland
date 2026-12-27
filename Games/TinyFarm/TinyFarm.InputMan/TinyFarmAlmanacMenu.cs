using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum AlmanacButton { Open, Exchange, Crops, Letters, Table, Fields, Previous, Next, Primary, Alternative, Guide, Index }

public sealed partial class TinyFarmGame
{
    private int offerIndex;
    private int pageIndex;
    private int bedIndex = -1;

    public int BedNumber => bedIndex + 1;
    public int AlmanacBeds => State.CurrentScene == TinyFarmSceneIds.Farm && TinyFarmGold.Wave(State) > 0
        ? State.FarmPlots.Count : 0;

    public FarmPlotState? InspectedBed => AlmanacPage == AlmanacButton.Fields && bedIndex >= 0 && bedIndex < AlmanacBeds
        ? State.FarmPlots[bedIndex] : null;
    public AlmanacButton AlmanacPage { get; private set; }
    public string AlmanacNotice { get; private set; } = "";
    public CropDefinition Offer => TinyFarmExchange.LocalCrops(Definitions)[offerIndex];
    public CropDefinition AlmanacCrop => Definitions.Crops.Single(row => row.Seasons?.ArtRow == pageIndex);

    public bool ShowGold => TinyFarmGold.Enabled(State) && TinyFarmExchange.Known(State, TinyFarmExchange.Tomato);

    public IEnumerable<AlmanacButton> AlmanacTabs()
    {
        yield return AlmanacButton.Exchange;
        yield return AlmanacButton.Crops;
        yield return AlmanacButton.Letters;
        if (ShowTable)
        {
            yield return AlmanacButton.Table;
        }
        if (ShowGold)
        {
            yield return AlmanacButton.Fields;
        }
        if (TinyFarmWild.Enabled(State))
        {
            yield return AlmanacButton.Guide;
        }
    }

    public ExchangeAction? AlmanacAction
    {
        get
        {
            if (AlmanacPage == AlmanacButton.Fields)
            {
                return InspectedBed is null && TinyFarmGold.Wave(State) < TinyFarmGold.Trials.Count
                    ? ExchangeAction.Trial : null;
            }
            if (AlmanacPage is AlmanacButton.Table or AlmanacButton.Guide)
            {
                return null;
            }
            if (AlmanacPage == AlmanacButton.Crops)
            {
                if (!TinyFarmExchange.Imported(AlmanacCrop.Id))
                {
                    return null;
                }
                return TinyFarmExchange.NeedsStock(State, AlmanacCrop) ? ExchangeAction.Replace : ExchangeAction.SaveSeed;
            }
            if (AlmanacPage == AlmanacButton.Letters && State.Slice?.Exchange?.Letter is not null)
            {
                return null;
            }
            if (State.Slice?.Exchange?.Pending is not null)
            {
                return ExchangeAction.Collect;
            }
            if (AlmanacPage == AlmanacButton.Letters)
            {
                return null;
            }
            return TinyFarmExchange.Known(State, TinyFarmExchange.Potato) ? ExchangeAction.Send : ExchangeAction.Meet;
        }
    }

    private void OpenAlmanac()
    {
        Remark = null;
        AlmanacNotice = "";
        var local = TinyFarmExchange.LocalCrops(Definitions);
        offerIndex = Array.FindIndex(local, crop => State.ProductCount(TinyFarmIds.Player, crop.SeedItemId) > 0);
        offerIndex = Math.Max(0, offerIndex);
        pageIndex = Packet.Seasons!.ArtRow;
        bedIndex = -1;
        if (AlmanacBeds > 0 && FieldBed is { } bed)
        {
            for (int i = 0; i < AlmanacBeds; i++)
            {
                if (State.FarmPlots[i].Id == bed.Id)
                {
                    bedIndex = i;
                    break;
                }
            }
        }
        TableCrop = Packet.Id == TinyFarmExchange.Tomato ? TinyFarmExchange.Tomato : TinyFarmExchange.Potato;
        ConfirmStyle = null;
        AlmanacPage = State.CurrentScene == TinyFarmFerry.Landing ? AlmanacButton.Exchange : AlmanacButton.Crops;
        GuideIndex = 0;
        if (TinyFarmWild.Enabled(State) && (State.CurrentScene == TinyFarmWild.Glade
            || State.CurrentScene == TinyFarmSceneIds.Riverside || State.CurrentScene == TinyFarmWoodland.Wood))
        {
            AlmanacPage = AlmanacButton.Guide;
            GuideIndex = PendingPage();
        }
        uiFlow.Push(TinyFarmScreen.Almanac);
    }

    private void HandleAlmanacInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            var tabs = AlmanacTabs().ToArray();
            int step = input.WasPressed(GameControls.UiLeft) ? -1 : 1;
            int index = Array.IndexOf(tabs, AlmanacPage);
            ReadAlmanac(tabs[(index + step + tabs.Length) % tabs.Length]);
        }
        else if (AlmanacPage == AlmanacButton.Guide && input.WasPressed(GameControls.Kitchen))
        {
            ReadAlmanac(AlmanacButton.Alternative);
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            ReadAlmanac(input.WasPressed(GameControls.UiUp) ? AlmanacButton.Previous : AlmanacButton.Next);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            ReadAlmanac(AlmanacButton.Primary);
        }
    }

    private void ReadAlmanac(AlmanacButton button)
    {
        AlmanacNotice = "";
        if (AlmanacTabs().Contains(button))
        {
            ConfirmStyle = null;
            AlmanacPage = button;
        }
        else if (AlmanacPage == AlmanacButton.Guide)
        {
            HandleGuide(button);
        }
        else if (AlmanacPage == AlmanacButton.Table)
        {
            HandleTable(button);
        }
        else if (button is AlmanacButton.Previous or AlmanacButton.Next)
        {
            int step = button == AlmanacButton.Next ? 1 : -1;
            if (AlmanacPage == AlmanacButton.Fields)
            {
                // Page zero is Amaru's letter. The remaining pages follow the beds.
                int count = AlmanacBeds + 1;
                bedIndex = (BedNumber + step + count) % count - 1;
            }
            else if (AlmanacPage == AlmanacButton.Crops)
            {
                pageIndex = (pageIndex + step + KnownCropCount) % KnownCropCount;
            }
            else if (AlmanacAction == ExchangeAction.Send)
            {
                int count = TinyFarmExchange.LocalCrops(Definitions).Length;
                offerIndex = (offerIndex + step + count) % count;
            }
        }
        else if (button == AlmanacButton.Primary && AlmanacAction is ExchangeAction action)
        {
            ExchangeSeeds(action);
        }
    }

    private void ExchangeSeeds(ExchangeAction action)
    {
        var crop = action switch
        {
            ExchangeAction.Trial => TinyFarmGold.Crops[TinyFarmGold.Trials[TinyFarmGold.Wave(State)].Start].Id,
            ExchangeAction.Meet => TinyFarmExchange.Potato,
            ExchangeAction.Collect => State.Slice!.Exchange!.Pending!.ReturnCrop,
            ExchangeAction.Send => Offer.Id,
            _ => AlmanacCrop.Id
        };
        var intent = new SeedExchangeIntent(action, crop, TinyFarmCommerce.Today(State));
        var result = Execute(intent).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            AlmanacNotice = result.Reason switch
            {
                IntentReason.InventoryFull => "Make space in your bag. Your packet can wait.",
                IntentReason.WrongLocation => "Walk to the foot of the pier at Willow Landing.",
                IntentReason.MissingIngredient when action == ExchangeAction.Send => "Pick a seed you have in your bag.",
                IntentReason.MissingIngredient => "Bring a ripe harvest in your bag.",
                _ when action == ExchangeAction.Send => "The next crew can carry your seed.",
                _ when action == ExchangeAction.Collect => "The letter is still on the water.",
                _ => "Try when Amaru next comes ashore."
            };
            return;
        }
        if (action != ExchangeAction.Send)
        {
            pageIndex = Definitions.Crop(crop).Seasons!.ArtRow;
        }
        if (action == ExchangeAction.Collect)
        {
            AlmanacPage = AlmanacButton.Letters;
        }
        AlmanacNotice = action switch
        {
            ExchangeAction.Trial => "Two of each seed and four extra bag slots. Read Crops for growing notes.",
            ExchangeAction.Meet => "Three seed potatoes tucked into your bag. Read Crops for planting notes.",
            ExchangeAction.Send => $"One {crop.Value} seed sent. The next ferry brings a letter.",
            ExchangeAction.Collect => $"Two {crop.Value} seeds received. Your new line is selected for planting.",
            ExchangeAction.Replace => "One seed from Amaru's reserve. Keep a little of your harvest for next time.",
            _ => $"Saved {result.Events[0].Amount} for planting. Press K at a watered bed."
        };
        Status = AlmanacNotice;
    }
}
