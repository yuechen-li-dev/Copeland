using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public CellarButton Station { get; private set; }
    public int DrawVat { get; private set; }
    public bool Retrieving { get; private set; }
    public bool ViewSecond { get; private set; }
    private int labelIndex;
    private int partnerIndex;

    public Cask Wood => Station switch
    {
        CellarButton.Oak => Cask.Oak,
        CellarButton.Mulberry => Cask.Mulberry,
        _ => Cask.None
    };

    public BottleStore Rack => Station switch
    {
        CellarButton.WestRack => BottleStore.West,
        CellarButton.EastRack => BottleStore.East,
        CellarButton.Reserve => BottleStore.Reserve,
        _ => BottleStore.Bag
    };

    private CellarButton? VaultStation
    {
        get
        {
            if (State.CurrentScene != TinyFarmVault.Room)
            {
                return null;
            }
            var pos = State.ActorScene(TinyFarmIds.Player).Position;
            CellarButton[] furniture = [CellarButton.WestRack, CellarButton.Oak, CellarButton.Reserve,
                CellarButton.Mulberry, CellarButton.EastRack];
            for (int i = 0; i < furniture.Length; i++)
            {
                if (Math.Abs(pos.X - TinyFarmVault.Column(i)) <= 1 && Math.Abs(pos.Y - TinyFarmVault.Row) <= 1)
                {
                    return furniture[i];
                }
            }
            return null;
        }
    }

    public int[] Labels(VaultProgress book)
    {
        var from = Retrieving ? Rack : BottleStore.Bag;
        return Enumerable.Range(0, book.Bottles.Count)
            .Where(i => book.Bottles[i].Store == from && (Station != CellarButton.Blend || book.Bottles[i].Second is null))
            .ToArray();
    }

    public (int First, int Other) Selection(VaultProgress book)
    {
        var labels = Labels(book);
        if (labels.Length == 0)
        {
            return (-1, -1);
        }
        int first = labelIndex % labels.Length;
        if (Station != CellarButton.Blend || labels.Length < 2)
        {
            return (labels[first], -1);
        }
        int second = (first + 1 + partnerIndex % (labels.Length - 1)) % labels.Length;
        return (labels[first], labels[second]);
    }

    public VaultIntent? VaultWork(VaultProgress book)
    {
        int day = TinyFarmCommerce.Today(State);
        if (Wood != Cask.None)
        {
            if (book.Get(Wood) is not null)
            {
                return new VaultIntent(VaultAction.Bottle, day, book.Revision, 0, Wood: Wood);
            }
            var vat = TinyFarmBrewing.Progress(State).Get(DrawVat);
            if (TinyFarmBrewing.Stage(vat, day) == VatStage.Ready)
            {
                return new VaultIntent(VaultAction.Draw, day, book.Revision, DrawVat, vat!.Number, Wood);
            }
            return null;
        }
        var (first, other) = Selection(book);
        if (first < 0)
        {
            return null;
        }
        if (Station == CellarButton.Blend)
        {
            return other < 0 ? null : new VaultIntent(VaultAction.Blend, day, book.Revision, first, other);
        }
        if (!Retrieving && (Rack == BottleStore.Reserve && !book.Bottles[first].Reserve
            || book.Count(Rack) >= TinyFarmVault.Capacity(Rack)))
        {
            return null;
        }
        var action = Retrieving ? VaultAction.Retrieve : VaultAction.Deposit;
        return new VaultIntent(action, day, book.Revision, first, Store: Rack);
    }

    private void SelectStation(CellarButton station)
    {
        Station = station;
        labelIndex = 0;
        partnerIndex = 0;
        ViewSecond = false;
        CellarNotice = "";
        var book = TinyFarmVault.Progress(State);
        Retrieving = Rack != BottleStore.Bag && book.Count(Rack) > 0;
        var brewery = TinyFarmBrewing.Progress(State);
        DrawVat = Enumerable.Range(0, TinyFarmBrewing.Capacity).FirstOrDefault(index =>
            TinyFarmBrewing.Stage(brewery.Get(index), TinyFarmCommerce.Today(State)) == VatStage.Ready);
    }

    private void HandleVaultInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int delta = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            SelectStation(CellarButton.Oak + (Station - CellarButton.Oak + delta + 6) % 6);
        }
        else if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            UseVault(input.WasPressed(GameControls.UiLeft) ? CellarButton.Previous : CellarButton.Next);
        }
        else if (input.WasPressed(GameControls.Kitchen))
        {
            UseVault(CellarButton.Swap);
        }
        else if (input.WasPressed(GameControls.BrewStyle))
        {
            UseVault(CellarButton.Parent);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseVault(CellarButton.Primary);
        }
    }

    private void UseVault(CellarButton button)
    {
        var book = TinyFarmVault.Progress(State);
        CellarNotice = "";
        if (button is >= CellarButton.Oak and <= CellarButton.Blend)
        {
            SelectStation(button);
            return;
        }
        if (button is CellarButton.Next or CellarButton.Previous)
        {
            int delta = button == CellarButton.Next ? 1 : -1;
            if (Wood != Cask.None)
            {
                DrawVat = (DrawVat + delta + TinyFarmBrewing.Capacity) % TinyFarmBrewing.Capacity;
            }
            else
            {
                int count = Math.Max(1, Labels(book).Length);
                labelIndex = (labelIndex + delta + count) % count;
                partnerIndex = 0;
            }
            ViewSecond = false;
            return;
        }
        if (button == CellarButton.Swap)
        {
            if (Station == CellarButton.Blend)
            {
                partnerIndex = (partnerIndex + 1) % Math.Max(1, Labels(book).Length - 1);
            }
            else if (Rack != BottleStore.Bag)
            {
                Retrieving = !Retrieving;
                labelIndex = 0;
            }
            ViewSecond = false;
            return;
        }
        if (button == CellarButton.Parent)
        {
            ViewSecond = !ViewSecond;
            return;
        }
        if (button != CellarButton.Primary || State.CurrentScene != TinyFarmVault.Room || VaultWork(book) is not { } work)
        {
            return;
        }
        var result = Execute(work).Results[0];
        if (result.Status == IntentResultStatus.Accepted)
        {
            bool wasRetrieving = Retrieving;
            SelectStation(Station);
            if (Rack != BottleStore.Bag)
            {
                var current = TinyFarmVault.Progress(State);
                Retrieving = wasRetrieving;
                if (Labels(current).Length == 0)
                {
                    Retrieving = !wasRetrieving;
                }
            }
            CellarNotice = work.Action switch
            {
                VaultAction.Draw => "Barrel filled. The vat is free. Bottle whenever you like to stop aging.",
                VaultAction.Bottle => "Bottled and labelled. Use a wine rack to keep it safe or ship from the farm.",
                VaultAction.Deposit => "Stored safely. This bottle is out of reach of orders and vinegar.",
                VaultAction.Retrieve => "Back in your bag with its original label.",
                _ => "Two bottles sealed. Their labels remember both vintages. Store them on a rack."
            };
        }
        else
        {
            CellarNotice = result.Reason == IntentReason.InventoryFull
                ? "Make space first. Your bottles and barrels are safe."
                : "The cellar changed. Check the labels again.";
        }
        Status = CellarNotice;
    }
}
