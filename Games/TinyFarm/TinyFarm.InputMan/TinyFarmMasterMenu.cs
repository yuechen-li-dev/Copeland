using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public CellarButton MasterTab { get; private set; }
    public int MasterIndex { get; private set; }
    public CellarForecast? Forecast { get; private set; }

    private CellarButton? NearbyWorkbench
    {
        get
        {
            if (State.CurrentScene != TinyFarmMaster.Room)
            {
                return null;
            }
            var pos = State.ActorScene(TinyFarmIds.Player).Position;
            if (Math.Abs(pos.Y - TinyFarmCellar.Row) > 1)
            {
                return null;
            }
            return pos.X switch
            {
                >= 2 and <= 4 => CellarButton.House,
                >= 6 and <= 8 => CellarButton.Equipment,
                >= 10 and <= 12 => CellarButton.Ice,
                _ => null
            };
        }
    }

    public int[] ColdChoices(VaultProgress vault)
    {
        bool occupied = State.Slice?.Master?.Cooling is not null;
        return Enumerable.Range(0, vault.Bottles.Count)
            .Where(i => occupied ? vault.Bottles[i].Store == BottleStore.Cold : TinyFarmMaster.Eligible(vault.Bottles[i]))
            .ToArray();
    }

    public int MasterCount => MasterTab switch
    {
        CellarButton.House => State.Slice?.Master?.Line is null ? TinyFarmMaster.Roots.Count : 4,
        CellarButton.Equipment => TinyFarmMaster.Tools.Count,
        CellarButton.Trade => TinyFarmMaster.Trades.Count - 1,
        CellarButton.Ice => ColdChoices(TinyFarmVault.Progress(State)).Length,
        CellarButton.Forecast => TinyFarmCellar.Recipes.Count + TinyFarmBrewing.Recipes.Count,
        _ => 0
    };

    private void SelectMaster(CellarButton tab)
    {
        MasterTab = tab;
        SetMasterIndex(0);
        CellarNotice = "";
    }

    // The book pauses time. Both renderers can share one comparison until
    // the player changes the page or picks a different recipe.
    private void SetMasterIndex(int index)
    {
        MasterIndex = index;
        Forecast = null;
        if (MasterTab == CellarButton.Forecast && TinyFarmCultures.Experience(State) >= TinyFarmMaster.TradeXP)
        {
            Forecast = TinyFarmForecast.Best(State, index);
        }
    }

    public MasterIntent? MasterWork()
    {
        var book = TinyFarmMaster.Progress(State);
        int day = TinyFarmCommerce.Today(State);
        int xp = TinyFarmCultures.Experience(State);
        int index = MasterIndex;
        switch (MasterTab)
        {
            case CellarButton.House when book.Line is null && xp >= TinyFarmMaster.FoundXP:
                return new MasterIntent(MasterAction.Found, day, book.Revision, index);
            case CellarButton.House when TinyFarmMaster.CanTrain(book, (CultureTrait)(index + 1)):
                return new MasterIntent(MasterAction.Train, day, book.Revision, index + 1);
            case CellarButton.Equipment when book.Installed((CellarTool)index) == 0
                && xp >= TinyFarmMaster.Tools[index].Experience:
                return new MasterIntent(MasterAction.Install, day, book.Revision, index);
            case CellarButton.Trade when xp >= TinyFarmMaster.TradeXP
                && TinyFarmMaster.CanChoose(book, (CellarTrade)(index + 1), day):
                return new MasterIntent(MasterAction.Specialize, day, book.Revision, index + 1);
            case CellarButton.Ice when book.Bath > 0 && (book.Cooling is null || day >= book.Cooling.Due):
                var vault = TinyFarmVault.Progress(State);
                var choices = ColdChoices(vault);
                if (index < choices.Length)
                {
                    var action = book.Cooling is null ? MasterAction.Chill : MasterAction.Collect;
                    return new MasterIntent(action, day, book.Revision, choices[index], vault.Revision);
                }
                break;
        }
        return null;
    }

    private void HandleMasterInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int step = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            SelectMaster(CellarButton.House + (MasterTab - CellarButton.House + step + 5) % 5);
        }
        else if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            UseMaster(input.WasPressed(GameControls.UiLeft) ? CellarButton.Previous : CellarButton.Next);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseMaster(CellarButton.Primary);
        }
    }

    private void UseMaster(CellarButton button)
    {
        CellarNotice = "";
        if (button is >= CellarButton.House and <= CellarButton.Forecast)
        {
            SelectMaster(button);
            return;
        }
        if (button is CellarButton.Previous or CellarButton.Next)
        {
            int delta = button == CellarButton.Next ? 1 : -1;
            int count = Math.Max(1, MasterCount);
            SetMasterIndex((MasterIndex + delta + count) % count);
            return;
        }
        if (button != CellarButton.Primary || State.CurrentScene != TinyFarmMaster.Room || MasterWork() is not { } work)
        {
            return;
        }
        var result = Execute(work).Results[0];
        if (result.Status == IntentResultStatus.Accepted)
        {
            if (work.Action == MasterAction.Found)
            {
                Starter = JarCulture.Farm;
                BrewStarter = JarCulture.Farm;
            }
            if (work.Action is MasterAction.Chill or MasterAction.Collect or MasterAction.Found)
            {
                SetMasterIndex(0);
            }
            CellarNotice = work.Action switch
            {
                MasterAction.Found => "Your starter is the new default. Willowmere House is still in Cultures.",
                MasterAction.Train => "New generation raised. Previous batches keep the culture you gave them.",
                MasterAction.Install => "Installed. Only new batches use this equipment.",
                MasterAction.Specialize => "Trade chosen for at least seven dawns. Work under way stays unchanged.",
                MasterAction.Chill => "On ice. The bottle keeps its year, lot and barrel history.",
                _ => "Cold finish complete. Ship it or try the new aroma in a blend."
            };
        }
        else
        {
            CellarNotice = result.Reason switch
            {
                IntentReason.InsufficientFunds => "Short on coins. Nothing spent.",
                IntentReason.InventoryFull => "Make room in your bag. The bottle can wait on ice.",
                _ => "Check the cellar book again."
            };
        }
        Status = CellarNotice;
    }
}
