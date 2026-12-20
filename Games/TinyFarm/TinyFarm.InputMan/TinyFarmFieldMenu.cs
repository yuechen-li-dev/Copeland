using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public int FieldSelection { get; private set; }
    public string FieldNotice { get; private set; } = "";
    public FarmPlotState? FieldBed => TinyFarmCultivation.Preview(State, Definitions.Scenes).Bed;
    public double ChargeSeconds { get; private set; }
    public int ChargeTier => ChargeSeconds >= 1 && TinyFarmFields.Skill(State).Rank >= 3 ? 2 : 1;

    private bool HandleFieldControls(InputFrame input)
    {
        if (State.Slice?.Fields is null || State.CurrentScene != TinyFarmSceneIds.Farm)
        {
            ChargeSeconds = 0;
            return false;
        }
        if (input.WasPressed(GameControls.Fields))
        {
            FieldNotice = "";
            FieldSelection = 0;
            uiFlow.Push(TinyFarmScreen.Fields);
            return true;
        }
        if (input.IsDown(GameControls.Charge))
        {
            if (TinyFarmFields.Skill(State).Rank == 0 || State.SelectedHotbarSlot is not (1 or 2))
            {
                Status = "Reach Farming 1, then hold G with 1 to water or 2 to till.";
                return true;
            }
            ChargeSeconds += input.DeltaTimeSeconds;
            return true;
        }
        if (ChargeSeconds > 0)
        {
            if (ChargeSeconds >= .45)
            {
                Execute(new ChargeIntent(ChargeTier));
            }
            else
            {
                Status = "Hold G until the row lights up, then release.";
            }
            ChargeSeconds = 0;
            return true;
        }
        return false;
    }

    private void HandleFieldMenu(InputFrame input)
    {
        int index = FieldSelection;
        if (input.WasPressed(GameControls.UiRight))
        {
            index = (index + 1) % 6;
        }
        if (input.WasPressed(GameControls.UiLeft))
        {
            index = (index + 5) % 6;
        }
        if (input.WasPressed(GameControls.UiDown) || input.WasPressed(GameControls.UiUp))
        {
            index = (index + 3) % 6;
        }
        if (index != FieldSelection)
        {
            FieldSelection = index;
            FieldNotice = "";
        }
        if (input.WasPressed(GameControls.UiConfirm))
        {
            ApplyField((FieldAction)index);
        }
    }

    public FieldIntent FieldChoice(FieldAction action)
    {
        int? cell = FieldBed is FarmPlotState bed ? SelectedCell(bed.Id) : null;
        return new FieldIntent(action, cell);
    }

    private void ApplyField(FieldAction action)
    {
        FieldSelection = (int)action;
        FieldIntent intent = FieldChoice(action);
        FieldQuote quote = TinyFarmFields.Quote(State, Definitions, intent);
        if (quote.Reason != IntentReason.None)
        {
            FieldNotice = quote.Hint;
            return;
        }
        Execute(intent);
        FieldNotice = Status;
    }

    private string SpringWaterHint() => State.Slice?.Fields?.Irrigation switch
    {
        0 => "The spring waters the fence beds. Press F on the farm to extend it.",
        1 => "The channel wets three beds south of the road. Blue dots show its reach with the hoe.",
        2 => "The waterwheel covers the south. Water the west meadow by hand.",
        3 => "The reservoir keeps every bed watered.",
        _ => "The spring waters the two fence beds. Water your meadow beds by hand."
    };

    private static string FieldFeedback(FieldAction action) => action switch
    {
        FieldAction.Sickle => "Seed saved. Sela upgraded all packets of this crop.",
        FieldAction.Compost => "Compost spread. Use again tomorrow.",
        FieldAction.Clover => "Clover sown. Leave the bed to rest for two dawns.",
        _ => $"{action} built. Spring water is flowing."
    };
}
