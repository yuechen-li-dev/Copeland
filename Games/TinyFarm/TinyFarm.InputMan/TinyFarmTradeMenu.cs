using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public TradePage ShopPage { get; private set; }
    public int TradeIndex { get; private set; }
    public string TradeNotice { get; private set; } = "";
    public IReadOnlyList<TradeOffer> TradeRows => TinyFarmCommerce.Offers(State, Definitions, ShopPage);

    public int TradePageCount => TinyFarmGold.Wave(State) > 0 ? 7 : 6;

    private void OpenTrade()
    {
        Remark = null;
        var page = TinyFarmCommerce.LocalPage(State.CurrentScene);
        if (State.CurrentScene == TinyFarmSceneIds.Residence && TinyFarmGold.Wave(State) > 0)
        {
            page = TradePage.Crock;
        }
        SelectTrade(page, 0);
        uiFlow.Push(TinyFarmScreen.Trade);
    }

    private void SelectTrade(TradePage page, int index)
    {
        ShopPage = page;
        TradeIndex = index;
        TradeNotice = "";
    }

    private void HandleTradeInput(InputFrame input)
    {
        bool left = input.WasPressed(GameControls.UiLeft);
        if (left || input.WasPressed(GameControls.UiRight))
        {
            int pages = TradePageCount;
            int next = ((int)ShopPage + (left ? -1 : 1) + pages) % pages;
            SelectTrade((TradePage)next, 0);
        }
        bool up = input.WasPressed(GameControls.UiUp);
        if (up || input.WasPressed(GameControls.UiDown))
        {
            int count = TradeRows.Count;
            SelectTrade(ShopPage, (TradeIndex + (up ? -1 : 1) + count) % count);
        }
        if (input.WasPressed(GameControls.UiConfirm))
        {
            ApplyTrade();
        }
    }

    public string? TradeBlock(TradeOffer offer)
    {
        string? blocked = TinyFarmCommerce.Closed(State, offer.Intent.Action) ?? offer.Unavailable;
        if (blocked is not null)
        {
            return blocked;
        }
        if (State.Actor(TinyFarmIds.Player).Money < -offer.Coins)
        {
            return "You need more coins.";
        }
        if (offer.Inputs.Any(input => State.ProductCount(TinyFarmIds.Player, input.Product) < input.Count))
        {
            return "Bring the missing goods in your bag.";
        }
        return null;
    }

    private void ApplyTrade()
    {
        var offer = TradeRows[TradeIndex];
        int wait = TinyFarmCommerce.WaitMinutes(State, offer.Intent.Action);
        if (wait > 0)
        {
            Execute(new WaitIntent(wait));
            TradeNotice = offer.Intent.Action == TradeAction.Collect
                ? "The stones fall silent. Your order is ready."
                : $"Waited {wait} min   /   {TinyFarmCommerce.Clock(State.Minute)}";
            Status = TradeNotice;
            return;
        }
        if (TradeBlock(offer) is string reason)
        {
            TradeNotice = reason;
            return;
        }
        int before = 0;
        if (offer.Intent.Action == TradeAction.Deliver)
        {
            var client = TinyFarmCommerce.Commission(State, Definitions).Client;
            before = TinyFarmFriendships.Get(State, client).Points;
        }
        if (offer.Intent.Action is TradeAction.MillBrew or TradeAction.TavernBrew)
        {
            var keeper = TinyFarmCommerce.Counter(ShopPage)!.Keeper;
            before = TinyFarmFriendships.Get(State, keeper).Points;
        }
        var result = Execute(offer.Intent).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            TradeNotice = result.Reason == IntentReason.InventoryFull
                ? "Make room in your bag first." : "Trade unavailable. Check the offer again.";
            return;
        }
        TradeIndex = Math.Min(TradeIndex, TradeRows.Count - 1);
        TradeNotice = offer.Intent.Action switch
        {
            TradeAction.Accept => "Job taken. Return to the square with the goods within three days.",
            TradeAction.Deliver or TradeAction.MillBrew or TradeAction.TavernBrew => Receipt(result.Events[0].Target!.Value, before, offer.Coins),
            TradeAction.Grind => $"Mill started   /   {-offer.Coins}c paid. You can leave and come back later.",
            TradeAction.Collect => $"{offer.Label} collected. Check your bag.",
            TradeAction.Pack => $"{offer.Label} sealed. Return to the farmhouse after dawn.",
            TradeAction.Unseal => $"{offer.Label} added to your bag. The crock is free again.",
            TradeAction.Forge => "Fittings installed   /   24c paid. Charged tools now cost 1 less SP.",
            TradeAction.Parcel => "Sela pays 30c for the wrapped squash.",
            TradeAction.Sell => $"Sold one {offer.Label} for {offer.Coins}c.",
            _ => $"{offer.Label} added to your bag   /   {-offer.Coins}c paid."
        };
        Status = TradeNotice;
    }

    private string Receipt(ActorId client, int before, int coins)
    {
        int gain = TinyFarmFriendships.Get(State, client).Points - before;
        string name = State.Actor(client).Name;
        string friendship = gain == 0 ? "Kindred spirit" : $"+{gain} friendship";
        return $"Paid {coins}c   /   {name}   /   {friendship}";
    }
}
