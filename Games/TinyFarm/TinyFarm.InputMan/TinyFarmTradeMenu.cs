using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public TradePage ShopPage { get; private set; }
    public int TradeIndex { get; private set; }
    public string TradeNotice { get; private set; } = "";
    public IReadOnlyList<TradeOffer> TradeRows
    {
        get
        {
            var rows = TinyFarmCommerce.Offers(State, Definitions, ShopPage);
            return ShopPage == TradePage.Butcher
                ? rows.Where(row => row.Intent.Action == TradeAction.Provision).ToArray() : rows;
        }
    }

    public TradeOffer FeedOffer => TinyFarmCommerce.Offers(State, Definitions, TradePage.Butcher)
        .Where(row => row.Intent.Action == TradeAction.Barter).ElementAt(TradeIndex);

    public TradePage[] TradePages => Enum.GetValues<TradePage>()
        .Where(page => page != TradePage.Crock || TinyFarmGold.Wave(State) > 0)
        .Where(page => page is not (TradePage.Guild or TradePage.Smoke) || TinyFarmGuild.Enabled(State))
        .Where(page => page != TradePage.Butcher || TinyFarmProvisioner.Enabled(State)).ToArray();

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
            var pages = TradePages;
            int next = (Array.IndexOf(pages, ShopPage) + (left ? -1 : 1) + pages.Length) % pages.Length;
            SelectTrade(pages[next], 0);
        }
        bool up = input.WasPressed(GameControls.UiUp);
        if (up || input.WasPressed(GameControls.UiDown))
        {
            int count = TradeRows.Count;
            SelectTrade(ShopPage, (TradeIndex + (up ? -1 : 1) + count) % count);
        }
        if (ShopPage == TradePage.Butcher && input.WasPressed(GameControls.Kitchen))
        {
            ApplyTrade(barter: true);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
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

    private void ApplyTrade(bool barter = false)
    {
        var offer = barter ? FeedOffer : TradeRows[TradeIndex];
        int wait = TinyFarmCommerce.WaitMinutes(State, offer.Intent.Action);
        if (!barter && wait > 0)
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
        if (offer.Intent.Action == TradeAction.Outfit)
        {
            before = TinyFarmFriendships.Get(State, TinyFarmProvisioner.Hilda).Points;
        }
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
        bool learn = offer.Intent.Product?.Value is "bacon" or "egg"
            && State.Actor(TinyFarmIds.Player).Rpg?.Crafting?.Knows(TinyFarmProvisioner.Breakfast) == false;
        var result = Execute(offer.Intent).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            TradeNotice = result.Reason == IntentReason.InventoryFull
                ? "Make room in your bag first." : "Trade unavailable. Check the offer again.";
            return;
        }
        var refreshed = TradeRows;
        TradeIndex = Math.Min(TradeIndex, refreshed.Count - 1);
        if (offer.Intent.Action == TradeAction.Collect && offer.Intent.Product is ProductId milled)
        {
            // Keep the same recipe in reach when milling several bags in a row.
            for (int i = 0; i < refreshed.Count; i++)
            {
                if (refreshed[i].Intent.Product == milled)
                {
                    TradeIndex = i;
                    break;
                }
            }
        }
        TradeNotice = offer.Intent.Action switch
        {
            TradeAction.Barter or TradeAction.Provision when learn =>
                $"{offer.Label} packed. Hilda gives you her recipe! Fry one bacon and one egg at your stove.",
            TradeAction.Barter => $"{offer.Label} packed. The wagon takes {offer.Inputs.Sum(row => row.Count)} feed.",
            TradeAction.Grind when offer.Coins == 0 => "Feed on the stones. Hilda has paid Ada for the work.",
            TradeAction.Accept => "Job taken. Return to the square with the goods within three days.",
            TradeAction.GuildSale => $"Hilda pays {offer.Coins}c. The guild seal goes on the wrapper.",
            TradeAction.DressGame => "Pheasant fillet packed. Enter the smoke yard under the green banner.",
            TradeAction.Identify => "Amber jelly! Sell the sealed jar here or glaze pork in the oak house.",
            TradeAction.Smoke => "Fire lit. The batch will keep until you collect it.",
            TradeAction.Unrack => "Batch collected. Pack a trail roll or warden pie below.",
            TradeAction.PackRation => $"{offer.Label} packed. R in Old Burrow to eat or supply Hilda's scouts.",
            TradeAction.Outfit or TradeAction.Deliver or TradeAction.MillBrew or TradeAction.TavernBrew => Receipt(result.Events[0].Target!.Value, before, offer.Coins),
            TradeAction.Grind => $"Mill started   /   {-offer.Coins}c paid. You can leave and come back later.",
            TradeAction.Collect => $"{offer.Label} collected. Check your bag.",
            TradeAction.Pack => $"{offer.Label} sealed. Return to the farmhouse after dawn.",
            TradeAction.Unseal => $"{offer.Label} added to your bag. The crock is free again.",
            TradeAction.Forge => "Fittings installed   /   24c paid. Charged tools now cost 1 less SP.",
            TradeAction.Parcel => "Sela pays 30c for the wrapped squash.",
            TradeAction.Sell => $"Sold one {offer.Label} for {offer.Coins}c.",
            _ => $"{offer.Label} added to your bag   /   {-offer.Coins}c paid."
        };
        if (offer.Intent.Action == TradeAction.Barter && State.Slice?.Pasture is null
            && State.Slice?.Wagon is { Lifetime: >= TinyFarmProvisioner.Target })
        {
            TradeNotice = $"{offer.Label} packed. Hilda will visit the west gate of your farm tomorrow.";
        }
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
