using Machina.Core.Actions;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

/// <summary>Game messages and stable diagnostic aliases. Dispatch never interprets the aliases.</summary>
public static class TinyFarmUiActions
{
    public static readonly UiAction<TinyFarmMenuMessage> Close = Command("close", TinyFarmMenuCommand.Close);
    public static readonly UiAction<TinyFarmMenuMessage> NewGame = Command("new-game", TinyFarmMenuCommand.NewGame);
    public static readonly UiAction<TinyFarmMenuMessage> Resume = Command("resume", TinyFarmMenuCommand.Resume);
    public static readonly UiAction<TinyFarmMenuMessage> Inventory = Command("inventory", TinyFarmMenuCommand.Inventory);
    public static readonly UiAction<TinyFarmMenuMessage> Stats = Command("stats", TinyFarmMenuCommand.Stats);
    public static readonly UiAction<TinyFarmMenuMessage> Save = Command("save", TinyFarmMenuCommand.Save);
    public static readonly UiAction<TinyFarmMenuMessage> Load = Command("load", TinyFarmMenuCommand.Load);
    public static readonly UiAction<TinyFarmMenuMessage> Quit = Command("quit", TinyFarmMenuCommand.Quit);
    public static readonly UiAction<TinyFarmMenuMessage> Confirm = Command("confirm", TinyFarmMenuCommand.Confirm);
    public static readonly UiAction<TinyFarmMenuMessage> Search = Command("search", TinyFarmMenuCommand.Search);
    public static readonly UiAction<TinyFarmMenuMessage> Clear = Command("clear", TinyFarmMenuCommand.Clear);
    public static readonly UiAction<TinyFarmMenuMessage> Bag = Command("bag", TinyFarmMenuCommand.Bag);
    public static readonly UiAction<TinyFarmMenuMessage> Equipment = Command("equipment", TinyFarmMenuCommand.Equipment);
    public static readonly UiAction<TinyFarmMenuMessage> Barter = Command("barter", TinyFarmMenuCommand.Barter);
    public static readonly UiAction<TinyFarmMenuMessage> Primary = Command("primary", TinyFarmMenuCommand.Primary);
    public static readonly UiAction<TinyFarmMenuMessage> Previous = Command("previous", TinyFarmMenuCommand.Previous);
    public static readonly UiAction<TinyFarmMenuMessage> Next = Command("next", TinyFarmMenuCommand.Next);
    public static readonly UiAction<TinyFarmMenuMessage> AgentPrevious = Command("agent:previous", TinyFarmMenuCommand.AgentPrevious);
    public static readonly UiAction<TinyFarmMenuMessage> AgentNext = Command("agent:next", TinyFarmMenuCommand.AgentNext);
    public static readonly UiAction<TinyFarmMenuMessage> Breakfast = Command("breakfast", TinyFarmMenuCommand.Breakfast);
    public static readonly UiActionFamily<BreakfastFamily, TinyFarmMenuMessage> BreakfastPages = new(
        new UiActionId("breakfast-page"), value => value.ToString().ToLowerInvariant(),
        value => new TinyFarmMenuMessage.Breakfast(value));
    public static readonly UiActionFamily<int, TinyFarmMenuMessage> SwapBack = new(
        new UiActionId("swap-back"), value => value.ToString(), value => new TinyFarmMenuMessage.Swap(value, -1));
    public static readonly UiActionFamily<int, TinyFarmMenuMessage> SwapNext = new(
        new UiActionId("swap-next"), value => value.ToString(), value => new TinyFarmMenuMessage.Swap(value, 1));
    public static readonly UiAction<TinyFarmMenuMessage> Kitchen = Command("kitchen", TinyFarmMenuCommand.Kitchen);
    public static readonly UiActionFamily<KitchenTechnique, TinyFarmMenuMessage> Methods = new(
        new UiActionId("method"), value => value.ToString().ToLowerInvariant(), value => new TinyFarmMenuMessage.Method(value));
    public static readonly UiAction<TinyFarmMenuMessage> Experiment = Command("experiment", TinyFarmMenuCommand.Experiment);
    public static readonly UiAction<TinyFarmMenuMessage> FirstLearnedRecipe = Command("recipe", TinyFarmMenuCommand.FirstLearnedRecipe);
    public static readonly UiAction<TinyFarmMenuMessage> Craft = Command("craft", TinyFarmMenuCommand.Craft);
    public static readonly UiAction<TinyFarmMenuMessage> Eat = Command("eat", TinyFarmMenuCommand.Eat);
    public static readonly UiAction<TinyFarmMenuMessage> OrderSeed = Command("order-seed", TinyFarmMenuCommand.OrderSeed);
    public static readonly UiAction<TinyFarmMenuMessage> CycleSeed = Command("cycle-seed", TinyFarmMenuCommand.CycleSeed);
    public static readonly UiAction<TinyFarmMenuMessage> Catalogue = Command("catalogue", TinyFarmMenuCommand.Catalogue);
    public static readonly UiAction<TinyFarmMenuMessage> OrderBed = Command("order-bed", TinyFarmMenuCommand.OrderBed);
    public static readonly UiActionFamily<AlmanacButton, TinyFarmMenuMessage> Almanac = new(
        new UiActionId("almanac"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Almanac(button));
    public static readonly UiActionFamily<CellarButton, TinyFarmMenuMessage> Cellar = new(
        new UiActionId("cellar"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Cellar(button));
    public static readonly UiActionFamily<FeastButton, TinyFarmMenuMessage> Feast = new(
        new UiActionId("feast"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Feast(button));
    public static readonly UiActionFamily<GrazingButton, TinyFarmMenuMessage> Grazing = new(
        new UiActionId("grazing"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Grazing(button));
    public static readonly UiActionFamily<FamilyButton, TinyFarmMenuMessage> Family = new(
        new UiActionId("family"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Nursery(button));
    public static readonly UiActionFamily<WoolButton, TinyFarmMenuMessage> Wool = new(
        new UiActionId("wool"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Wool(button));
    public static readonly UiActionFamily<BarnButton, TinyFarmMenuMessage> Barn = new(
        new UiActionId("barn"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Barn(button));
    public static readonly UiActionFamily<PastureButton, TinyFarmMenuMessage> Pasture = new(
        new UiActionId("pasture"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Pasture(button));
    public static readonly UiActionFamily<GlassButton, TinyFarmMenuMessage> Glass = new(
        new UiActionId("glass"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Glass(button));
    public static readonly UiActionFamily<HarbourButton, TinyFarmMenuMessage> Harbour = new(
        new UiActionId("harbour"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Harbour(button));
    public static readonly UiActionFamily<FerryAction, TinyFarmMenuMessage> Ferry = new(
        new UiActionId("ferry"), action => action.ToString().ToLowerInvariant(),
        action => new TinyFarmMenuMessage.Ferry(action));
    public static readonly UiActionFamily<LaneButton, TinyFarmMenuMessage> Lane = new(
        new UiActionId("lane"), button => button.ToString().ToLowerInvariant(), button => new TinyFarmMenuMessage.Lane(button));
    public static readonly UiActionFamily<TradePage, TinyFarmMenuMessage> Shops = new(
        new UiActionId("shop"), page => page.ToString().ToLowerInvariant(), page => new TinyFarmMenuMessage.Shop(page));
    public static readonly UiActionFamily<int, TinyFarmMenuMessage> Offers = new(
        new UiActionId("offer"), index => index.ToString(), index => new TinyFarmMenuMessage.Offer(index));
    public static readonly UiActionFamily<FriendButton, TinyFarmMenuMessage> FriendActions = new(
        new UiActionId("friend"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.FriendAction(button));
    public static readonly UiActionFamily<ContestButton, TinyFarmMenuMessage> Contest = new(
        new UiActionId("contest"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Contest(button));
    public static readonly UiActionFamily<int, TinyFarmMenuMessage> CategoriesAtFair = new(
        new UiActionId("show-class"), index => index.ToString(), index => new TinyFarmMenuMessage.CategoryTab(index));
    public static readonly UiActionFamily<FestivalButton, TinyFarmMenuMessage> Festival = new(
        new UiActionId("festival"), button => button.ToString().ToLowerInvariant(),
        button => new TinyFarmMenuMessage.Festival(button));
    public static readonly UiActionFamily<FairChoice, TinyFarmMenuMessage> FairActions = new(
        new UiActionId("fair"), choice => choice.ToString().ToLowerInvariant(), choice => new TinyFarmMenuMessage.FairAction(choice));
    public static readonly UiActionFamily<CropId, TinyFarmMenuMessage> GiantCrops = new(
        new UiActionId("giant-crop"), crop => crop.Value, crop => new TinyFarmMenuMessage.GiantCrop(crop));
    public static readonly UiActionFamily<GiantChoice, TinyFarmMenuMessage> GiantActions = new(
        new UiActionId("giant"), choice => choice.ToString().ToLowerInvariant(), choice => new TinyFarmMenuMessage.GiantAction(choice));
    public static readonly UiActionFamily<FieldAction, TinyFarmMenuMessage> Fields = new(
        new UiActionId("field"), value => value.ToString().ToLowerInvariant(), value => new TinyFarmMenuMessage.Field(value));
    public static readonly UiActionFamily<CropId, TinyFarmMenuMessage> Packets = new(
        new UiActionId("packet"), value => value.Value, value => new TinyFarmMenuMessage.Packet(value));
    public static readonly UiAction<TinyFarmMenuMessage> RepairSpring = Command("repair-spring", TinyFarmMenuCommand.RepairSpring);

    public static readonly UiActionFamily<InventoryCategory, TinyFarmMenuMessage> Categories = new(
        new UiActionId("category"), value => value.ToString(), value => new TinyFarmMenuMessage.Category(value));
    public static readonly UiActionFamily<InventorySort, TinyFarmMenuMessage> Sorts = new(
        new UiActionId("sort"), value => value.ToString().ToLowerInvariant(), value => new TinyFarmMenuMessage.Sort(value));
    public static readonly UiActionFamily<string, TinyFarmMenuMessage> StatsGroups = new(
        new UiActionId("group"), value => value, value => new TinyFarmMenuMessage.StatsGroup(value));
    public static readonly UiActionFamily<CookingRecipeId, TinyFarmMenuMessage> Recipes = new(
        new UiActionId("recipe"), value => value.Value, value => new TinyFarmMenuMessage.Recipe(value));
    public static readonly UiActionFamily<ProductId, TinyFarmMenuMessage> AddIngredients = new(
        new UiActionId("add"), value => value.Value, value => new TinyFarmMenuMessage.Ingredient(value, 1));
    public static readonly UiActionFamily<ProductId, TinyFarmMenuMessage> RemoveIngredients = new(
        new UiActionId("remove"), value => value.Value, value => new TinyFarmMenuMessage.Ingredient(value, -1));

    public static UiAction<TinyFarmMenuMessage> SelectRow(TinyFarmInventoryKey key)
    {
        return UiAction.Typed<TinyFarmMenuMessage>(InventoryId(new UiActionId("row"), key), new TinyFarmMenuMessage.SelectRow(key));
    }

    public static UiAction<TinyFarmMenuMessage> MoveStack(bool value)
    {
        return UiAction.Typed<TinyFarmMenuMessage>(new UiActionId("quantity").Child(value ? "stack" : "one"),
            new TinyFarmMenuMessage.MoveStack(value));
    }

    public static UiAction<TinyFarmMenuMessage> ContainerPage(TinyFarmContainerSide side, int direction)
    {
        if (direction is not (-1 or 1))
        {
            throw new ArgumentOutOfRangeException(nameof(direction));
        }
        UiActionId id = new UiActionId("page").Child(side.ToString().ToLowerInvariant())
            .Child(direction > 0 ? "next" : "previous");
        return UiAction.Typed<TinyFarmMenuMessage>(id, new TinyFarmMenuMessage.ContainerPage(side, direction));
    }

    public static UiAction<TinyFarmMenuMessage> Transfer(TinyFarmContainerSide side, TinyFarmInventoryKey key)
    {
        UiActionId root = new(side == TinyFarmContainerSide.Bag ? "deposit" : "withdraw");
        return UiAction.Typed<TinyFarmMenuMessage>(InventoryId(root, key), new TinyFarmMenuMessage.Transfer(side, key));
    }

    private static UiActionId InventoryId(UiActionId root, TinyFarmInventoryKey key)
    {
        return key switch
        {
            TinyFarmInventoryKey.Item item => root.Child("item").Child(item.Id.Value),
            TinyFarmInventoryKey.Product product => root.Child("product").Child(product.Id.Value),
            _ => throw new ArgumentOutOfRangeException(nameof(key)),
        };
    }

    private static UiAction<TinyFarmMenuMessage> Command(string name, TinyFarmMenuCommand command)
    {
        return UiAction.Typed<TinyFarmMenuMessage>(new UiActionId(name), new TinyFarmMenuMessage.Command(command));
    }
}
