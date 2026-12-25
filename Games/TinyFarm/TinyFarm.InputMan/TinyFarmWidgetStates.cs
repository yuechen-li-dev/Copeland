using TinyFarm.Core;

namespace TinyFarm.InputMan;

internal sealed class TinyFarmTitleViewState
{
    public int Selection { get; set; }
}

internal sealed class TinyFarmSearchViewState
{
    public string Text { get; set; } = "";
}

internal sealed class TinyFarmInventoryViewState
{
    public InventoryCategory Category { get; set; }
    public InventorySort Sort { get; set; }
    public bool Descending { get; set; }
    public bool EquipmentOnly { get; set; }
    public TinyFarmInventoryKey? SelectedKey { get; set; }
    public int Offset { get; set; }
}

internal sealed class TinyFarmStatsViewState
{
    public ActorId Agent { get; set; } = TinyFarmIds.Player;
    public string Group { get; set; } = "Stats";
    public int Offset { get; set; }
}

internal sealed class TinyFarmPauseViewState
{
    public int Selection { get; set; }
    public TinyFarmConfirmation? Confirmation { get; set; }
}

internal sealed class TinyFarmCraftingViewState
{
    public BreakfastPage? Breakfast { get; set; }
    public CookingRecipeInput?[] BreakfastChoices { get; } = new CookingRecipeInput?[3];
    public KitchenTechnique Technique { get; set; }
    public CookingRecipeId? Pinned { get; set; }
    public string Advice { get; set; } = "";
    public Dictionary<ProductId, int> Inputs { get; } = new();
    public SceneObjectId? Station { get; set; }
    public CookingRecipeId? SelectedRecipe { get; set; }
    public int IngredientRow { get; set; } = -1;
}

internal sealed class TinyFarmContainerViewState
{
    public bool Catalogue { get; set; }
    public bool BuyBed { get; set; }
    public ActorId? Container { get; set; }
    public bool MoveStack { get; set; }
    public bool DepositSide { get; set; } = true;
    public int PlayerOffset { get; set; }
    public int ChestOffset { get; set; }
    public int Selection { get; set; }
}
