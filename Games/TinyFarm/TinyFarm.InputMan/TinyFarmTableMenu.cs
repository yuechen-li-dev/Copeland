using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public bool ShowTable => TinyFarmTable.Enabled(State) && TinyFarmKitchen.Open(State);
    public CropId TableCrop { get; private set; } = TinyFarmExchange.Potato;
    public TableAction? ConfirmStyle { get; private set; }
    public TableLine TableLine => TinyFarmTable.Line(State, TableCrop);
    public bool SecondCrop => TinyFarmExchange.Known(State, TinyFarmExchange.Tomato);

    public TableAction? TableStep
    {
        get
        {
            var line = TableLine;
            if (TinyFarmExchange.Entry(State, TableCrop).First == 0)
            {
                return null;
            }
            if (line.Tasted == 0)
            {
                return TableAction.Taste;
            }
            if (line.Batch == 0 && line.Tasted < TinyFarmCommerce.Today(State)
                && TinyFarmTable.Learned(State, Definitions, TableCrop) > 0)
            {
                return TableAction.First;
            }
            return TinyFarmTable.ReadyForSeed(State, Definitions, TableCrop) ? TableAction.Share : null;
        }
    }

    private void HandleTable(AlmanacButton button)
    {
        if (button is AlmanacButton.Previous or AlmanacButton.Next)
        {
            if (ConfirmStyle.HasValue)
            {
                ConfirmStyle = ConfirmStyle == TableAction.First ? TableAction.Second : TableAction.First;
            }
            else if (SecondCrop)
            {
                TableCrop = TableCrop == TinyFarmExchange.Potato ? TinyFarmExchange.Tomato : TinyFarmExchange.Potato;
            }
            return;
        }
        if (button is not (AlmanacButton.Primary or AlmanacButton.Alternative) || TableStep is not { } action)
        {
            return;
        }
        if (action == TableAction.First)
        {
            if (ConfirmStyle is null)
            {
                ConfirmStyle = button == AlmanacButton.Primary ? TableAction.First : TableAction.Second;
                return;
            }
            if (button == AlmanacButton.Alternative)
            {
                ConfirmStyle = null;
                return;
            }
            action = ConfirmStyle.Value;
        }
        var intent = new TableIntent(TableCrop, action, TinyFarmCommerce.Today(State));
        var result = Execute(intent).Results[0];
        ConfirmStyle = null;
        if (result.Status != IntentResultStatus.Accepted)
        {
            AlmanacNotice = result.Reason switch
            {
                IntentReason.TargetAbsent => "Stand beside Bram. Check C for his rounds.",
                IntentReason.GiftAlreadyOffered => "Bram has had a gift today. Try tomorrow.",
                IntentReason.MissingIngredient => "Bring the required goods in your bag.",
                IntentReason.StoreClosed when action == TableAction.Share => "Visit Sela at the open General Store.",
                _ => "Visit the Copper Kettle while Bram is serving. Try noon outside fair days."
            };
            return;
        }
        AlmanacNotice = action switch
        {
            TableAction.Taste => "Bram has your sample. Come back after a night's rest.",
            TableAction.Share => "Sela labels the packet with your farm's name. Look for it tomorrow.",
            _ => "Bram sets aside two portions for tomorrow's service. Check M for the new dish."
        };
        Status = AlmanacNotice;
    }
}
