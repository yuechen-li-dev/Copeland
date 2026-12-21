using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum FeastButton { Roots, Kitchen, Tavern, Sweets, Friend, Toast, Previous, Next, Primary }

public sealed partial class TinyFarmGame
{
    public FeastMenu? Supper { get; private set; }
    public FeastButton FeastPage { get; private set; }
    public string FeastNotice { get; private set; } = "";

    public bool LaleAttends
    {
        get
        {
            int ports = State.Slice?.Feast?.Ports ?? TinyFarmFeast.Invitations(State);
            return TinyFarmFeast.Visitors(ports).Contains(HarbourRoute.Cooks);
        }
    }

    public bool AtSupperTable
    {
        get
        {
            if (!TinyFarmFestival.InSquare(State) || !TinyFarmFeast.SetUp(State))
            {
                return false;
            }
            var tile = State.ActorScene(TinyFarmIds.Player).Position;
            return tile.X is >= 2 and <= 7 && tile.Y is >= 5 and <= 8
                && TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes) is null;
        }
    }

    private void OpenFeast()
    {
        Remark = null;
        FeastNotice = "";
        FeastPage = FeastButton.Roots;
        Supper = State.Slice!.Feast?.Menu;
        uiFlow.Push(TinyFarmScreen.Feast);
        if (Supper is not null)
        {
            FeastPage = FeastButton.Toast;
            return;
        }
        if (!TinyFarmFeast.Ready(State))
        {
            FeastNotice = "Make your first sweet in the Glass Gardens (O) after completing two overseas orders.";
            return;
        }
        var root = TinyFarmFeast.Heritage(State, Definitions).FirstOrDefault();
        var dish = TinyFarmFeast.Discoveries(State, Definitions).FirstOrDefault();
        var local = TinyFarmTable.OnMenu(State).FirstOrDefault();
        var friend = TinyFarmFeast.Friends(State).FirstOrDefault();
        if (root is null || dish is null || local is null || friend is null)
        {
            FeastNotice = "Harvest a local crop, learn a kitchen dish, put a special on Bram's menu and meet a neighbour.";
            return;
        }
        var sweet = TinyFarmGlass.Sweets.FirstOrDefault(row => State.ProductCount(TinyFarmIds.Player, row.Output) > 0)
            ?? TinyFarmGlass.Sweets[0];
        Supper = new FeastMenu(root.Id, dish.OutputProduct, local.Recipe, sweet.Output, friend.Villager,
            State.Slice.Harbour!.Charter);
    }

    private void HandleFeastInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            int step = input.WasPressed(GameControls.UiLeft) ? 5 : 1;
            UseFeast((FeastButton)(((int)FeastPage + step) % 6));
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            UseFeast(input.WasPressed(GameControls.UiUp) ? FeastButton.Previous : FeastButton.Next);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseFeast(FeastButton.Primary);
        }
    }

    private FeastMenu ChangeSeat(FeastMenu menu, int step)
    {
        T Pick<T>(IEnumerable<T> choices, T current)
        {
            var list = choices.ToList();
            int index = list.IndexOf(current);
            return list[(index + step + list.Count) % list.Count];
        }

        switch (FeastPage)
        {
            case FeastButton.Roots:
                var roots = TinyFarmFeast.Heritage(State, Definitions);
                return menu with { Heritage = Pick(roots.Select(row => row.Id), menu.Heritage) };
            case FeastButton.Kitchen:
                var discoveries = TinyFarmFeast.Discoveries(State, Definitions);
                return menu with { Discovery = Pick(discoveries.Select(row => row.OutputProduct), menu.Discovery) };
            case FeastButton.Tavern:
                return menu with { Local = Pick(TinyFarmTable.OnMenu(State).Select(row => row.Recipe), menu.Local) };
            case FeastButton.Sweets:
                return menu with { Dessert = Pick(TinyFarmGlass.Sweets.Select(row => row.Output), menu.Dessert) };
            case FeastButton.Friend:
                return menu with { Friend = Pick(TinyFarmFeast.Friends(State).Select(row => row.Villager), menu.Friend) };
            default:
                var ports = TinyFarmFeast.Visitors(TinyFarmFeast.Invitations(State));
                HarbourRoute?[] speakers = [null, .. ports];
                return menu with { Speaker = Pick(speakers, menu.Speaker) };
        }
    }

    private void UseFeast(FeastButton button)
    {
        if (Supper is null)
        {
            return;
        }
        FeastNotice = "";
        var record = State.Slice!.Feast;
        if (button <= FeastButton.Toast)
        {
            FeastPage = button;
            return;
        }
        if (button is FeastButton.Previous or FeastButton.Next)
        {
            if (record is null)
            {
                Supper = ChangeSeat(Supper, button == FeastButton.Next ? 1 : -1);
            }
            return;
        }
        if (FeastPage != FeastButton.Toast)
        {
            FeastPage++;
            return;
        }
        if (record is { Hosted: > 0 })
        {
            uiFlow.Back();
            Status = "Bram keeps the menu above the bar.   /   Z   Remember the feast";
            return;
        }
        int day = TinyFarmCommerce.Today(State);
        var result = Execute(new FeastIntent(Supper, day, record is not null)).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            FeastNotice = result.Reason switch
            {
                IntentReason.InsufficientFunds => "Bring enough coins for Bram to lay the table.",
                IntentReason.MissingIngredient => "Pick a sweet you have in your bag or make one in the Glass Gardens (O).",
                _ => "Come to Willowmere Square on the invitation date between 16:00 and 21:00."
            };
        }
        else if (record is null)
        {
            FeastNotice = "Invitations sent. Miss the boat and we'll keep your places until the next crossing.";
        }
        else
        {
            FeastPage = FeastButton.Roots;
            FeastNotice = $"The bell rings. {State.Actor(Supper.Friend).Name} pulls out your chair.   +{result.Events[0].Amount} friendship";
        }
        Status = FeastNotice;
    }
}
