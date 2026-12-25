using Machina.Core.Actions;
using Machina.Core.Authoring;
using Machina.Core.Nodes;
using Machina.Core.Styling;
using Machina.Standard.Authoring;
using Machina.Standard.Text;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void Container(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        ActorState chest = game.State.Actor(game.OpenContainer!.Value);
        TinyFarmContainerState data = chest.Agent!.Container!;
        nodes.Add(StandardUI.Panel(44, 56, 1192, 612, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.ContainerPanel], style: TinyFarmUiTheme.Panel(TinyFarmUiTheme.MenuBackground)));
        if (game.CatalogueOpen)
        {
            Catalogue(nodes, game);
            return;
        }
        nodes.Add(StandardUI.Label(chest.Name.ToUpperInvariant(), 66, 78, 370, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.ContainerTitle],
            size: TextSize.H1, color: TinyFarmUiTheme.Accent));
        string summary = $"Day {game.State.Day}  /  {game.State.Minute % 1440 / 60:00}:{game.State.Minute % 60:00}  /  {game.State.Actor(TinyFarmIds.Player).Money} coins";
        if (game.HasFarmOrders)
        {
            summary += "     " + FarmOrders(nodes, game);
        }
        nodes.Add(StandardUI.Label(summary, 66, 120, 1140, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.ContainerSummary],
            size: TextSize.Md, color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1022, 80, 190,
            style: TinyFarmUiTheme.Button()));
        nodes.Add(StandardUI.Button("Move one", TinyFarmUiActions.MoveStack(false), 66, 162, 180,
            style: TinyFarmUiTheme.Button(selected: !game.ContainerMoveStack)));
        nodes.Add(StandardUI.Button("Move stack", TinyFarmUiActions.MoveStack(true), 258, 162, 180,
            style: TinyFarmUiTheme.Button(selected: game.ContainerMoveStack)));
        long estimated = game.ContainerRows(false).Sum(row => TinyFarmContainers.ShipmentValue(row, game.State, game.Definitions));
        string pickup = game.State.Minute % 1440 < TinyFarmContainers.CollectionMinute ? "today" : "tomorrow";
        string policy = data.Shipping ? $"Pickup {pickup} at 09:00  /  {estimated} coins queued" : "Storage / no automatic sale";
        if (game.HasCatalogue)
        {
            policy = $"09:00 {pickup}  /  {estimated}c queued  /  {MarketNotice(game)}";
        }
        nodes.Add(StandardUI.Label(policy, 466, 175, 720, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.ContainerPolicy],
            size: TextSize.Md, color: TinyFarmUiTheme.Text));
        ContainerTable(nodes, game, true, 66, "YOUR POCKETS > DEPOSIT");
        ContainerTable(nodes, game, false, 658, "CHEST > RETRIEVE");
        string receipt = data.LastCollectionDay == 0 ? "No pickup yet."
            : $"Day {data.LastCollectionDay} pickup: {data.LastCollectionItems} items / +{data.LastCollectionCoins} coins.";
        nodes.Add(StandardUI.Label(receipt, 66, 575, 1100, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.ContainerReceipt],
            size: TextSize.Md, color: TinyFarmUiTheme.Accent));
        nodes.Add(StandardUI.Place(StandardUI.Paragraph(game.Status, 920, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.ContainerStatus],
            foreground: TinyFarmUiTheme.Text, measurer: measurer), 66, 610));
        string help = "Click or ENTER to choose   /   LEFT-RIGHT side   /   UP-DOWN row";
        if (game.HasFarmOrders)
        {
            help += game.HasCatalogue ? "   /   UP then LEFT for catalogue" : "   /   UP from first row for orders";
        }
        nodes.Add(StandardUI.Label(help, 66, 684, 1140, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.ContainerHelp],
            size: TextSize.Sm, color: TinyFarmUiTheme.Text));
    }

    private static string FarmOrders(List<UiNode> nodes, TinyFarmGame game)
    {
        TinyFarmState state = game.State;
        ProductId packet = game.Packet.SeedItemId;
        int price = game.Definitions.Item(packet).BuyPrice;
        int stock = state.ShopStock.SingleOrDefault(item => item.Product == packet)?.Count ?? 0;
        bool imported = TinyFarmExchange.Imported(game.Packet.Id);
        string seed = packet == TinyFarmIds.TurnipSeed && TinyFarmSpring.NeedsStarterSeed(state, price)
            ? "Free starter seed"
            : $"Buy {game.Packet.Id.Value} / {price}c";
        if (game.HasCatalogue)
        {
            nodes.Add(StandardUI.Button("Catalogue", TinyFarmUiActions.Catalogue, 292, 80, 126,
                style: TinyFarmUiTheme.Button()));
            nodes.Add(StandardUI.Button("Next / UP", TinyFarmUiActions.CycleSeed, 428, 80, 112,
                style: TinyFarmUiTheme.Button()));
        }
        else if (game.Packet.Seasons is not null)
        {
            nodes.Add(StandardUI.Button("Next seed / UP", TinyFarmUiActions.CycleSeed, 292, 80, 160,
                style: TinyFarmUiTheme.Button()));
        }
        bool focused = game.ContainerSelection < 0;
        nodes.Add(StandardUI.Button(imported ? "Seed exchange / U" : seed, TinyFarmUiActions.OrderSeed, game.HasCatalogue ? 550 : 462, 80, 210,
            disabled: imported, style: TinyFarmUiTheme.Button(selected: focused && game.ContainerDepositSide, disabled: imported)));
        string summary = imported ? "Save seeds with U" : $"Sela has {stock} {game.Packet.Id.Value} seeds";
        if (game.Packet.Seasons is not null)
        {
            summary += $"   /   {game.PacketForecast()}";
        }
        if (TinyFarmSpring.IsActive(state))
        {
            int done = TinyFarmSpring.Deliveries.Count(delivery => state.Facts.Contains(delivery.Fact));
            summary += $"   /   Spring deliveries {done}/{TinyFarmSpring.Deliveries.Count}";
            nodes.Add(StandardUI.Button($"Repair / {TinyFarmSpring.RepairCost} coins", TinyFarmUiActions.RepairSpring, 770, 80, 221,
                disabled: !game.CanSelectRepair,
                style: TinyFarmUiTheme.Button(selected: focused && !game.ContainerDepositSide, disabled: !game.CanSelectRepair)));
        }
        else if (TinyFarmSpring.IsRestored(state))
        {
            summary += "   /   Spring flowing";
        }
        return summary;
    }

    private static string MarketNotice(TinyFarmGame game)
    {
        int pickup = TinyFarmMarket.NextPickup(game.State);
        ItemDefinition item = game.Definitions.Item(TinyFarmMarket.Featured(pickup));
        return $"Wanted   {item.Name}  {TinyFarmMarket.Price(item, pickup)}c each";
    }

    private static void Catalogue(List<UiNode> nodes, TinyFarmGame game)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.ContainerPanel].Child("catalogue");
        TinyFarmState state = game.State;
        int today = TinyFarmCalendar.FarmDay(state.Minute);
        int coins = state.Actor(TinyFarmIds.Player).Money;
        int nextWeek = TinyFarmMarket.NextWeek(TinyFarmMarket.NextPickup(state));
        string next = game.Definitions.Item(TinyFarmMarket.Featured(nextWeek)).Name;
        nodes.Add(StandardUI.Label("SELA'S SEEDS", 72, 78, 330, id: key.Child("title"),
            size: TextSize.H1, color: TinyFarmUiTheme.Accent));
        nodes.Add(StandardUI.Label($"{TinyFarmCalendar.Date(today)}   /   {coins} coins   /   {MarketNotice(game)}",
            375, 86, 645, id: key.Child("market"), color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Button("Chest / ESC", TinyFarmUiActions.Close, 1022, 80, 184, style: TinyFarmUiTheme.Button()));
        nodes.Add(StandardUI.Label($"Weekly bonus +50% rounded down. From {TinyFarmCalendar.Date(nextWeek)} the market wants {next}.",
            72, 129, 1120, id: key.Child("next"), color: TinyFarmUiTheme.Accent));
        int[] columns = [142, 324, 410, 500, 660, 780, 926, 1080];
        string[] headers = ["Packet", "Stock", "Seed", "First pick", "Picks", "Last pick", "Net / seed", "Net / day"];
        for (int i = 0; i < headers.Length; i++)
        {
            nodes.Add(StandardUI.Label(headers[i], columns[i], 172, 144, id: key.Child("head" + i), color: TinyFarmUiTheme.Text));
        }
        foreach (CropDefinition crop in TinyFarmExchange.LocalCrops(game.Definitions))
        {
            int y = 199 + 43 * crop.Seasons!.ArtRow;
            bool active = crop.Id == game.Packet.Id;
            int level = TinyFarmFields.Level(state, crop.Id);
            string packet = game.CropName(crop.Id);
            if (state.Slice?.Fields is not null)
            {
                packet += $" Lv{level}";
            }
            CropReturn plan = TinyFarmMarket.Forecast(game.Definitions, crop, today, level);
            int stock = state.ShopStock.Single(item => item.Product == crop.SeedItemId).Count;
            int price = game.Definitions.Item(crop.SeedItemId).BuyPrice;
            nodes.Add(StandardUI.Button(packet, TinyFarmUiActions.Packets[crop.Id], 132, y, 162,
                style: TinyFarmUiTheme.Button(selected: active)));
            string[] cells =
            [
                stock.ToString(), $"{price}c", TinyFarmCalendar.Date(plan.FirstDay).ToString(),
                $"{crop.Picks} x {TinyFarmFields.Yield(crop, level)}", TinyFarmCalendar.Date(plan.LastDay).ToString(),
                $"+{plan.NetCoins}c", $"{(double)plan.NetCoins / (plan.LastDay - today):0.00}c"
            ];
            for (int i = 0; i < cells.Length; i++)
            {
                nodes.Add(StandardUI.Label(cells[i], columns[i + 1], y + 8, 144, id: key.Child(crop.Id.Value + i),
                    color: active ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
            }
        }
        string note = game.Packet.Id == TinyFarmProvisioner.Soy
            ? "Adds 4 fertility per plant. Mill the beans for feed, then barter at Hilda's red door by the south gate."
            : "Net per spot on fresh soil. Water daily and ship each harvest before 09:00.";
        nodes.Add(StandardUI.Label(note,
            72, 506, 1110, id: key.Child("estimate"), color: TinyFarmUiTheme.Text));
        int unit = game.Definitions.Item(game.Packet.SeedItemId).BuyPrice;
        bool free = game.Packet.Id == TinyFarmIds.TurnipCrop && TinyFarmSpring.NeedsStarterSeed(state, unit);
        string label = free ? "Free starter seed" : $"One packet / {unit}c";
        string cycle = game.Packet.Picks == 1 ? "Single harvest" : $"Regrows in {game.Packet.RegrowDays} base days";
        nodes.Add(StandardUI.Label($"{game.CropName(game.Packet.Id)}   /   {cycle}", 72, 563, 590,
            id: key.Child("crop"), color: TinyFarmUiTheme.Accent));
        nodes.Add(StandardUI.Button(label, TinyFarmUiActions.OrderSeed, 682, 554, 249,
            style: TinyFarmUiTheme.Button(selected: !game.BuyBed)));
        nodes.Add(StandardUI.Button($"Four packets / {unit * 4}c", TinyFarmUiActions.OrderBed, 944, 554, 262,
            style: TinyFarmUiTheme.Button(selected: game.BuyBed)));
        nodes.Add(StandardUI.Label(game.Status, 72, 617, 1120, id: key.Child("status"), color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Label("UP-DOWN seed   /   LEFT-RIGHT quantity   /   ENTER buy   /   ESC return to chest",
            66, 684, 1140, id: key.Child("keys"), color: TinyFarmUiTheme.Text));
    }

    private static void ContainerTable(List<UiNode> nodes, TinyFarmGame game, bool deposit, int left, string title)
    {
        nodes.Add(StandardUI.Label(title, left, 220, 550, id: TinyFarmUiIds.Nodes[deposit ? TinyFarmUiNode.ContainerBagLabel : TinyFarmUiNode.ContainerChestLabel],
            size: TextSize.Md, color: TinyFarmUiTheme.Accent));
        TinyFarmContainerSide side = deposit ? TinyFarmContainerSide.Bag : TinyFarmContainerSide.Chest;
        IReadOnlyList<TinyFarmInventoryRow> rows = game.ContainerRows(deposit);
        int offset = deposit ? game.ContainerPlayerOffset : game.ContainerChestOffset;
        UiTableColumn[] columns = [new("Name", 270), new("Qty", 65), new("Value", 75), new("Status", 140)];
        UiTableRow[] visible = rows.Skip(offset).Take(TinyFarmGame.ContainerPageSize).Select((row, index) =>
        {
            bool locked = game.ContainerRowProtected(row);
            string status = "Transfer";
            if (row.Equipped)
            {
                status = "Equipped";
            }
            else if (locked)
            {
                status = "Protected";
            }
            else if (row.Item is ItemId id && game.State.Item(id).Specimen is GiantSpecimen specimen)
            {
                status = specimen.Ship ? "Sell 09:00" : "Keep / V";
            }
            else if (row.Quantity > 1 && row.Product is ProductId product && TinyFarmVault.IsDrink(product)
                && game.State.Slice?.Vault is { } book)
            {
                ActorId owner = deposit ? TinyFarmIds.Player : TinyFarmIds.ShippingChest;
                int total = TinyFarmVault.Stack(book, owner, product).Sum(bottle => bottle.Price);
                status = $"{total}c total";
            }
            else if (TinyFarmSpring.IsActive(game.State) && TinyFarmSpring.Deliveries.Any(delivery =>
                delivery.Accepts(row.Product) && !game.State.Facts.Contains(delivery.Fact)))
            {
                status = deposit ? "Requested" : "Queued";
            }

            return new UiTableRow(TinyFarmUiIds.InventoryRow(row.Key),
                [row.Name, row.Quantity.ToString(), row.Value.ToString(), status],
                locked ? null : TinyFarmUiActions.Transfer(side, row.Key),
                game.ContainerDepositSide == deposit && game.ContainerSelection == index);
        }).ToArray();
        nodes.Add(UI.Anchor(UiDataTable.Build(TinyFarmUiIds.Nodes[deposit ? TinyFarmUiNode.ContainerBag : TinyFarmUiNode.ContainerChest], columns, visible, colors: TableColors),
            left: left, top: 254, width: 550, height: 308));
        if (rows.Count == 0)
        {
            nodes.Add(StandardUI.Label("Empty", left + 16, 302, 400, id: TinyFarmUiIds.Nodes[deposit ? TinyFarmUiNode.ContainerBagEmpty : TinyFarmUiNode.ContainerChestEmpty],
                size: TextSize.Md, color: TinyFarmUiTheme.Text));
        }

        nodes.Add(StandardUI.Button("Previous", TinyFarmUiActions.ContainerPage(side, -1), left, 530, 128,
            disabled: offset == 0,
            style: TinyFarmUiTheme.Button(disabled: offset == 0)));
        nodes.Add(StandardUI.Button("Next", TinyFarmUiActions.ContainerPage(side, 1), left + 422, 530, 128,
            disabled: offset + TinyFarmGame.ContainerPageSize >= rows.Count,
            style: TinyFarmUiTheme.Button(disabled: offset + TinyFarmGame.ContainerPageSize >= rows.Count)));
        nodes.Add(StandardUI.Label($"{rows.Count} rows", left + 205, 538, 180, id: TinyFarmUiIds.Nodes[deposit ? TinyFarmUiNode.ContainerBagPage : TinyFarmUiNode.ContainerChestPage],
            size: TextSize.Md, color: TinyFarmUiTheme.Text));
    }
}
