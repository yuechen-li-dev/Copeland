using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum GrazingButton
{
    Book, Divide, West, East, Seed, Sow, Cut, Open, Rotate, Close, Feeder, Compost, Spread
}

public sealed partial class TinyFarmGame
{
    private static readonly GrazingButton[] GrazingChoices =
    [
        GrazingButton.Seed, GrazingButton.Sow, GrazingButton.Cut,
        GrazingButton.Open, GrazingButton.Rotate, GrazingButton.Close,
        GrazingButton.Feeder, GrazingButton.Compost, GrazingButton.Spread
    ];

    public bool PaddockBook { get; private set; }
    public PaddockSide PaddockSelection { get; private set; }
    public ForageCrop ForageSelection { get; private set; }
    public GrazingButton GrazingFocus { get; private set; }
    public string GrazingNotice { get; private set; } = "";

    private void HandleGrazingInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiConfirm))
        {
            UseGrazing(GrazingFocus);
        }
        else if (State.Slice?.Barn?.Grazing is not null)
        {
            if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
            {
                UseGrazing(PaddockSelection == PaddockSide.West ? GrazingButton.East : GrazingButton.West);
            }
            else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
            {
                int step = input.WasPressed(GameControls.UiUp) ? -1 : 1;
                int index = Array.IndexOf(GrazingChoices, GrazingFocus);
                GrazingFocus = GrazingChoices[(index + step + GrazingChoices.Length) % GrazingChoices.Length];
                GrazingNotice = "";
            }
        }
    }

    private void UseGrazing(GrazingButton button)
    {
        if (NamingAnimal || !TinyFarmGrazing.Enabled(State) || State.Slice?.Barn is not { } barn)
        {
            return;
        }
        if (button == GrazingButton.Book)
        {
            PaddockBook = !PaddockBook;
            PaddockSelection = PaddockSide.West;
            ForageSelection = ForageCrop.Clover;
            GrazingFocus = barn.Grazing is null ? GrazingButton.Divide : GrazingButton.Seed;
            GrazingNotice = "";
            BarnNotice = "";
            return;
        }
        if (!PaddockBook)
        {
            return;
        }
        if (button is GrazingButton.West or GrazingButton.East)
        {
            PaddockSelection = button == GrazingButton.West ? PaddockSide.West : PaddockSide.East;
            GrazingNotice = "";
            return;
        }
        GrazingFocus = button;
        if (button == GrazingButton.Seed)
        {
            int count = Enum.GetValues<ForageCrop>().Length;
            ForageSelection = (ForageCrop)(((int)ForageSelection + 1) % count);
            GrazingNotice = "";
            return;
        }
        var action = button switch
        {
            GrazingButton.Divide => GrazingAction.Divide,
            GrazingButton.Sow => GrazingAction.Sow,
            GrazingButton.Cut => GrazingAction.Cut,
            GrazingButton.Open => GrazingAction.Open,
            GrazingButton.Rotate => GrazingAction.Rotate,
            GrazingButton.Close => GrazingAction.Close,
            GrazingButton.Feeder => GrazingAction.Feeder,
            GrazingButton.Compost => GrazingAction.Compost,
            GrazingButton.Spread => GrazingAction.Spread,
            _ => throw new ArgumentOutOfRangeException(nameof(button))
        };
        int day = TinyFarmCommerce.Today(State);
        var intent = new GrazingIntent(action, day, barn.Revision, PaddockSelection, ForageSelection);
        if (PaddockWork.Blocked(State, intent) is string reason)
        {
            GrazingNotice = reason;
            return;
        }
        var result = Execute(intent).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            GrazingNotice = "Check the paddocks again.";
            return;
        }
        var land = State.Slice!.Barn!.Grazing!;
        if (action == GrazingAction.Divide)
        {
            PaddockSelection = PaddockSide.East;
            GrazingFocus = GrazingButton.Sow;
        }
        GrazingNotice = action switch
        {
            GrazingAction.Divide => "The west grass is ready. Sow clover on the east side, then start rotation.",
            GrazingAction.Sow => $"{TinyFarmGrazing.Profile(ForageSelection).Name} sown. It grows at dawn when rested.",
            GrazingAction.Cut => $"+{result.Events[0].Amount} hay stored. Cutting costs 10 soil. Let the roots regrow or sow a new crop.",
            GrazingAction.Open => $"{PaddockSelection} gate chosen for dawn. The other paddock rests.",
            GrazingAction.Close => "Both sides rest tomorrow. Leave meals in the racks or turn on the silo.",
            GrazingAction.Rotate => $"Rotate from {PaddockSelection}. Alternate each dawn, taking the fuller side if short.",
            GrazingAction.Feeder when land.Feeder == SiloMode.Auto => "Auto hay fills gaps year round, after grazing and rack meals.",
            GrazingAction.Feeder when land.Feeder == SiloMode.Winter => "Hay reserved for winter. Racks cover shortages until then.",
            GrazingAction.Feeder => "Silo closed. All hay stays in storage.",
            GrazingAction.Compost => $"Heap turned. One compost ready on {TinyFarmCalendar.Date(land.ReadyDay)}.",
            _ => $"Compost spread on the {PaddockSelection} paddock. Soil now {land.Get(PaddockSelection).Soil}/100."
        };
        Status = GrazingNotice;
    }
}
