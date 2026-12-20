using Aurelian.GameWorld2D;
using Aurelian.Spatial2D;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed class TinyFarmSliceArt
{
    internal static IReadOnlyList<GroundBrushStroke> FarmPathStrokes { get; } = Strokes(TinyFarmLandscape.FarmRoads);
    internal static IReadOnlyList<GroundBrushStroke> RiversidePathStrokes { get; } = Strokes(TinyFarmLandscape.RiversideRoads);

    private static GroundBrushStroke[] Strokes(IReadOnlyList<WorldPath> paths)
    {
        return paths.Select(path => new GroundBrushStroke(
            path.Centerline.Select(point => new WorldPoint2(point.X, point.Y)).ToArray(), path.Width / 2)).ToArray();
    }

    public TinyFarmSliceArt()
    {
        Garden = TinyFarmM24Assets.LoadResource("tinyfarm-garden",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/spring/garden.png"),
            "25cf89ddda2052d3c6b2ca901f91dbcfb1144674861e3f08528d83e8eab15352",
            SpriteSampling.Linear);
        GardenPoses = GridSpriteSheet.Import(Garden, 2, 2, 58);
        HearthHouse = TinyFarmM24Assets.LoadResource("tinyfarm-hearth-house",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/spring/hearth-house.png"),
            "9c2597f63925d839436849bee0e645cf30c79799a7f0ac0cc0b99adf528e2b8f",
            SpriteSampling.Linear);
        Title = TinyFarmM24Assets.LoadResource("tinyfarm-title-sleeping-spring",
            Path.Combine(AppContext.BaseDirectory, "Assets/GateA/title-sleeping-spring.png"),
            "78b1ae5809dd2873d96eb0e34fa7dccd01b5ec7c9b1a88e8abb6d44c8a63bf34",
            SpriteSampling.Linear);
        Gardener = TinyFarmM24Assets.LoadResource("tinyfarm-gardener-gate-a",
            Path.Combine(AppContext.BaseDirectory, "Assets/GateA/gardener.png"),
            "e37877db50de173e9287527fcd0ae055b52bb4122aa8745ab7a48f62e6165b0d",
            SpriteSampling.Linear);
        Poses = GridSpriteSheet.Import(Gardener, 4, 4, 64);
        Slime = TinyFarmM24Assets.LoadResource("tinyfarm-slime-gate-a",
            Path.Combine(AppContext.BaseDirectory, "Assets/GateA/slime.png"),
            "4186270097e953cabe582ffe3f2bb5ed041d746382f2e0c071dd986580100138",
            SpriteSampling.Linear);
        SlimePoses = GridSpriteSheet.Import(Slime, 4, 1, 50);
        Mara = TinyFarmM24Assets.LoadResource("tinyfarm-mara-walk-v1",
            Path.Combine(AppContext.BaseDirectory, "Assets/characters/mara-v1/walk-sheet.png"),
            "5c73b1bd16fb25464d70360db42ea8bcbc5eef7df45e60109523d6f2cd8b7f8b",
            SpriteSampling.Linear);
        MaraPoses = GridSpriteSheet.Import(Mara, 4, 4, 64);
        CropSheets =
        [
            TinyFarmM24Assets.LoadResource("tinyfarm-roots",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/calendar/roots.png"),
                "53d33f250da01c978fb10a27dc827db6bd233ab7feef07a2ceec7df3cf7680fd", SpriteSampling.Linear),
            TinyFarmM24Assets.LoadResource("tinyfarm-leaves",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/calendar/leaves.png"),
                "6660c04d7f4b283d1e8d7db6be8b31322497f84c69d81c6207aebdd6c2ac29c4", SpriteSampling.Linear)
        ];
        CropPoses = CropSheets.SelectMany(sheet => GridSpriteSheet.Import(sheet, 4, 3, 23)).ToArray();
        GiantSheets =
        [
            TinyFarmM24Assets.LoadResource("tinyfarm-giant-roots",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/giants/roots.png"),
                "4f6316f7cdf8767f0f12eb12a03489af77a043445cc9d04f082c21623438d858", SpriteSampling.Linear, alphaCutoff: 205),
            TinyFarmM24Assets.LoadResource("tinyfarm-giant-leaves",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/giants/leaves.png"),
                "8f811a5599624b0d9238535c2ad2593d693b2131a5e39727c5845969910eb838", SpriteSampling.Linear, alphaCutoff: 174)
        ];
        GiantPoses = GiantSheets.SelectMany(sheet => GridSpriteSheet.Import(sheet, 4, 3, 40)).ToArray();
        Fair = TinyFarmM24Assets.LoadResource("tinyfarm-fair",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/fair/show.png"),
            "fb850238d19fc37c7d96db1d9edf4e82686944db4ebba35b3500e35cfd3986a9", SpriteSampling.Linear);
        FieldTools = TinyFarmM24Assets.LoadResource("tinyfarm-fields",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/fields/tools.png"),
            "6c30ed0f466f04f7d686c042ce45489d120698a87af82baca97f98b76036edac", SpriteSampling.Linear);
        Dishes = TinyFarmM24Assets.LoadResource("tinyfarm-dishes",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/kitchen/dishes.png"),
            "b8d9fdfd7fb6a42653b141b7c49761ab67f9b6a2e2b3431acdeecc57e7e758e8", SpriteSampling.Linear);
        Floors = TinyFarmM24Assets.LoadResource("tinyfarm-floors-gate-a",
            Path.Combine(AppContext.BaseDirectory, "Assets/GateA/floors.png"),
            "2b03eeb10682918c1cd67f1560b9290881c1f178adae40f2f2ca1ad5cafbbd0c",
            SpriteSampling.Linear);
        Props = TinyFarmM24Assets.LoadResource("tinyfarm-props-gate-a",
            Path.Combine(AppContext.BaseDirectory, "Assets/GateA/props.png"),
            "1b0bcb6fc6cd8ac422ec199c392e5c77fe78fcb0c20ad6332edb985189ff682d",
            SpriteSampling.Linear);
        IReadOnlyList<SpriteFrameMetadata> imported = GridSpriteSheet.Import(Props, 4, 1, 48);
        double[] heights = [72, 52, 48, 44];
        PropPoses = imported.Select((pose, index) => pose with { Scale = heights[index] / pose.Height }).ToArray();
        FarmPath = GroundBrushRasterizer.Realize(new SpriteAssetId("opening-farm-path"), 18, 12, 64,
            FarmPathStrokes, 0xB9A67BC8);
        Bank = GroundBrushRasterizer.Realize(new SpriteAssetId("opening-river-bank"), 22, 14, 64,
            [new GroundBrushStroke([new(15, 0), new(15, 14)], 1.12)], 0xA5996EEF);
        River = GroundBrushRasterizer.Realize(new SpriteAssetId("opening-river-water"), 22, 14, 64,
            [new GroundBrushStroke([new(15, 0), new(15, 14)], .95)], 0x4C858DFF);
        WoodPath = GroundBrushRasterizer.Realize(new SpriteAssetId("opening-wood-path"), 22, 14, 64,
            [new GroundBrushStroke([new(2.5, 7.5), new(6, 8), new(13, 8), new(16.5, 8), new(18, 6), new(19.5, 2.5)], .62)], 0xB9A67BC8);
    }

    public SpriteAtlasResource Garden { get; }
    public IReadOnlyList<SpriteFrameMetadata> GardenPoses { get; }
    public SpriteAtlasResource HearthHouse { get; }
    public SpriteAtlasResource Title { get; }
    public SpriteAtlasResource Floors { get; }
    public SpriteAtlasResource Fair { get; }
    public SpriteAtlasResource FieldTools { get; }
    public SpriteAtlasResource Dishes { get; }
    public IReadOnlyList<SpriteAtlasResource> GiantSheets { get; }
    public IReadOnlyList<SpriteFrameMetadata> GiantPoses { get; }
    public IReadOnlyList<SpriteAtlasResource> CropSheets { get; }
    public IReadOnlyList<SpriteFrameMetadata> CropPoses { get; }
    public SpriteAtlasResource Props { get; }
    public IReadOnlyList<SpriteFrameMetadata> PropPoses { get; }
    public SpriteAtlasResource Bank { get; }
    public SpriteAtlasResource River { get; }
    public SpriteAtlasResource FarmPath { get; }
    public SpriteAtlasResource WoodPath { get; }
    public SpriteAtlasResource Mara { get; }
    public IReadOnlyList<SpriteFrameMetadata> MaraPoses { get; }
    public SpriteAtlasResource Slime { get; }
    public IReadOnlyList<SpriteFrameMetadata> SlimePoses { get; }
    public SpriteAtlasResource Gardener { get; }
    public IReadOnlyList<SpriteFrameMetadata> Poses { get; }
}
