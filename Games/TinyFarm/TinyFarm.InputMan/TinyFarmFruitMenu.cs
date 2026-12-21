using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public Fruit SelectedFruit { get; private set; }
    public CellarButton FruitMode { get; private set; }

    private bool AtPress => State.CurrentScene == TinyFarmBrewing.Room
        && State.ActorScene(TinyFarmIds.Player).Position is { X: >= 1 and <= 3, Y: 4 or 5 };

    private Fruit? NearbyTree
    {
        get
        {
            if (State.CurrentScene != TinyFarmVine.Room)
            {
                return null;
            }
            var pos = State.ActorScene(TinyFarmIds.Player).Position;
            for (int i = 0; i < TinyFarmVine.Sites; i++)
            {
                if (Math.Abs(pos.X - TinyFarmVine.Column(i)) <= 1 && Math.Abs(pos.Y - TinyFarmVine.Row) <= 1)
                {
                    return (Fruit)i;
                }
            }
            return null;
        }
    }

    private string? FruitNews()
    {
        if (State.Slice?.Orchard is not { } orchard)
        {
            return null;
        }
        int day = TinyFarmCommerce.Today(State);
        if (orchard.Jar is { } jar && day == jar.Started + TinyFarmVine.SourDays)
        {
            return "Fruit vinegar ready at the brewhouse press.   TAB then P   Fruit";
        }
        for (int i = 0; i < TinyFarmVine.Sites; i++)
        {
            var fruit = (Fruit)i;
            if (orchard.Get(fruit) is not { } plant)
            {
                continue;
            }
            string name = TinyFarmVine.Fruits[i].Raw.Name;
            if (day == TinyFarmVine.Due(fruit, plant, bloom: true))
            {
                return $"Orchard   /   {name} in bloom. Tend now for Choice fruit.   TAB then P";
            }
            if (day == TinyFarmVine.Due(fruit, plant))
            {
                return $"Orchard   /   {name} ready to pick.   TAB then P   Fruit";
            }
        }
        return null;
    }

    public FruitAction? FruitWork
    {
        get
        {
            if (FruitMode == CellarButton.Press)
            {
                return FruitAction.Press;
            }
            var orchard = TinyFarmVine.Progress(State);
            int day = TinyFarmCommerce.Today(State);
            if (FruitMode == CellarButton.Vinegar)
            {
                if (orchard.Jar is not { } jar)
                {
                    return FruitAction.Sour;
                }
                return day >= jar.Started + TinyFarmVine.SourDays ? FruitAction.Decant : null;
            }
            if (SelectedFruit == Fruit.Pineapple)
            {
                return null;
            }
            var plant = orchard.Get(SelectedFruit);
            return TinyFarmVine.Stage(SelectedFruit, plant, day) switch
            {
                FruitStage.Empty => FruitAction.Plant,
                FruitStage.Ripe => FruitAction.Pick,
                FruitStage.Bloom when plant!.Tended == 0 => FruitAction.Tend,
                _ => null
            };
        }
    }

    public bool FruitHere => State.CurrentScene == (FruitMode == CellarButton.Orchard
        ? TinyFarmVine.Room : TinyFarmBrewing.Room);

    private void HandleFruitInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            int delta = input.WasPressed(GameControls.UiLeft) ? -1 : 1;
            UseFruit(CellarButton.Grape + ((int)SelectedFruit + delta + 4) % 4);
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int delta = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            UseFruit(CellarButton.Orchard + (FruitMode - CellarButton.Orchard + delta + 3) % 3);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseFruit(CellarButton.Primary);
        }
    }

    private void UseFruit(CellarButton button)
    {
        var orchard = TinyFarmVine.Progress(State);
        CellarNotice = "";
        if (button is >= CellarButton.Orchard and <= CellarButton.Vinegar)
        {
            FruitMode = button;
            if (button == CellarButton.Vinegar && orchard.Jar is { } jar)
            {
                SelectedFruit = jar.Source;
            }
            return;
        }
        if (button is >= CellarButton.Grape and <= CellarButton.Pineapple)
        {
            if (FruitMode != CellarButton.Vinegar || orchard.Jar is null)
            {
                SelectedFruit = (Fruit)(button - CellarButton.Grape);
            }
            return;
        }
        if (button != CellarButton.Primary || !FruitHere || FruitWork is not { } work)
        {
            return;
        }
        int day = TinyFarmCommerce.Today(State);
        var result = Execute(new FruitIntent(work, SelectedFruit, day, orchard.Revision)).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            CellarNotice = result.Reason switch
            {
                IntentReason.InsufficientFunds => "A new planting costs 4c.",
                IntentReason.InsufficientSpirit => "Rest first. Bloom care takes 2 SP.",
                IntentReason.InventoryFull => "Make space in your bag. Nothing will spoil.",
                IntentReason.MissingIngredient => "Bring the missing ingredient in your bag.",
                _ => "Check the fruit book again."
            };
        }
        else
        {
            CellarNotice = work switch
            {
                FruitAction.Plant => "Roots tucked in. Come back at bloom for optional care.",
                FruitAction.Tend => "Tended. This harvest will be Choice.",
                FruitAction.Pick => "Two picked. The next crop grows on the same roots.",
                FruitAction.Press => "One jug pressed. Use V to choose a vat, or ship the juice.",
                FruitAction.Sour => $"Vinegar ready on {TinyFarmCalendar.Date(day + TinyFarmVine.SourDays)}.",
                _ => "Two fruit vinegars. Use one with an apple for Orchard Slaw at home."
            };
        }
        Status = CellarNotice;
    }
}
