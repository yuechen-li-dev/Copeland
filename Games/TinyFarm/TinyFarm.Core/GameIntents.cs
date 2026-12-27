using System.Text.Json.Serialization;

namespace TinyFarm.Core;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(MoveIntent), "move")]
[JsonDerivedType(typeof(NavigateToAnchorIntent), "navigate-anchor")]
[JsonDerivedType(typeof(AnchorReachedIntent), "anchor-reached")]
[JsonDerivedType(typeof(AnchorNavigationFailedIntent), "anchor-failed")]
[JsonDerivedType(typeof(SpatialMoveIntent), "spatial-move")]
[JsonDerivedType(typeof(InteractIntent), "interact")]
[JsonDerivedType(typeof(LookIntent), "look")]
[JsonDerivedType(typeof(TalkIntent), "talk")]
[JsonDerivedType(typeof(TakeIntent), "take")]
[JsonDerivedType(typeof(GiveIntent), "give")]
[JsonDerivedType(typeof(BuyIntent), "buy-item")]
[JsonDerivedType(typeof(SellIntent), "sell-item")]
[JsonDerivedType(typeof(BuyProductIntent), "buy-product")]
[JsonDerivedType(typeof(SellProductIntent), "sell-product")]
[JsonDerivedType(typeof(PlantIntent), "plant")]
[JsonDerivedType(typeof(WaterIntent), "water")]
[JsonDerivedType(typeof(HarvestIntent), "harvest")]
[JsonDerivedType(typeof(GatherIntent), "gather")]
[JsonDerivedType(typeof(CookIntent), "cook")]
[JsonDerivedType(typeof(CraftIntent), "craft")]
[JsonDerivedType(typeof(ReadRecipeIntent), "read-recipe")]
[JsonDerivedType(typeof(ChopIntent), "chop")]
[JsonDerivedType(typeof(AttackIntent), "attack")]
[JsonDerivedType(typeof(SelectHotbarSlotIntent), "select-hotbar")]
[JsonDerivedType(typeof(UseSelectedIntent), "use-selected")]
[JsonDerivedType(typeof(WaitIntent), "wait")]
[JsonDerivedType(typeof(CompleteSupperIntent), "complete-supper")]
[JsonDerivedType(typeof(SliceTickIntent), "slice-tick")]
[JsonDerivedType(typeof(SwordIntent), "sword")]
[JsonDerivedType(typeof(DodgeIntent), "dodge")]
[JsonDerivedType(typeof(EatIntent), "eat")]
[JsonDerivedType(typeof(SleepIntent), "sleep")]
[JsonDerivedType(typeof(SetEquipmentIntent), "set-equipment")]
[JsonDerivedType(typeof(OpenContainerIntent), "open-container")]
[JsonDerivedType(typeof(CloseContainerIntent), "close-container")]
[JsonDerivedType(typeof(TransferContainerIntent), "transfer-container")]
[JsonDerivedType(typeof(OrderSeedIntent), "order-seed")]
[JsonDerivedType(typeof(BreedGiantIntent), "breed-giant")]
[JsonDerivedType(typeof(SowGiantIntent), "sow-giant")]
[JsonDerivedType(typeof(TradeIntent), "local-trade")]
[JsonDerivedType(typeof(OfferGiftIntent), "offer-gift")]
[JsonDerivedType(typeof(ShareMemoryIntent), "share-memory")]
[JsonDerivedType(typeof(FillRequestIntent), "fill-request")]
[JsonDerivedType(typeof(DisplayGiantIntent), "display-giant")]
[JsonDerivedType(typeof(TableIntent), "changing-table")]
[JsonDerivedType(typeof(SeedExchangeIntent), "seed-exchange")]
[JsonDerivedType(typeof(GrandIntent), "grand-vintage")]
[JsonDerivedType(typeof(HostTastingIntent), "host-tasting")]
[JsonDerivedType(typeof(CookTogetherIntent), "cook-together")]
[JsonDerivedType(typeof(MasterIntent), "master")]
[JsonDerivedType(typeof(VaultIntent), "vault")]
[JsonDerivedType(typeof(FruitIntent), "fruit")]
[JsonDerivedType(typeof(BrewIntent), "brew")]
[JsonDerivedType(typeof(CellarIntent), "cellar")]
[JsonDerivedType(typeof(FeastIntent), "feast")]
[JsonDerivedType(typeof(GrazingIntent), "grazing")]
[JsonDerivedType(typeof(DairyIntent), "dairy")]
[JsonDerivedType(typeof(WoolIntent), "wool")]
[JsonDerivedType(typeof(DigIntent), "woodland-dig")]
[JsonDerivedType(typeof(StudyIntent), "field-study")]
[JsonDerivedType(typeof(ContestIntent), "contest")]
[JsonDerivedType(typeof(NurseryIntent), "nursery")]
[JsonDerivedType(typeof(BurrowIntent), "guild-burrow")]
[JsonDerivedType(typeof(BarnIntent), "barn")]
[JsonDerivedType(typeof(PastureIntent), "pasture")]
[JsonDerivedType(typeof(GlassIntent), "glass-garden")]
[JsonDerivedType(typeof(HarbourIntent), "harbour")]
[JsonDerivedType(typeof(FerryIntent), "ferry")]
[JsonDerivedType(typeof(RestoreCottageIntent), "restore-cottage")]
[JsonDerivedType(typeof(CollectPacketIntent), "collect-packet")]
[JsonDerivedType(typeof(FestivalIntent), "festival-activity")]
[JsonDerivedType(typeof(EnterFairIntent), "enter-fair")]
[JsonDerivedType(typeof(MarkSpecimenIntent), "mark-specimen")]
[JsonDerivedType(typeof(FieldIntent), "field")]
[JsonDerivedType(typeof(ChargeIntent), "charge")]
[JsonDerivedType(typeof(SelectSeedIntent), "select-seed")]
[JsonDerivedType(typeof(RepairSpringIntent), "repair-spring")]
public abstract record GameIntent;

public sealed record SetEquipmentIntent(EquipmentSlot Slot, ItemId? Item) : GameIntent;

public sealed record CompleteSupperIntent : GameIntent;

public sealed record MoveIntent(LocationId Destination) : GameIntent;

public sealed record NavigateToAnchorIntent(SceneAnchorId Anchor) : GameIntent;

public sealed record AnchorReachedIntent(SceneAnchorId Anchor) : GameIntent;

public sealed record AnchorNavigationFailedIntent(SceneAnchorId Anchor, string Detail) : GameIntent;

public sealed record SpatialMoveIntent(int DeltaX, int DeltaY, int Distance = 1) : GameIntent;

public sealed record InteractIntent(SceneObjectId? Target = null) : GameIntent;

public sealed record LookIntent : GameIntent;

public sealed record TalkIntent(ActorId Target) : GameIntent;

public sealed record TakeIntent(ItemId Item) : GameIntent;

public sealed record GiveIntent(ItemId Item, ActorId Target) : GameIntent;

public sealed record BuyIntent(ItemId Item) : GameIntent;

public sealed record SellIntent(ItemId Item) : GameIntent;

public sealed record BuyProductIntent(ProductId Product) : GameIntent;

public sealed record SellProductIntent(ProductId Product) : GameIntent;

public sealed record PlantIntent(FarmPlotId Plot, CropId Crop,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Cell = null) : GameIntent;

public sealed record WaterIntent(FarmPlotId Plot) : GameIntent;

public sealed record HarvestIntent(FarmPlotId Plot,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Cell = null) : GameIntent;

public sealed record GatherIntent(ForageNodeId Node) : GameIntent;

public sealed record CookIntent(SceneObjectId Station, CookingRecipeId Recipe) : GameIntent;
public sealed record CraftIntent(SceneObjectId Station, IReadOnlyList<CookingRecipeInput> Inputs,
    CookingRecipeId? Recipe = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    KitchenTechnique Technique = KitchenTechnique.Home) : GameIntent;
public sealed record ReadRecipeIntent(ItemId Item) : GameIntent;

public sealed record ChopIntent(TreeId Tree) : GameIntent;

public sealed record AttackIntent(EnemyId Enemy) : GameIntent;

public sealed record SelectHotbarSlotIntent(HotbarSlotId Slot) : GameIntent;

public sealed record UseSelectedIntent : GameIntent;

public sealed record WaitIntent(int Minutes) : GameIntent;

public enum IntentSourceKind
{
    Human,
    Dominatus,
    Replay
}

public sealed record IntentEnvelope(ActorId Actor, GameIntent Intent, int SubmittedAt, long Sequence, IntentSourceKind Source);

public enum IntentResultStatus
{
    Accepted,
    Rejected,
    NoOp
}

public enum IntentReason
{
    None,
    UnknownActor,
    UnknownTarget,
    UnknownItem,
    UnknownCrop,
    UnknownPlot,
    NotAdjacent,
    TargetAbsent,
    ItemAbsent,
    ItemNotOwned,
    NotForSale,
    InsufficientFunds,
    StoreClosed,
    InvalidWait,
    AlreadyThere,
    PlotOccupied,
    PlotEmpty,
    WrongLocation,
    CropImmature,
    AlreadyWatered,
    StockUnavailable,
    InvalidMovement,
    MovementBlocked,
    NoInteraction,
    NoInteractionTarget,
    NavigationFailed,
    MissingAnchor,
    AnchorUnreachable,
    InvalidAnchorRealization,
    InvalidHotbarSlot,
    ItemOutOfRange,
    ItemNotGround,
    NoSelectedBinding,
    SelectedBindingUnavailable,
    UnsupportedSelectedUse,
    WrongTargetKind,
    UnknownForageNode,
    ForageWrongScene,
    ForageOutOfRange,
    AlreadyDepleted,
    UnknownRecipe,
    WrongStation,
    StationWrongScene,
    StationOutOfRange,
    MissingIngredient,
    UnknownTree,
    TreeWrongScene,
    TreeOutOfRange,
    MissingAxe,
    WrongTool,
    UnknownEnemy,
    EnemyWrongScene,
    EnemyOutOfRange,
    MissingSword,
    WrongWeapon,
    AlreadyDefeated,
    SupperNotReady,
    SupperAlreadyCompleted,
    InvalidCraftInputs,
    RecipeNotKnown,
    InsufficientSpirit,
    ExperimentFailed,
    InventoryFull,
    RpgUnavailable,
    ContainerUnavailable,
    ContainerClosed,
    KeyItemProtected,
    EquippedItemProtected,
    InvalidTransfer,
    DeliveriesMissing,
    AlreadyRepaired,
    UncultivableGround,
    InvalidCell,
    SoilResting,
    FieldUnavailable,
    NoToolTargets,
    GiantLocked,
    FairClosed,
    AlreadyEntered,
    RequestComplete,
    SpecimenDisplayed,
    GiftAlreadyOffered,
    UnsuitableGift,
    MemoryUnavailable,
    TradeUnavailable,
    InvalidFestivalChoice,
    ProjectUnavailable,
    FerryUnavailable,
    ExchangeUnavailable,
    TableUnavailable,
    HarbourUnavailable,
    GlassUnavailable,
    FeastUnavailable,
    CellarUnavailable,
    PastureUnavailable,
    BarnUnavailable,
    GrazingUnavailable,
    DairyUnavailable,
    WoolUnavailable,
    BurrowUnavailable,
    NurseryUnavailable,
    StudyUnavailable,
    MarkMismatch
}

public enum GameEventKind
{
    Looked,
    ActorMoved,
    Conversation,
    ItemTaken,
    ItemGiven,
    ItemBought,
    ItemSold,
    TimeAdvanced,
    FavorAdvanced,
    CropPlanted,
    PlotWatered,
    CropAdvanced,
    CropHarvested,
    DayStarted,
    ShopRestocked,
    SceneExited,
    SceneEntered,
    InteractionTargeted,
    AnchorReached,
    HotbarSlotSelected,
    ForageGathered,
    RecipeCooked,
    TreeChopped,
    EnemyDefeated,
    SwordStarted,
    SwordConnected,
    PlayerHurt,
    PlayerHealed,
    PlayerDodged,
    PlayerRescued,
    PlayerReturnedForRest,
    EquipmentChanged,
    CraftingStationOpened,
    RecipeLearned,
    SpiritSpent,
    SpiritRecovered,
    SkillPracticed,
    CraftingExhausted,
    CraftExperimentFailed,
    ContainerOpened,
    ContainerClosed,
    ContainerTransferred,
    ShipmentCollected,
    SpringRepaired,
    BedTilled,
    BedLifted,
    SeedSelected,
    FieldTended,
    ToolCharged,
    GiantSeedBred,
    GiantHarvested,
    SpecimenMarked,
    RequestFilled,
    DisplayChanged,
    RibbonAwarded,
    GiftOffered,
    MemoryShared,
    TradeCompleted,
    FestivalJoined,
    RestorationStarted,
    HouseholdArrived,
    PacketCollected,
    LandingChanged,
    FerryCalled,
    CargoExchanged,
    SeedExchanged,
    TableChanged,
    HarbourChanged,
    GlassChanged,
    FeastChanged,
    CellarChanged,
    PastureChanged,
    BarnChanged,
    GrazingChanged,
    DairyChanged,
    WoolChanged,
    BurrowChanged,
    ContestJudged,
    NurseryChanged,
    GuardBlocked,
    FieldGuideChanged
}

public enum DialogueTopic
{
    Greeting,
    RequestLetterDelivery,
    EliasReceivesLetter,
    FavorThanks,
    ShopGreeting,
    HarvestComment,
    WeekComment
}

public sealed record GameEvent(
    GameEventKind Kind,
    ActorId Actor,
    ActorId? Target = null,
    ItemId? Item = null,
    LocationId? Location = null,
    int Amount = 0,
    DialogueTopic? Dialogue = null,
    FavorStage? Favor = null,
    ProductId? Product = null,
    CropId? Crop = null,
    FarmPlotId? Plot = null,
    int? Day = null,
    SceneId? Scene = null,
    SceneRouteId? Route = null,
    SceneObjectId? SceneObject = null,
    SceneAnchorId? Anchor = null,
    ForageNodeId? ForageNode = null,
    CookingRecipeId? Recipe = null,
    [property: System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    TreeId? Tree = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    EnemyId? Enemy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    EnemyKind? EnemyKind = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TinyFarmSkill? Skill = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Cell = null);

public sealed record IntentResult(IntentEnvelope Envelope, IntentResultStatus Status, IntentReason Reason, IReadOnlyList<GameEvent> Events);

public sealed record ResolutionBatchResult(TinyFarmState State, IReadOnlyList<IntentResult> Results);
