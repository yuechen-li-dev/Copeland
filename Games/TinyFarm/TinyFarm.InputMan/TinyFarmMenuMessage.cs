using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum TinyFarmMenuCommand
{
    Close, NewGame, Resume, Inventory, Stats, Save, Load, Quit, Confirm,
    Search, Clear, Bag, Equipment, Primary, Previous, Next, AgentPrevious, AgentNext,
    Experiment, Kitchen, FirstLearnedRecipe, Craft, Eat, OrderSeed, RepairSpring, CycleSeed,
    Catalogue, OrderBed, Barter, Breakfast,
}

public enum TinyFarmContainerSide
{
    Bag,
    Chest,
}

public enum TinyFarmConfirmation
{
    Load,
    Quit,
}

public abstract record TinyFarmMenuMessage
{
    public sealed record Command(TinyFarmMenuCommand Kind) : TinyFarmMenuMessage;
    public sealed record SelectRow(TinyFarmInventoryKey Key) : TinyFarmMenuMessage;
    public sealed record Category(InventoryCategory Value) : TinyFarmMenuMessage;
    public sealed record Sort(InventorySort Value) : TinyFarmMenuMessage;
    public sealed record StatsGroup(string Value) : TinyFarmMenuMessage;
    public sealed record Breakfast(BreakfastFamily Family) : TinyFarmMenuMessage;
    public sealed record Swap(int Slot, int Step) : TinyFarmMenuMessage;
    public sealed record Method(KitchenTechnique Technique) : TinyFarmMenuMessage;
    public sealed record Recipe(CookingRecipeId Id) : TinyFarmMenuMessage;
    public sealed record Almanac(AlmanacButton Button) : TinyFarmMenuMessage;
    public sealed record Cellar(CellarButton Button) : TinyFarmMenuMessage;
    public sealed record Feast(FeastButton Button) : TinyFarmMenuMessage;
    public sealed record Grazing(GrazingButton Button) : TinyFarmMenuMessage;
    public sealed record Nursery(FamilyButton Button) : TinyFarmMenuMessage;
    public sealed record Wool(WoolButton Button) : TinyFarmMenuMessage;
    public sealed record Barn(BarnButton Button) : TinyFarmMenuMessage;
    public sealed record Pasture(PastureButton Button) : TinyFarmMenuMessage;
    public sealed record Glass(GlassButton Button) : TinyFarmMenuMessage;
    public sealed record Harbour(HarbourButton Button) : TinyFarmMenuMessage;
    public sealed record Ferry(FerryAction Action) : TinyFarmMenuMessage;
    public sealed record Lane(LaneButton Button) : TinyFarmMenuMessage;
    public sealed record Shop(TradePage Page) : TinyFarmMenuMessage;
    public sealed record Offer(int Index) : TinyFarmMenuMessage;
    public sealed record FriendAction(FriendButton Button) : TinyFarmMenuMessage;
    public sealed record Contest(ContestButton Button) : TinyFarmMenuMessage;
    public sealed record CategoryTab(int Index) : TinyFarmMenuMessage;
    public sealed record Festival(FestivalButton Button) : TinyFarmMenuMessage;
    public sealed record FairAction(FairChoice Choice) : TinyFarmMenuMessage;
    public sealed record GiantCrop(CropId Crop) : TinyFarmMenuMessage;
    public sealed record GiantAction(GiantChoice Choice) : TinyFarmMenuMessage;
    public sealed record Field(FieldAction Action) : TinyFarmMenuMessage;
    public sealed record Packet(CropId Id) : TinyFarmMenuMessage;
    public sealed record Ingredient(ProductId Product, int Delta) : TinyFarmMenuMessage;
    public sealed record MoveStack(bool Value) : TinyFarmMenuMessage;
    public sealed record ContainerPage(TinyFarmContainerSide Side, int Direction) : TinyFarmMenuMessage;
    public sealed record Transfer(TinyFarmContainerSide Side, TinyFarmInventoryKey Key) : TinyFarmMenuMessage;
}
