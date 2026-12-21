using Aurelian.GameWorld2D;
using Aurelian.Spatial2D;

namespace TinyFarm.Native;

internal sealed class TinyFarmVillageArt
{
    private readonly Dictionary<string, (SpriteAtlasResource Sheet, SpriteFrameMetadata Frame)> pieces = new();

    public SpriteAtlasResource Paving { get; } = Sheet("paving", "37dd28c02e0dc3a60ef33eb77c421e225e4aed70c4df815e71cd54c7d20cba89");
    public SpriteAtlasResource Rooms { get; } = Sheet("rooms", "59b16b0be0160672368d5bc7515a3017a93837c03f1a9e1d7cdfd9bd3051010a");
    public SpriteAtlasResource Cottages { get; } = TinyFarmM24Assets.LoadResource("east-interiors",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/lane/rooms.png"),
            "5bf9806f04cc0a59cca708286d7602785ebec43008f04a0e19f67e43e6391da9", SpriteSampling.Linear);
    public SpriteAtlasResource Specials { get; } = TableSheet("specials", "68014a14bf4470544edbbae27c9b078cb25bee9bd2760ece9a9c8813046e58d6");
    public SpriteAtlasResource Cooking { get; } = TableSheet("bram", "2a578debf66c30a390aa49174725ae9deb1b60cd453a409db1e553c58a34ab36");
    public SpriteAtlasResource Plates { get; } = ExchangeSheet("plates", "e8e933c18842b6ace96c315e16d5d2c0ae17e235c8929d318ab7fc5e612e729e");
    public SpriteAtlasResource River { get; } = FerrySheet("bank", "262380b84726ec95fa6423233f529ba86699fa3516a4bab0c91b81c2dc479c1c");
    public SpriteAtlasResource AutumnRiver { get; } = FerrySheet("autumn", "9dd3af5d4c5ccda913675c4a94ff44f7d078e849ea6fd5a3d8c33620d9737baf");
    public SpriteAtlasResource WinterRiver { get; } = FerrySheet("winter", "b040c26abf8ebc3799018d28b79440f7d9673884fe2283674777a663087da53d");
    public IReadOnlyList<SpriteAtlasResource> Sprites { get; }
    public SpriteAtlasResource Lane { get; } = GroundBrushRasterizer.Realize(
        new SpriteAssetId("willowmere-lane"), 18, 12, 64,
        [new GroundBrushStroke([new(13.9, 6.85), new(14.28, 7.38), new(14.95, 8.63),
            new(15.85, 9.23), new(17.56, 9.52)], .51)], 0xB3986CA6);

    public TinyFarmVillageArt()
    {
        var facades = Sheet("facades", "19b70b02347c6fedb9dc9bf1e7e35f22a81e13daf10811138c6dce81c354f9b4", 118);
        var street = Sheet("street", "7205374c750881ee65505462ba8e20a0279c02663c1fba3629e0b2fae4264844", 120);
        var market = Sheet("market", "4bee4aeb45e69e43eddc6ddcf1c613edd12106883a069ef78a649d7e5a94b332", 116);
        var winter = Sheet("winter", "cdd92d7ea3944dfb94a3e583749521212d374b92b005895bec812b3caca8dd1d", 126);
        var roses = Sheet("roses", "6ca052d5b594372028c88db244e350665a703cac3aa1d2b6b586c314382538ac", 130);
        var trim = TinyFarmM24Assets.LoadResource("willowmere-garlands",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/fair/garlands.png"),
            "579697d41478057489d078d7896c26399d5cedf394898cbef421ed78691fa222", SpriteSampling.Linear, 100);
        var feast = TinyFarmM24Assets.LoadResource("willowmere-feast",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/fair/feast.png"),
            "8bcaf8839a40605db3f0bac0cf43d796f90da805ad47372439c53d1f8d930682", SpriteSampling.Linear, 100);
        var houses = TinyFarmM24Assets.LoadResource("east-cottages",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/lane/cottages.png"),
            "766209878296f1cd3abff617100eab765637bdefe1b5e2a4f31b0cc60893549b", SpriteSampling.Linear, 100);
        var works = TinyFarmM24Assets.LoadResource("east-projects",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/lane/works.png"),
            "4ca018e60d63656e0d54608cc29978bd246ee62fb2daca14271e857e5a57e68c", SpriteSampling.Linear, 100);
        var winterHouses = TinyFarmM24Assets.LoadResource("east-snow-cottages",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/lane/winter-cottages.png"),
            "35b7c391af81381a43d9f8450ddd28968a9c3f82b9cbba016b5a228372cf6e45", SpriteSampling.Linear, 100);
        var winterWorks = TinyFarmM24Assets.LoadResource("east-snow-projects",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/lane/winter-works.png"),
            "4c1fc8979d5b1126520fab52b01c7a8e89108389045cd1ba9cfadd277c95be52", SpriteSampling.Linear, 100);
        var pantry = TableSheet("pantry", "658f8ff566f1fab8cdf0ef5bb8e4a877b4072f7ca0bf4f449230f3f84fa21c75", 100);
        var amaru = ExchangeSheet("amaru", "1dd6b8d5863514a5aaee763447920eec57ae96b1c4a05b5c256908d78257f482", 100);
        var pier = FerrySheet("pier", "439462b83414a0f350620fb2ca20c617f47ed2c647017c93cd94b9b81ca3ff97", 105);
        var visitors = FerrySheet("visitors", "71fd9a33294740592ba3df42538bdc8d03239952c79992bbce5a05a199577714", 100);
        var passengers = HarbourSheet("passengers", "3ee9b9076528027501fd8ccb93c14e29227f4c712538e5fe0a58f1afb65ecd5d", 100);
        var quay = HarbourSheet("quay", "29c7cc94281322fd9357d171eba3eb90599df513b2e6ca8d4c128b40b0820e83", 100);
        var letters = HarbourSheet("letters", "456b1bd7a2d4660fc354e05fe4d8d89ecf066d800d14406b3869a9c11325c677", 0);
        var canopy = GlassSheet("canopy", "7b76648c51ad88ebeb514bee20c75a07f6075d38fd3a9c7ad4f44072da167b2b", 0);
        var botany = GlassSheet("botany", "6e14e1bce0804cc30ed6f5ffe946952dd6cfb8b37cf829261b1494b2d73d7ac4", 110);
        var sweets = GlassSheet("sweets", "a0ac7f0763234da3d8f486d81f67ce067c0fea865988db6c204954a69d9f94aa", 105);
        var glasshouse = GlassSheet("house", "f9634a34a281712bcb9d70c6177437ed41b8bce3b2dcdcdbcd7277e179b22bfc", 100);
        var dusk = FeastSheet("dusk", "cb6bd238bef7a5be58484f4cf91e677cee3a56b75091cbf682b946416c3f8a3e", 0);
        var solstice = FeastSheet("winter", "3ddae8f5db92f3cd9117a6378bb61200f2e49893d5f004192290c7d0baff8f95", 0);
        var cheers = FeastSheet("cheers", "134af6ebd4823a9a548cc717da61f4b673ebfe3f57b5dbc32f9f8f29655e1601", 0);
        var roots = FeastSheet("roots", "241ced1f5d165c2cef7a6e4688798b65b1e7c76ed8afc1183284ebe188b03eae", 100);
        var supper = FeastSheet("supper", "a1d81c9a951e86947124b99b18d2afe13f971c32d228cb1d253420c8f05fed4a", 100);
        Sprites = [facades, street, market, winter, roses, trim, feast, houses, works, winterHouses, winterWorks,
            pier, visitors, amaru, pantry, passengers, quay, letters, canopy, botany, sweets, glasshouse, dusk, roots, supper, solstice, cheers];
        Piece("supper", supper, 0, 0, 1774, 840, 887, 1.94);
        Piece("solstice", solstice, 0, 0, 1672, 941, 836, 1);
        Piece("cheers", cheers, 0, 0, 1672, 941, 836, 1);
        Piece("dusk", dusk, 0, 0, 1672, 941, 836, 1);
        for (int i = 0; i < 6; i++)
        {
            int x = i % 3 * 512;
            int y = i / 3 * 512;
            int right = i == 1 ? 998 : x + 512;
            Piece("heritage-" + i, roots, x, y, right, y + 512, x + 256, 1);
        }
        Piece("glasshouse", glasshouse, 0, 0, 1536, 1024, 768, 2.84);
        Piece("glass-bench", canopy, 0, 0, 1672, 941, 836, 1);
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 4; col++)
            {
                int x = col * 362;
                int y = row * 362;
                Piece($"glass-pot-{row}-{col}", botany, x, y, x + 362, y + 362, x + 181, 1);
            }
            if (row == 2)
            {
                // The truffle plate extends into both neighbouring cells.
                Piece("glass-food-2-0", sweets, 0, 836, 390, 1254, 195, 1);
                Piece("glass-food-2-1", sweets, 390, 836, 818, 1254, 604, 1);
                Piece("glass-food-2-2", sweets, 818, 836, 1254, 1254, 1036, 1);
                continue;
            }
            for (int col = 0; col < 3; col++)
            {
                int x = col * 418;
                int y = row * 418;
                Piece($"glass-food-{row}-{col}", sweets, x, y, x + 418, y + 418, x + 209, 1);
            }
        }
        for (int i = 0; i < 3; i++)
        {
            int x = 512 * i;
            Piece("specialist-" + i, passengers, x + 16, 518, x + 496, 1021, x + 256, 1.38);
            Piece("portrait-" + i, passengers, x, 0, x + 512, 510, x + 256, 1);
            Piece("stall-" + i, quay, x, 0, x + 512, 511, x + 256, 2.58);
            int importRight = i == 0 ? 487 : x + 512;
            Piece("import-" + i, quay, x, 515, importRight, 1024, x + 256, 1);
        }
        Piece("port-0", letters, 0, 0, 722, 724, 361, 1);
        Piece("port-1", letters, 725, 0, 1434, 724, 1080, 1);
        Piece("port-2", letters, 1439, 0, 2172, 724, 1805, 1);
        Piece("potato-bed", pantry, 25, 39, 612, 585, 310, 1.38);
        Piece("tomato-bed", pantry, 636, 25, 1232, 586, 928, 1.46);
        Piece("potato-shelf", pantry, 10, 593, 620, 1239, 312, 1.54);
        Piece("tomato-shelf", pantry, 631, 593, 1242, 1239, 935, 1.54);
        Piece("Amaru", amaru, 717, 0, 1190, 622, 949, 1.36);
        Piece("Amaru-face", amaru, 0, 0, 627, 627, 314, 1);
        Piece("seed-potato", amaru, 0, 640, 627, 1254, 314, 1);
        Piece("seed-tomato", amaru, 630, 640, 1254, 1254, 943, 1);
        Piece("broken", pier, 65, 0, 580, 624, 312, 3.44);
        Piece("joists", pier, 684, 0, 1220, 624, 942, 3.44);
        Piece("jetty", pier, 32, 629, 588, 1254, 313, 3.44);
        Piece("ferry", pier, 620, 746, 1254, 1152, 938, 2.98);
        Piece("Tavi", visitors, 100, 634, 563, 1254, 313, 1.35);
        Piece("Zora", visitors, 692, 634, 1169, 1254, 936, 1.33);
        Piece("Tavi-face", visitors, 0, 0, 626, 627, 313, 1);
        Piece("Zora-face", visitors, 628, 0, 1254, 627, 941, 1);
        LanePieces("", houses, works);
        LanePieces("snow-", winterHouses, winterWorks);
        Piece("feast", feast, 12, 263, 1123, 812, 566, 1.55);
        Piece("boat", feast, 1164, 320, 1498, 691, 1331, .45);

        // The painted rows leave slightly different margins around the rope and planter.
        Piece("swag-Spring", trim, 15, 44, 891, 306, 453, 1.20);
        Piece("swag-Summer", trim, 15, 350, 891, 622, 453, 1.24);
        Piece("swag-Autumn", trim, 15, 659, 891, 927, 453, 1.23);
        Piece("swag-Winter", trim, 15, 960, 891, 1240, 453, 1.28);
        Piece("tub-Spring", trim, 892, 0, 1254, 312, 1070, .97);
        Piece("tub-Summer", trim, 892, 313, 1254, 625, 1070, .97);
        Piece("tub-Autumn", trim, 892, 627, 1254, 937, 1070, .97);
        Piece("tub-Winter", trim, 892, 938, 1254, 1254, 1070, .97);

        // Pivot the facades on their thresholds. The mill wheel shifts the door left.
        Piece("tavern-wall", facades, 7, 16, 630, 616, 350, 4.74);
        Piece("chapel-wall", facades, 659, 0, 1242, 620, 948, 5.15);
        Piece("general-store-wall", facades, 6, 645, 626, 1228, 325, 4.59);
        Piece("mill-wall", facades, 628, 630, 1264, 1228, 873, 4.31);
        Piece("snow-tavern-wall", winter, 7, 4, 648, 616, 350, 4.84);
        Piece("snow-chapel-wall", winter, 652, 0, 1250, 620, 948, 5.15);
        Piece("snow-general-store-wall", winter, 0, 634, 626, 1230, 325, 4.69);
        Piece("snow-mill-wall", winter, 628, 621, 1264, 1228, 873, 4.38);
        Piece("roses", roses, 5, 32, 1531, 475, 768, 1.43);
        Piece("snow-roses", roses, 5, 539, 1531, 985, 768, 1.43);
        Piece("well", street, 12, 4, 601, 578, 312, 2.59);
        Piece("lamp", street, 170, 578, 479, 1247, 284, 2.26);
        Piece("shop-counter", street, 515, 739, 1242, 1163, 880, 1.72);
        Piece("market-stall", market, 5, 0, 910, 886, 451, 3.03);
        Piece("sign", market, 1042, 51, 1702, 867, 1306, 1.37);
    }

    private void LanePieces(string prefix, SpriteAtlasResource houses, SpriteAtlasResource works)
    {
        Piece(prefix + "boarded", houses, 0, 0, 625, 601, 315, 5.15);
        Piece(prefix + "frame", houses, 627, 0, 1254, 606, 930, 5.15);
        Piece(prefix + "iona-house", houses, 0, 608, 625, 1254, 315, 5.38);
        Piece(prefix + "corin-house", houses, 627, 637, 1254, 1254, 940, 5.25);
        Piece(prefix + "Glasshouse", works, 0, 0, 616, 590, 308, 2.85);
        Piece(prefix + "Market", works, 620, 48, 1246, 590, 930, 2.68);
        Piece(prefix + "Wheel", works, 0, 625, 613, 1248, 308, 3.04);
        Piece(prefix + "Post", works, 615, 589, 1246, 1240, 930, 3.15);
    }

    public SpriteAssetId Texture(string id) => pieces[id].Sheet.Id;
    public SpriteFrameMetadata Frame(string id) => pieces[id].Frame;

    public bool Owns(SpriteAssetId id)
    {
        foreach (var sprite in Sprites)
        {
            if (id == sprite.Id)
            {
                return true;
            }
        }
        return false;
    }

    private void Piece(string id, SpriteAtlasResource sheet, int x, int y, int right, int bottom, int pivot, double height)
    {
        int h = bottom - y;
        var uv = new UvRect((double)x / sheet.Width, (double)y / sheet.Height,
            (double)right / sheet.Width, (double)bottom / sheet.Height);
        var frame = new SpriteFrameMetadata(id, x, y, right - x, h, pivot - x, h, 0, 0, height * 48 / h, uv);
        pieces.Add(id, (sheet, frame));
    }

    private static SpriteAtlasResource FeastSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "feast", id + ".png");
        return TinyFarmM24Assets.LoadResource("feast-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource GlassSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "glass", id + ".png");
        return TinyFarmM24Assets.LoadResource("glass-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource HarbourSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "harbour", id + ".png");
        return TinyFarmM24Assets.LoadResource("harbour-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource TableSheet(string id, string hash, byte cutoff = 0)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "table", id + ".png");
        return TinyFarmM24Assets.LoadResource("table-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource ExchangeSheet(string id, string hash, byte cutoff = 0)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "exchange", id + ".png");
        return TinyFarmM24Assets.LoadResource("exchange-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource FerrySheet(string id, string hash, byte cutoff = 0)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "ferry", id + ".png");
        return TinyFarmM24Assets.LoadResource("landing-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource Sheet(string id, string hash, byte cutoff = 0)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "village", id + ".png");
        return TinyFarmM24Assets.LoadResource("willowmere-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }
}
