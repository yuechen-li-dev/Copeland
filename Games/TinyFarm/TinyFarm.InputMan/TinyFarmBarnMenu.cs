using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum BarnButton
{
    Cow, Goat, Welcome, Brush, Milk, Rename, Protein, Grain, Balanced, SaveName, CancelName
}

public sealed partial class TinyFarmGame
{
    private static readonly BarnButton[] StallChoices =
    [
        BarnButton.Brush, BarnButton.Milk, BarnButton.Rename,
        BarnButton.Protein, BarnButton.Grain, BarnButton.Balanced
    ];

    public DairyKind Stall { get; private set; }
    public DairyAnimal? BarnAnimal => TinyFarmBarn.Find(State, Stall);
    public BarnButton BarnFocus { get; private set; }
    public string BarnNotice { get; private set; } = "";

    private bool TryOpenBarn()
    {
        if (State.CurrentScene != TinyFarmBarn.Yard || !TinyFarmBarn.Enabled(State))
        {
            return false;
        }
        var target = TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes);
        if (target?.SceneObject?.Value == "barn-exit")
        {
            return false;
        }
        Remark = null;
        AnimalDraft = null;
        PaddockBook = false;
        SelectStall(State.Slice?.Barn?.Herd[0].Kind ?? DairyKind.Cow);
        uiFlow.Push(TinyFarmScreen.Barn);
        return true;
    }

    private void SelectStall(DairyKind kind)
    {
        Stall = kind;
        BarnNotice = "";
        BarnFocus = BarnAnimal is null ? BarnButton.Welcome : BarnButton.Brush;
    }

    private void HandleBarnInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.Kitchen))
        {
            UseGrazing(GrazingButton.Book);
            return;
        }
        if (PaddockBook)
        {
            HandleGrazingInput(input);
            return;
        }
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            SelectStall(Stall == DairyKind.Cow ? DairyKind.Goat : DairyKind.Cow);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseBarn(BarnFocus);
        }
        else if (BarnAnimal is not null && (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown)))
        {
            int step = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            int index = Array.IndexOf(StallChoices, BarnFocus);
            BarnFocus = StallChoices[(index + step + StallChoices.Length) % StallChoices.Length];
        }
    }

    private void UseBarn(BarnButton button)
    {
        var animal = BarnAnimal;
        if (NamingAnimal)
        {
            if (button == BarnButton.CancelName)
            {
                AnimalDraft = null;
                BarnNotice = "";
                return;
            }
            if (button != BarnButton.SaveName)
            {
                return;
            }
            AnimalDraft = AnimalDraft!.Trim();
            if (!TinyFarmPasture.ValidName(AnimalDraft) || State.Slice!.Barn!.Herd.Any(other =>
                string.Equals(other.Name, AnimalDraft, StringComparison.OrdinalIgnoreCase)))
            {
                BarnNotice = "Choose a different name with at least one letter.";
                return;
            }
        }
        else if (button is BarnButton.Cow or BarnButton.Goat)
        {
            SelectStall(button == BarnButton.Cow ? DairyKind.Cow : DairyKind.Goat);
            return;
        }
        else if (animal is null)
        {
            if (button != BarnButton.Welcome || !TinyFarmBarn.Ready(State))
            {
                BarnNotice = "Hilda will bring the timber once a hen has laid her first egg.";
                return;
            }
        }
        else if (button == BarnButton.Rename)
        {
            AnimalDraft = "";
            BarnNotice = "";
            return;
        }
        else if (!StallChoices.Contains(button))
        {
            return;
        }

        var action = button switch
        {
            BarnButton.Welcome => BarnAction.Welcome,
            BarnButton.SaveName => BarnAction.Name,
            BarnButton.Brush => BarnAction.Brush,
            BarnButton.Milk => BarnAction.Milk,
            _ => BarnAction.Feed
        };
        var ration = button switch
        {
            BarnButton.Grain => Ration.Grain,
            BarnButton.Balanced => Ration.Balanced,
            _ => Ration.Protein
        };
        int day = TinyFarmCommerce.Today(State);
        int revision = State.Slice?.Barn?.Revision ?? 0;
        var result = Execute(new BarnIntent(action, Stall, day, revision, ration, AnimalDraft)).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            BarnNotice = result.Reason switch
            {
                IntentReason.InsufficientFunds => "Short on coins. Ship eggs or a cooked breakfast and collect at 09:00.",
                IntentReason.InventoryFull => "Make room in your bag. The whole milking will wait for you.",
                IntentReason.MissingIngredient => "Mill soybeans for protein or maize for grain. Mill both for balanced feed.",
                _ when action == BarnAction.Brush => $"{animal!.Name} has a shiny coat already. Come back tomorrow.",
                _ when action == BarnAction.Feed => "The rack is full. One portion comes out at each dawn.",
                _ when animal is { Adult: false } => "Still growing. Milk comes the morning after she grows up.",
                _ => "No milk ready. Keep the rack stocked for dawn."
            };
            return;
        }

        AnimalDraft = null;
        var current = BarnAnimal!;
        BarnFocus = action switch
        {
            BarnAction.Feed => button,
            BarnAction.Brush when current.MilkDay > 0 => BarnButton.Milk,
            _ => BarnButton.Brush
        };
        BarnNotice = action switch
        {
            BarnAction.Welcome => $"{current.Name} steps down from the wagon. There are eight breakfasts in her rack.",
            BarnAction.Name => $"A new brass tag for {current.Name}.",
            BarnAction.Brush when Stall == DairyKind.Goat => $"{current.Name} nudges the brush back into your hand.",
            BarnAction.Brush => $"{current.Name} leans into the brush and closes her eyes.",
            BarnAction.Feed => $"{ration} feed added to {current.Name}'s rack. One portion per dawn.",
            BarnAction.Milk when TinyFarmDairy.Enabled(State) =>
                $"Milk x{result.Events[0].Amount} from {current.Name}. TAB then Y for the dairy pots downstairs.",
            _ => $"Milk x{result.Events[0].Amount} from {current.Name}. Try baked custard with a fresh egg."
        };
        Status = BarnNotice;
    }
}
