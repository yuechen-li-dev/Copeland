using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum PastureButton
{
    Mend, BuyGate, Roof, BuyRoof, Adopt, Rename, Protein, Grain, Balanced,
    Tend, Collect, Previous, Next, SaveName, CancelName
}

public sealed partial class TinyFarmGame
{
    public int BirdIndex { get; private set; }
    public string? AnimalDraft { get; private set; }
    public bool NamingAnimal => (Screen is TinyFarmScreen.Pasture or TinyFarmScreen.Barn or TinyFarmScreen.Wool) && AnimalDraft is not null;
    public string PastureNotice { get; private set; } = "";
    public PastureButton PastureFocus { get; private set; }

    private PastureButton[] PastureChoices => State.Slice?.Pasture switch
    {
        null => [],
        { Gate: 0 } => [PastureButton.Mend, PastureButton.BuyGate],
        { Coop: 0 } => [PastureButton.Roof, PastureButton.BuyRoof],
        _ => [PastureButton.Tend, PastureButton.Collect, PastureButton.Rename, PastureButton.Protein,
            PastureButton.Grain, PastureButton.Balanced, PastureButton.Adopt]
    };

    private string? CoopNews()
    {
        if (State.Slice?.Pasture is not { Coop: > 0 } yard)
        {
            return null;
        }
        string eggs = yard.Eggs == 1 ? "1 egg" : $"{yard.Eggs} eggs";
        if (State.Slice.Barn is { } barn)
        {
            int day = TinyFarmCommerce.Today(State);
            int milk = barn.Herd.Sum(animal => animal.Yield(day));
            var tomorrow = TinyFarmGrazing.Dawn(barn, day + 1);
            var refill = tomorrow.Herd.Where(animal => !animal.Fed).Select(animal => animal.Name).ToList();
            if (yard.Feed.Count < yard.Flock.Count)
            {
                refill.Add("coop");
            }
            string note = refill.Count > 0 ? "Refill   " + string.Join(", ", refill) : "Fed through tomorrow";
            return $"Pasture   /   {eggs}   /   {milk} milk ready   /   {note}";
        }
        if (yard.Flock.Any(bird => bird.Morning == HenMorning.Hungry))
        {
            return $"A hungry peep from the pasture.   /   Refill the feeder with milled soy or maize.   /   {eggs}";
        }
        if (yard.Flock.Any(bird => bird.Morning == HenMorning.Cold))
        {
            return "Frost on the coop.   /   Tend young hens today to help them lay tomorrow.";
        }
        if (yard.Flock.Any(bird => bird.Eggs == TinyFarmPasture.NestSize))
        {
            return $"One nest is full!   /   {eggs} waiting in the pasture.";
        }
        string feed = yard.Feed.Count < yard.Flock.Count ? "Refill before bed" : $"{yard.Feed.Count} feed left";
        return $"Old Pasture   /   {eggs} in the coop   /   {feed}";
    }

    private bool TryOpenPasture()
    {
        if (!TinyFarmPasture.Enabled(State))
        {
            return false;
        }
        var yard = State.Slice!.Pasture;
        if (State.CurrentScene == TinyFarmPasture.Meadow)
        {
            var target = TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes);
            if (target?.SceneObject?.Value == "pasture-exit"
                || target?.SceneObject?.Value is "barn-path" or "wool-path" or "common-path" && yard is { Coop: > 0 })
            {
                return false;
            }
        }
        else if (yard is { Gate: > 0 } || !TinyFarmPasture.AtGate(State, Definitions))
        {
            return false;
        }
        if (yard is null)
        {
            int delivered = State.Slice.Wagon?.Lifetime ?? 0;
            Status = delivered >= TinyFarmProvisioner.Target
                ? "Hilda will be here tomorrow with a hinge for the gate."
                : $"Old gate   /   Barter feed at Hilda's Salt & Cleaver   /   {delivered} of {TinyFarmProvisioner.Target} portions";
            return true;
        }
        Remark = null;
        AnimalDraft = null;
        BirdIndex = 0;
        PastureNotice = "";
        PastureFocus = PastureChoices[0];
        uiFlow.Push(TinyFarmScreen.Pasture);
        return true;
    }

    private void HandlePastureInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            UsePasture(input.WasPressed(GameControls.UiLeft) ? PastureButton.Previous : PastureButton.Next);
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            var choices = PastureChoices;
            int step = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            int index = Array.IndexOf(choices, PastureFocus);
            PastureFocus = choices[(index + step + choices.Length) % choices.Length];
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UsePasture(PastureFocus);
        }
    }

    private void UsePasture(PastureButton button)
    {
        if (State.Slice?.Pasture is not { } yard)
        {
            return;
        }
        int count = yard.Flock.Count;
        if (NamingAnimal)
        {
            if (button == PastureButton.CancelName)
            {
                AnimalDraft = null;
                PastureNotice = "";
                return;
            }
            if (button != PastureButton.SaveName)
            {
                return;
            }
            AnimalDraft = AnimalDraft!.Trim();
            if (!TinyFarmPasture.ValidName(AnimalDraft) || yard.Flock.Any(other =>
                string.Equals(other.Name, AnimalDraft, StringComparison.OrdinalIgnoreCase)))
            {
                PastureNotice = "Pick a new name with at least one letter. Each bird knows her own name.";
                return;
            }
        }
        else if (count > 0 && button is PastureButton.Next or PastureButton.Previous)
        {
            int step = button == PastureButton.Next ? 1 : -1;
            BirdIndex = (BirdIndex + step + count) % count;
            PastureNotice = "";
            return;
        }
        else if (!PastureChoices.Contains(button))
        {
            return;
        }
        else if (button == PastureButton.Rename)
        {
            AnimalDraft = "";
            PastureNotice = "";
            return;
        }

        int today = TinyFarmCommerce.Today(State);
        var bird = yard.Flock.ElementAtOrDefault(BirdIndex);
        var action = button switch
        {
            PastureButton.Mend => PastureAction.Mend,
            PastureButton.BuyGate => PastureAction.BuyGate,
            PastureButton.Roof => PastureAction.Roof,
            PastureButton.BuyRoof => PastureAction.BuyRoof,
            PastureButton.SaveName => PastureAction.Name,
            PastureButton.Tend => PastureAction.Tend,
            PastureButton.Collect => PastureAction.Collect,
            PastureButton.Adopt => PastureAction.Adopt,
            _ => PastureAction.Feed
        };
        Ration ration = button switch
        {
            PastureButton.Grain => Ration.Grain,
            PastureButton.Balanced => Ration.Balanced,
            _ => Ration.Protein
        };
        var intent = new PastureIntent(action, today, yard.Revision, BirdIndex, ration, AnimalDraft);
        var result = Execute(intent).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            PastureNotice = result.Reason switch
            {
                IntentReason.InventoryFull => "Make room in your bag. The eggs are safe in the nest.",
                IntentReason.InsufficientFunds => "You need a few more coins.",
                IntentReason.MissingIngredient when action == PastureAction.Feed => "Mill soybeans for protein feed or maize for grain.",
                IntentReason.MissingIngredient => "Bring one wood from the farm or buy the boards here.",
                _ when action == PastureAction.Tend => $"{bird!.Name} has had her cuddle today.",
                _ when action == PastureAction.Adopt => "All three roosts are taken.",
                _ when action == PastureAction.Collect => "This nest is empty.",
                _ => "The feeder is full."
            };
            return;
        }
        if (action is PastureAction.Mend or PastureAction.BuyGate)
        {
            uiFlow.Back();
            Status = "The old bell rings again.   /   E   Step through to the pasture.";
            return;
        }
        if (action == PastureAction.Adopt)
        {
            BirdIndex = count;
        }
        AnimalDraft = null;
        var current = State.Slice!.Pasture!.Flock[BirdIndex];
        PastureFocus = action == PastureAction.Feed ? button : PastureButton.Tend;
        PastureNotice = action switch
        {
            PastureAction.Roof or PastureAction.BuyRoof => "Pip is home! Hilda left four portions in the feeder.",
            PastureAction.Adopt => $"{current.Name} hops down from Hilda's basket. Remember her share of breakfast.",
            PastureAction.Name => $"{current.Name} it is! She tilts her head at the sound.",
            PastureAction.Tend => $"{current.Name} settles against your sleeve. Trust   {current.Trust} / 10",
            PastureAction.Feed => $"One portion of {ration.ToString().ToLowerInvariant()} feed added for the flock.",
            _ when bird!.Eggs == 1 => $"One egg from {current.Name}. Try a fresh omelette at the stove.",
            _ => $"{bird.Eggs} eggs from {current.Name}. Try a fresh omelette at the stove."
        };
        Status = PastureNotice;
    }
}
