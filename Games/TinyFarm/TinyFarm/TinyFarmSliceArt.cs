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
        Supper = TinyFarmM24Assets.LoadResource("tinyfarm-mara-supper",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/spring/supper.png"),
            "623432db0354958681fc5b0de849a25ec71a82dd61e118edafff4e718bc2acd9",
            SpriteSampling.Linear);
        HearthHouse = TinyFarmM24Assets.LoadResource("tinyfarm-hearth-house",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/spring/hearth-house.png"),
            "9c2597f63925d839436849bee0e645cf30c79799a7f0ac0cc0b99adf528e2b8f",
            SpriteSampling.Linear);
        HearthRain = TinyFarmM24Assets.LoadResource("tinyfarm-hearth-rain",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/spring/hearth-rain.png"),
            "1aa268b2fefaa215965477418008db2b2935683b421295c418b0145499cacb61",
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
        Larder = TinyFarmM24Assets.LoadResource("tinyfarm-gold-larder",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/gold/larder.png"),
                "697009b0cffe8996bbcd3b3cf8d1a3d1933d6c4b2919bf2f2857f53c347c70a6", SpriteSampling.Linear, alphaCutoff: 72);
        CropSheets =
        [
            TinyFarmM24Assets.LoadResource("tinyfarm-roots",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/calendar/roots.png"),
                "53d33f250da01c978fb10a27dc827db6bd233ab7feef07a2ceec7df3cf7680fd", SpriteSampling.Linear),
            TinyFarmM24Assets.LoadResource("tinyfarm-leaves",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/calendar/leaves.png"),
                "6660c04d7f4b283d1e8d7db6be8b31322497f84c69d81c6207aebdd6c2ac29c4", SpriteSampling.Linear),
            TinyFarmM24Assets.LoadResource("tinyfarm-exchange-crops",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/exchange/crops.png"),
                "5083caefa94799032655585fc8c871386bfd8be4b17ed9f50603195e954c295c", SpriteSampling.Linear),
            TinyFarmM24Assets.LoadResource("tinyfarm-gold-staples",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/gold/staples.png"),
                "a113a60df38865a16ba9dd5685e022a8327a7b19dae39c536ddcc01fc5e49ecd", SpriteSampling.Linear, alphaCutoff: 72),
            TinyFarmM24Assets.LoadResource("tinyfarm-gold-press",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/gold/press.png"),
                "cbf68bada7983f4c844a6372e6f34e400298834643ea465673f77a7fee737892", SpriteSampling.Linear, alphaCutoff: 72)
        ];
        CropPoses = CropSheets.SelectMany((sheet, index) => GridSpriteSheet.Import(sheet, 4, index switch { 0 or 1 => 3, 2 => 2, _ => 4 }, 23)).ToArray();
        GiantSheets =
        [
            TinyFarmM24Assets.LoadResource("tinyfarm-giant-roots",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/giants/roots.png"),
                "4f6316f7cdf8767f0f12eb12a03489af77a043445cc9d04f082c21623438d858", SpriteSampling.Linear, alphaCutoff: 205),
            TinyFarmM24Assets.LoadResource("tinyfarm-giant-leaves",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/giants/leaves.png"),
                "8f811a5599624b0d9238535c2ad2593d693b2131a5e39727c5845969910eb838", SpriteSampling.Linear, alphaCutoff: 174),
            TinyFarmM24Assets.LoadResource("tinyfarm-exchange-giants",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/exchange/giants.png"),
                "b613f381ef634c3ee964dece84bd9817a67471f08397adf38c64478816dcc86a", SpriteSampling.Linear),
            TinyFarmM24Assets.LoadResource("tinyfarm-gold-prize-staples",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/gold/prize-staples.png"),
                "84697794848d8ebeeb54a0ac96ce6eef4246360a83543464699f14494a6aa643", SpriteSampling.Linear, alphaCutoff: 72),
            TinyFarmM24Assets.LoadResource("tinyfarm-gold-prize-press",
                Path.Combine(AppContext.BaseDirectory, "Assets/art/gold/prize-press.png"),
                "8c3c463a40cf14a69c18fb6cd236747227938422531b6efde21d971e289477e7", SpriteSampling.Linear, alphaCutoff: 72)
        ];
        GiantPoses = GiantSheets.SelectMany((sheet, index) => GridSpriteSheet.Import(sheet, 4, index switch { 0 or 1 => 3, 2 => 2, _ => 4 }, 40)).ToArray();
        Woodland = SeasonSheet("woodland", "42345beb64820c4ed1692fddbda95d4124567fdcd471e9f0236d2dfd4687932f", 115);
        Canopies = SeasonSheet("canopies", "b7bd43639ea63046ccd53c4773afa539c502b9dadb7139d2d2e093390cf0584a", 118);
        CanopyPoses = GridSpriteSheet.Import(Canopies, 2, 2, TinyFarmPainterlyPolicy.TreeHeightAt48PixelsPerMetre);
        Tufts = SeasonSheet("tufts", "c1b1c81ef9a015c52d415b42eef4a75425f36c420bc62c70fd6c3627492644ab", 108);
        TuftPoses = GridSpriteSheet.Import(Tufts, 2, 2, 21);
        SnowHouse = SeasonSheet("cottage", "ffd2c321d153b9e7fee844136b211e1f661b70b9b5beb5cdcba20f583e3e9dda", 85);
        SnowHousePose = GridSpriteSheet.Import(SnowHouse, 1, 1, TinyFarmPainterlyPolicy.FarmhouseHeightAt48PixelsPerMetre)[0];
        Fair = TinyFarmM24Assets.LoadResource("tinyfarm-fair",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/fair/show.png"),
            "fb850238d19fc37c7d96db1d9edf4e82686944db4ebba35b3500e35cfd3986a9", SpriteSampling.Linear);
        Commerce = TinyFarmM24Assets.LoadResource("tinyfarm-commerce",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/commerce-v4.png"),
            "fbfa7b259d6e6ce2daf1f1736dba115bf007d1c493f3f1cf6eed52488b8d9ad4", SpriteSampling.Linear);
        FieldTools = TinyFarmM24Assets.LoadResource("tinyfarm-fields",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/fields/tools.png"),
            "6c30ed0f466f04f7d686c042ce45489d120698a87af82baca97f98b76036edac", SpriteSampling.Linear);
        Techniques = TinyFarmM24Assets.LoadResource("tinyfarm-kitchen-techniques",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/kitchen/techniques.png"),
            "77b04def006d46084f5ce30eebaca8f2e1afde93c40436a1083e1f611f60e6ce", SpriteSampling.Linear);
        Discoveries = TinyFarmM24Assets.LoadResource("tinyfarm-kitchen-discoveries",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/kitchen/discoveries.png"),
            "3eb9f39ebb97ada839f68ac911968df30d213445473dfa6303a5c53aa3c03d16", SpriteSampling.Linear);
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
            [
                new GroundBrushStroke([new(2.5, 7.5), new(6, 8), new(13, 8), new(16.5, 8), new(18, 6), new(19.5, 2.5)], .62),
                new GroundBrushStroke([new(16.5, 8), new(17.6, 8.35), new(19.5, 9.5)], .68)
            ], 0xB9A67BC8);
    }

    public SpriteAtlasResource Garden { get; }
    public IReadOnlyList<SpriteFrameMetadata> GardenPoses { get; }
    public SpriteAtlasResource HearthHouse { get; }
    public SpriteAtlasResource HearthRain { get; }
    public SpriteAtlasResource Title { get; }
    public SpriteAtlasResource Supper { get; }
    public SpriteAtlasResource Floors { get; }
    private static SpriteAtlasResource SeasonSheet(string name, string hash, byte cutoff)
    {
        return TinyFarmM24Assets.LoadResource("tinyfarm-" + name,
            Path.Combine(AppContext.BaseDirectory, "Assets", "art", "seasons", name + ".png"),
            hash, SpriteSampling.Linear, alphaCutoff: cutoff);
    }

    public SpriteAtlasResource Woodland { get; }
    public SpriteAtlasResource Canopies { get; }
    public IReadOnlyList<SpriteFrameMetadata> CanopyPoses { get; }
    public SpriteAtlasResource Tufts { get; }
    public IReadOnlyList<SpriteFrameMetadata> TuftPoses { get; }
    public SpriteAtlasResource SnowHouse { get; }
    public SpriteFrameMetadata SnowHousePose { get; }
    public SpriteAtlasResource Fair { get; }
    public SpriteAtlasResource Commerce { get; }
    public SpriteAtlasResource FieldTools { get; }
    public SpriteAtlasResource Techniques { get; }
    public SpriteAtlasResource Discoveries { get; }
    public SpriteAtlasResource Dishes { get; }
    public SpriteAtlasResource Larder { get; }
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
