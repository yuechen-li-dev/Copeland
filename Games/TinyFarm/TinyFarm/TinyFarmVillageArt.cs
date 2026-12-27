using Aurelian.GameWorld2D;
using Aurelian.Spatial2D;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed class TinyFarmVillageArt
{
    private readonly Dictionary<string, (SpriteAtlasResource Sheet, SpriteFrameMetadata Frame)> pieces = new();

    public SpriteAtlasResource Paving { get; } = Sheet("paving", "37dd28c02e0dc3a60ef33eb77c421e225e4aed70c4df815e71cd54c7d20cba89");
    public SpriteAtlasResource Rooms { get; } = Sheet("rooms", "59b16b0be0160672368d5bc7515a3017a93837c03f1a9e1d7cdfd9bd3051010a");
    public SpriteAtlasResource Provisions { get; } = ProvisionSheet("room",
        "ccbb93a7ba22a380a9fa1a105a94ea5cc465e71069ff28a42293a1f543a7b512", 0);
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
        var cellar = CellarSheet("room", "81d1a7e4883764df0de1a1e91e34ba32edb13a1385a7417d10fde96e23db739d", 0);
        var vessels = CellarSheet("vessels", "a77940f1a78cf757a19310dfc36f95587d20047b96461ecafb831f65cd4bd719", 100);
        var pickles = CellarSheet("pickles", "a7848a8d3dd6910599626c962b4f6b8a258768dc011c0c2ad2a3f35f719ddd62", 100);
        var shelf = CultureSheet("shelf", "da3b1633df8169a84e26fd9986f8ba301eaeb5da531d8608d0eb625a0a34fb04", 0);
        var starters = CultureSheet("starters", "68fa1906ca3803451262b4a55f0d3f58a63a12aa0d2eb41393a4fbd5dd22d70a", 100);
        var brewhouse = BrewingSheet("room", "f642327e239c7656c50b9909335eff8269b250170ac081aa744da1c33db83c7d", 0);
        var vats = BrewingSheet("sheet", "a9562ce4fcd6c9e0762e914bf35ef1631cb96dc6f2c8ba85e3775a0ae1adca0f", 100);
        var door = BrewingSheet("details", "625d8424de95b2499b4497ec1ad006372a116ce9c1fdd81fc189c96ecca8fa72", 100);
        var cleaver = ProvisionSheet("facades", "2ab8899dea43ea6e8df3cb8ad75e23abc75aa3f4d64adb5711574da0dfad51b1", 98);
        var goods = ProvisionSheet("goods", "9edafbaf66fc46801782a7ccbbcd5b83a108292a65a70963ca21aa3fb43599f3", 98);
        var beans = ProvisionSheet("beans", "73f26bbaf44e8cf7e2a67711dd96f4570c0ba29cbd832ca918b2f41ec100eae7", 98);
        var dish = ProvisionSheet("dish", "a8dab93ab77683b2e827761e31c2e6751dd7fcf1f561c77d300e405964783914", 98);
        var breakfast = ProvisionSheet("breakfast", "5d4bd5f140fa1fc735ef7c5ed3179fd27ec20f830566d099686f37a425d33f77", 110);
        var yard = ProvisionSheet("yard", "6caaf6959930e31955ba070f339ef2e519494a1ffccc57ae2d579beb6c130156", 95);
        var hens = ProvisionSheet("hens", "314019873625f9f138de3182b6491286f78fd88ab65ee39947921c49727fde81", 95);
        var pasture = ProvisionSheet("pasture", "af6a8e65b36bd64431cf5594781c8d4c0e51711fae3119eadfc0dbe3afedaad0", 0);
        var snow = ProvisionSheet("snow", "4233154f2986a523d9dfa0e48d07833784bbdfcecd416661e3910a5b5917311a", 0);
        var barn = ProvisionSheet("barn", "7557c5292ba3461e986523d4e69975b8cb8fb489d52e62ca81b1d783d47a7151", 105);
        var cows = ProvisionSheet("cow", "0c7e676953797642602693d8df0928e12ac0d4cd75813fa237adca8c8c6649e5", 105);
        var paddock = ProvisionSheet("barnfield", "e3163ac1526d85dd4c4f99d6e333dce1dc420a8fc446eb742b98361edf3e3cc4", 0);
        var frost = ProvisionSheet("barnfrost", "137cbf4001aafa56aa4ee48b076867bda86c5634dd0e739ff8ba0cca926148d3", 0);
        var rennet = ProvisionSheet("rennet", "cb71d36f4f40536cc537e9da209cd0fea1cf2604522e3fcec6ea93c437f04f0a", 106);
        var fibre = ProvisionSheet("wool", "9583b6a4fc35aa140aba0b8333ca414693f3221473f91e08afbe52cc8c42a7f4", 104);
        var distaff = ProvisionSheet("distaff", "6d4e6e40bc3a63e52617b87853482a9a52d6bfae0b1178d339e7f239e5b397fc", 104);
        var green = ProvisionSheet("green", "d603539e28b348a1cb397cf26105878f499fd9557205bee8c156736d7fb93299", 0);
        var show = ProvisionSheet("show", "1f56ec281ed016cecd405241f6c960637ff5ead5d1f93b13ef5090d062860204", 104);
        var common = ProvisionSheet("common", "54bf20f472b0439d1d04d6eeca813d532864d090f08b94ce15d27bcff7119201", 0);
        var coats = ProvisionSheet("coats", "80398bf796800ea07f6a4672cc579008bd441acb9782e9a07a974178d752a93b", 104);
        var babies = ProvisionSheet("babies", "6d09873f47a370d7cc92dbee1d9c679c22a3353c033847c19852194afb69217a", 104);
        Piece("common", common, 0, 0, (int)common.Width, (int)common.Height, (int)common.Width / 2, 1);
        Piece("coats-Hen-Chestnut", coats, 30, 24, 300, 312, 165, 1.02);
        Piece("coats-Hen-Dapple", coats, 327, 23, 605, 312, 466, 1.02);
        Piece("coats-Cow-Chestnut", coats, 612, 15, 934, 307, 773, 1.86);
        Piece("coats-Cow-Dapple", coats, 936, 16, 1254, 307, 1095, 1.86);
        Piece("coats-Goat-Chestnut", coats, 8, 316, 304, 615, 156, 1.44);
        Piece("coats-Goat-Dapple", coats, 313, 318, 607, 614, 460, 1.44);
        Piece("coats-Duck-Chestnut", coats, 625, 329, 922, 610, 773, 1.05);
        Piece("coats-Duck-Dapple", coats, 944, 328, 1245, 608, 1094, 1.05);
        Piece("coats-Rabbit-Chestnut", coats, 20, 618, 310, 908, 165, 1.03);
        Piece("coats-Rabbit-Dapple", coats, 318, 618, 610, 904, 464, 1.03);
        Piece("coats-Sheep-Chestnut", coats, 615, 631, 933, 909, 774, 1.48);
        Piece("coats-Sheep-Dapple", coats, 934, 624, 1251, 909, 1092, 1.48);
        Piece("coats-Alpaca-Chestnut", coats, 23, 909, 306, 1250, 164, 2.01);
        Piece("coats-Alpaca-Dapple", coats, 318, 910, 604, 1250, 461, 2.01);
        Piece("coats-Pig-Chestnut", coats, 615, 976, 921, 1217, 768, 1.35);
        Piece("coats-Pig-Dapple", coats, 930, 974, 1236, 1217, 1083, 1.35);
        Piece("babies-Hen-Chestnut", babies, 46, 27, 292, 305, 169, 0.67);
        Piece("babies-Hen-Dapple", babies, 343, 22, 584, 306, 463, 0.67);
        Piece("babies-Cow-Chestnut", babies, 615, 11, 912, 305, 763, 1.18);
        Piece("babies-Cow-Dapple", babies, 937, 10, 1227, 305, 1082, 1.18);
        Piece("babies-Goat-Chestnut", babies, 26, 316, 298, 615, 162, 0.92);
        Piece("babies-Goat-Dapple", babies, 326, 313, 604, 615, 465, 0.92);
        Piece("babies-Duck-Chestnut", babies, 646, 334, 913, 615, 779, 0.68);
        Piece("babies-Duck-Dapple", babies, 951, 334, 1215, 615, 1083, 0.68);
        Piece("babies-Rabbit-Chestnut", babies, 3, 626, 300, 918, 151, 0.69);
        Piece("babies-Rabbit-Dapple", babies, 307, 627, 601, 918, 454, 0.69);
        Piece("babies-Sheep-Chestnut", babies, 610, 626, 925, 917, 767, 0.91);
        Piece("babies-Sheep-Dapple", babies, 928, 624, 1247, 917, 1087, 0.91);
        Piece("babies-Alpaca-Chestnut", babies, 25, 925, 299, 1254, 162, 1.15);
        Piece("babies-Alpaca-Dapple", babies, 325, 926, 600, 1254, 462, 1.15);
        Piece("babies-Pig-Chestnut", babies, 621, 973, 911, 1244, 766, 0.81);
        Piece("babies-Pig-Dapple", babies, 940, 973, 1228, 1244, 1084, 0.81);
        var guild = ProvisionSheet("guild", "127a82f09d247d432823259bc11bcf3837af87c9df050c8843e96a58b88f82e5", 104);
        var smokeYard = ProvisionSheet("smokeyard", "cbddde4cb42bb4ffe1bc36941b6ef3f0835877b04917fcebb5ae871aa5ba2840", 0);
        var forage = ProvisionSheet("forager", "549358254bcc01ce27616c44c6d1baff1deb5e00160f0cd8ff3fd4c10d9de23f", 104);
        var glade = WildSheet("glade", "4210e7480cc23cdd8e6e434b6e3e7f3245e45d297f30a514981dca2d84b42e3c", 0);
        var snowGlade = WildSheet("snowglade", "3fe25063ef2669b3cb5cc12e3ce6fe81f3d3a0a5405d83cb5cee01ff9062731d", 0);
        var rowan = WildSheet("rowan", "a3b1613f6dad78264a6b34c93b343670768a200631a11071e6fe21e85523e0fe", 215);
        var plates = WildSheet("plates", "1a0a7ec430f14aed1089ac0f41010b4041d53b3026ce0dc3dea906879f1e6407", 0);
        var ground = WildSheet("ground", "ef6a8fcbcee5947b9a82d9968c86e9dfbd6fac2d157485283492a6d80663e235", 174);
        var plants = WildSheet("wild", "17937c63d042322dc4fc5de1f5c67672e6cbda539e9d2e4b2fe8d0a3d08209e4", 213);
        var leftPoses = LeftFacingAnimals(forage);
        var oakwood = ProvisionSheet("oakwood", "229cfe7fa66c24474a658a67035896acc0b59ea706df2ad65e1a18453c69d8f9", 0);
        var snowwood = ProvisionSheet("snowwood", "4f2b8db3797ff643057278a064334fd802eb824e4821090634eb4e36b15eca57", 0);
        var whiteGreen = ProvisionSheet("whitegreen", "6df6c0bc7eb39d05dfcf6738835218184a0cdf7a2fd3ed8aef92bfb010ae3245", 0);
        var leys = ProvisionSheet("leys", "4d70be6550d63ffdec679fc67e5265702eb1af410565a118542c7862f81c563f", 105);
        var dairy = ProvisionSheet("dairy", "8b888ed7421f61fa60eb1c78ed52f678e3572c0c37eb3bc2e1bca117edd85346", 105);
        var pavilion = VintageSheet("pavilion", "8f0e537c287754ed2c1841a0c3220bc79029aee61958a160956a2c7d73fb87e8", 0);
        var prizes = VintageSheet("prizes", "4d279ee560ee6f8c0e9a9587d0d193027362524630dcfda24c12c817e2123b9c", 92);
        var tasting = TastingSheet("table", "bae59aea5ebff4414830363d0b1f4e53e6fc6f5ab75fa1b6463897dfa415baa7", 0);
        var recipes = TastingSheet("recipes", "c1ced558c854908eaa7aa24cfe657c185bb801c6f6d67e686f82a85e734689ac", 104);
        var chamber = MasterSheet("room", "ff984a5f380e1f4fe1e1b530f23965a6f05893bc57eceec6de1d3d119863033a", 0);
        var tools = MasterSheet("sheet", "a0f0d3c63aa51df34a43b0c55d4945e36b04392387442c5f741057ca4c4cfaa9", 100);
        var hall = VaultSheet("hall", "141014ddc2ca78c0ca821147f9862cd04a169209247d0df09b8424d5025dc653", 0);
        var fittings = VaultSheet("sheet", "9c60f2e9209c0036ea9faf0315a01f295649c1c7925bff61ac0ee28d6496cc6d", 100);
        var orchard = VineSheet("orchard", "6e6632e5bb2fc9824a15381763fc764d3ba513df32b5315c83e805a61c0ea179", 0);
        var trees = VineSheet("trees", "f0c2e8a3716a794acbe0c9d071489dec8a3f47abec99d4fe165048ffcf0ff177", 100);
        var regrowth = VineSheet("regrowth", "a142c64bf6c8fb77337a8e020210cf437924a6eef2ebd4393a90292e89ca6e41", 114, whiteMatte: true);
        var fruit = VineSheet("fruit", "a8bab47f210db3bda458acc46426cba9daa2fcc3c4c963afb00feb5893c72ced", 100);
        var juice = VineSheet("juice", "7e0e6e0f4751a702a245bea2204db709c9b90a48a126cc5bd31cc6ee32736c04", 100);
        var riverSign = TinyFarmM24Assets.LoadResource("tinyfarm-river-sign",
            Path.Combine(AppContext.BaseDirectory, "Assets/art/spring/river-sign.png"),
            "24606a6caaf9a5d2169896398a22c71c6852b9ac4c7f0d19ca1053e3c107136b",
            SpriteSampling.Linear, alphaCutoff: 80);
        Sprites = [facades, street, market, winter, roses, trim, feast, houses, works, winterHouses, winterWorks,
            pier, visitors, amaru, pantry, passengers, quay, letters, canopy, botany, sweets, glasshouse, dusk, roots, supper, solstice, cheers,
            cellar, vessels, pickles, shelf, starters, brewhouse, vats, door, orchard, trees, regrowth, fruit, juice,
            hall, fittings, chamber, tools, tasting, recipes, pavilion, prizes, cleaver, goods, beans, dish, breakfast,
            yard, hens, pasture, snow, barn, dairy, cows, paddock, frost, leys, rennet, fibre, distaff, green, whiteGreen,
            forage, leftPoses, oakwood, snowwood, guild, smokeYard, common, coats, babies, show, plants, glade, ground, snowGlade,
            rowan, plates, riverSign];

        Piece("river-sign", riverSign, 0, 0, (int)riverSign.Width, (int)riverSign.Height, (int)riverSign.Width / 2, 1.08);
        Piece("snowglade", snowGlade, 0, 0, (int)snowGlade.Width, (int)snowGlade.Height, (int)snowGlade.Width / 2, 1);
        Piece("glade", glade, 0, 0, (int)glade.Width, (int)glade.Height, (int)glade.Width / 2, 1);
        Piece("patch-sprout", ground, 0, 80, 627, 535, 314, .65);
        Piece("patch-dry", ground, 627, 48, 1254, 565, 940, .75);
        Piece("patch-cut", ground, 0, 704, 627, 1164, 314, .61);
        Piece("patch-asleep", ground, 627, 704, 1254, 1164, 940, .59);
        Piece("rowan", rowan, 32, 60, 556, 1003, 291, 1.62);
        Piece("rowan-bust", rowan, 681, 6, 1528, 1019, 1104, 1);
        const int cell = 362;
        for (int i = 0; i < TinyFarmWild.Patches.Count; i++)
        {
            int x = i % 4 * cell;
            int y = i / 4 * cell;
            Piece("plate-" + i, plates, x, y, x + cell, y + cell, x + cell / 2, 1);
            Piece(TinyFarmWild.Patches[i].Node.Id.Value, plants, x, y, x + cell, y + cell, x + cell / 2, 1.18);
        }

        Piece("show-Bronze", show, 74, 0, 392, 415, 231, 1.07);
        Piece("show-Silver", show, 467, 0, 780, 415, 624, 1.07);
        Piece("show-Gold", show, 866, 0, 1186, 414, 1026, 1.07);
        Piece("show-arch", show, 23, 415, 403, 828, 213, 3.02);
        Piece("show-table", show, 420, 437, 885, 830, 652, 1.86);
        Piece("show-flag", show, 919, 414, 1184, 831, 1051, 2);
        Piece("show-trophy", show, 40, 829, 356, 1252, 198, 1.25);
        Piece("show-eggs", show, 393, 830, 823, 1252, 608, 1.02);
        Piece("show-album", show, 829, 836, 1253, 1252, 1041, 1.3);

        Piece("smoke-yard", smokeYard, 0, 0, (int)smokeYard.Width, (int)smokeYard.Height, (int)smokeYard.Width / 2, 1);
        Piece("guild-trap", guild, 3, 23, 313, 300, 153, 1.56);
        Piece("guild-catch", guild, 327, 1, 633, 301, 472, 1.64);
        Piece("guild-bell", guild, 640, 9, 935, 314, 785, 1.91);
        Piece("burrow-sample", guild, 955, 14, 1249, 318, 1100, .93);
        Piece("wild-pheasant", guild, 0, 321, 312, 608, 155, .87);
        Piece("pheasant-cut", guild, 315, 323, 626, 616, 470, .89);
        Piece("amber-jelly", guild, 643, 322, 913, 603, 786, .91);
        Piece("smoked-pheasant", guild, 933, 350, 1254, 606, 1099, 1.04);
        Piece("amber-pork", guild, 0, 631, 317, 909, 155, 1.06);
        Piece("trail-roll", guild, 319, 623, 633, 895, 473, .9);
        Piece("warden-pie", guild, 634, 631, 934, 904, 781, .94);
        Piece("guild-pack", guild, 943, 606, 1254, 919, 1093, 1.21);
        Piece("smoke-idle", guild, 0, 921, 314, 1254, 155, 3.88);
        Piece("smoke-lit", guild, 316, 896, 629, 1254, 477, 4.17);
        Piece("guild-scales", guild, 633, 935, 939, 1244, 783, 1.24);
        Piece("guild-banner", guild, 945, 925, 1250, 1251, 1090, 1.86);

        Piece("oakwood", oakwood, 0, 0, (int)oakwood.Width, (int)oakwood.Height, (int)oakwood.Width / 2, 1);
        Piece("snowwood", snowwood, 0, 0, (int)snowwood.Width, (int)snowwood.Height, (int)snowwood.Width / 2, 1);
        Piece("wool-9", forage, 49, 361, 282, 636, 157, 1.14);
        Piece("wool-10", forage, 310, 302, 606, 638, 460, 2.01);
        Piece("wool-11", forage, 644, 302, 916, 640, 780, 1.97);
        Piece("alpaca-graze", forage, 924, 378, 1254, 643, 1073, 1.52);
        Piece("wool-12", forage, 45, 87, 286, 295, 160, .84);
        Piece("wool-13", forage, 315, 31, 626, 294, 464, 1.41);
        Piece("wool-14", forage, 634, 60, 935, 298, 778, 1.22);
        Piece("hog-proud", forage, 947, 12, 1231, 300, 1083, 1.46);
        foreach (string pose in new[] { "wool-9", "wool-10", "wool-11", "alpaca-graze",
            "wool-12", "wool-13", "wool-14", "hog-proud" })
        {
            var frame = Frame(pose);
            int right = (int)leftPoses.Width - frame.AtlasX;
            Piece(pose + "-left", leftPoses, right - frame.Width, frame.AtlasY, right, frame.AtlasY + frame.Height,
                right - (int)frame.PivotX, frame.Height * frame.Scale / 48);
        }
        Piece("raw-Pig", forage, 9, 667, 308, 940, 160, .73);
        Piece("raw-Alpaca", forage, 308, 660, 618, 942, 467, .76);
        Piece("hog-brush", forage, 629, 667, 933, 932, 780, .64);
        Piece("hunt-basket", forage, 940, 646, 1253, 944, 1096, 1.13);
        Piece("find-Black", forage, 6, 967, 306, 1235, 156, .72);
        Piece("find-Ivory", forage, 325, 953, 612, 1236, 467, .86);
        Piece("find-Chanterelle", forage, 619, 976, 929, 1224, 773, .76);
        Piece("root-patch", forage, 931, 996, 1254, 1217, 1090, .87);

        Piece("green", green, 0, 0, (int)green.Width, (int)green.Height, (int)green.Width / 2, 1);
        Piece("whitegreen", whiteGreen, 0, 0, (int)whiteGreen.Width, (int)whiteGreen.Height, (int)whiteGreen.Width / 2, 1);
        Piece("wool-0", fibre, 77, 71, 318, 373, 193, .88);
        Piece("wool-1", fibre, 408, 11, 788, 377, 588, 1.27);
        Piece("wool-2", fibre, 833, 75, 1216, 368, 986, 1.02);
        Piece("wool-3", fibre, 62, 431, 322, 770, 184, .8);
        Piece("wool-4", fibre, 392, 389, 788, 786, 586, 1.17);
        Piece("wool-5", fibre, 823, 405, 1219, 727, 1015, .97);
        Piece("wool-6", fibre, 16, 850, 339, 1196, 162, 1.18);
        Piece("wool-7", fibre, 349, 790, 796, 1210, 559, 1.84);
        Piece("wool-8", fibre, 816, 884, 1251, 1195, 976, 1.34);
        Piece("spinner", distaff, 34, 5, 412, 424, 211, 1.75);
        Piece("dyepot", distaff, 440, 20, 805, 402, 629, 1.39);
        Piece("shears", distaff, 843, 20, 1237, 400, 1045, .71);
        Piece("raw-Duck", distaff, 16, 426, 413, 812, 215, .65);
        Piece("raw-Rabbit", distaff, 418, 422, 834, 806, 628, .69);
        Piece("raw-Sheep", distaff, 836, 421, 1243, 805, 1037, .77);
        Piece("yarn-Natural", distaff, 19, 814, 399, 1249, 210, .88);
        Piece("yarn-Rose", distaff, 430, 813, 810, 1249, 615, .88);
        Piece("yarn-Leaf", distaff, 848, 813, 1237, 1249, 1040, .88);

        Piece("milk-bottle", rennet, 82, 8, 346, 416, 211, .9);
        Piece("milk-pot", rennet, 458, 46, 789, 403, 625, .84);
        Piece("milk-rennet", rennet, 933, 43, 1212, 393, 1070, .76);
        Piece("milk-Yogurt", rennet, 17, 452, 400, 793, 210, .76);
        Piece("milk-Butter", rennet, 430, 465, 827, 794, 625, .62);
        Piece("milk-Curd", rennet, 862, 457, 1214, 795, 1040, .72);
        Piece("milk-press", rennet, 16, 830, 398, 1249, 210, 1.56);
        Piece("milk-wheel", rennet, 434, 875, 814, 1214, 625, .8);
        Piece("milk-aged", rennet, 834, 862, 1246, 1220, 1035, .86);

        Piece("ley-Grass", leys, 0, 10, 416, 363, 210, .9);
        Piece("ley-Clover", leys, 418, 10, 829, 363, 626, .83);
        Piece("ley-Alfalfa", leys, 832, 0, 1254, 363, 1044, 1.1);
        Piece("ley-Wildflowers", leys, 0, 370, 416, 732, 210, .96);
        Piece("ley-WinterRye", leys, 418, 366, 829, 735, 626, 1.15);
        Piece("ley-stubble", leys, 835, 427, 1254, 718, 1044, .77);
        Piece("ley-silo", leys, 22, 735, 390, 1238, 206, 3.29);
        Piece("ley-heap", leys, 392, 759, 826, 1220, 611, 2.05);
        Piece("ley-bale", leys, 834, 824, 1254, 1196, 1041, 1.08);

        Piece("paddock", paddock, 0, 0, (int)paddock.Width, (int)paddock.Height, 793, 1);
        Piece("paddock-snow", frost, 0, 0, (int)frost.Width, (int)frost.Height, 793, 1);

        Piece("barn-ruin", barn, 0, 0, 626, 600, 310, 4.35);
        Piece("barn", barn, 627, 0, 1254, 600, 941, 4.5);
        Piece("cow-sign", barn, 14, 610, 592, 1254, 308, 1.98);
        Piece("manger", barn, 607, 652, 1254, 1244, 930, 1.62);
        for (int i = 0; i < 16; i++)
        {
            // The adult cow's long tail needs wider margins than the other animals.
            if (i is >= 4 and < 8)
            {
                int center = i % 2 == 0 ? 310 : 935;
                int bottom = i < 6 ? 493 : 1099;
                Piece("dairy-" + i, cows, center - 238, bottom - 440,
                    center + 238, bottom, center, 2.13);
                continue;
            }
            int row = i / 4;
            int col = i % 4;
            int x = col * 1254 / 4;
            int end = (col + 1) * 1254 / 4;
            int y = row * 1254 / 4;
            double height = row switch { 0 => 1.62, 2 => 1.26, _ => 1.77 };
            Piece("dairy-" + i, dairy, x, y, end, y + 306, (x + end) / 2, height);
        }

        Piece("meadow", pasture, 0, 0, (int)pasture.Width, (int)pasture.Height, (int)pasture.Width / 2, 1);
        Piece("meadow-snow", snow, 0, 0, (int)snow.Width, (int)snow.Height, (int)snow.Width / 2, 1);
        Piece("coop-ruin", yard, 0, 75, 610, 680, 310, 3.55);
        Piece("coop", yard, 640, 0, 1254, 699, 940, 4.2);
        Piece("gate-ruin", yard, 0, 710, 597, 1240, 300, 2.2);
        Piece("gate-open", yard, 601, 703, 1254, 1248, 933, 2.35);
        for (int i = 0; i < 16; i++)
        {
            int col = i % 4;
            int row = i / 4;
            double height = row switch { 0 => .86, 3 => 1.65, _ => 1.22 };
            Piece("bird-" + i, hens, col * (int)hens.Width / 4, row * (int)hens.Height / 4,
                (col + 1) * (int)hens.Width / 4, (row + 1) * (int)hens.Height / 4, (2 * col + 1) * (int)hens.Width / 8, height);
        }

        int[] cuts = [0, 365, 720, 1086];
        for (int i = 0; i < TinyFarmBreakfast.Plates.Length; i++)
        {
            int column = i % 3;
            int top = i / 3 * 362;
            Piece(TinyFarmBreakfast.Plates[i].Id, breakfast, cuts[column], top, cuts[column + 1],
                top + 362, (cuts[column] + cuts[column + 1]) / 2, 1);
        }

        Piece("cleaver-wall", cleaver, 0, 0, 887, 887, 460, 3.7);
        Piece("snow-cleaver-wall", cleaver, 887, 0, 1774, 887, 1351, 3.7);
        Piece("joint-8", dish, 0, 0, 1254, 1254, 627, 1);
        Piece("heritage-6", beans, 1310, 0, 1774, 390, 1542, 1);
        for (int index = 0; index < 16; index++)
        {
            int x = index % 4;
            int y = index / 4;
            Piece("supply-" + index, goods, x * (int)goods.Width / 4, y * (int)goods.Height / 4,
                (x + 1) * (int)goods.Width / 4, (y + 1) * (int)goods.Height / 4, (2 * x + 1) * (int)goods.Width / 8, 1);
        }
        Piece("pavilion", pavilion, 0, 0, 1672, 941, 836, 1);
        for (int i = 0; i < 6; i++)
        {
            int x = i % 3 * 512;
            int y = i / 3 * 512;
            Piece("prize-" + i, prizes, x, y, x + 512, y + 512, x + 256, 1);
        }
        Piece("tasting-table", tasting, 0, 0, 1672, 941, 836, 1);
        Piece("joint-0", recipes, 0, 0, 414, 384, 207, 1);
        Piece("joint-1", recipes, 414, 0, 825, 384, 620, 1);
        Piece("joint-2", recipes, 825, 0, 1254, 396, 1040, 1);
        Piece("joint-3", recipes, 0, 384, 401, 814, 201, 1);
        Piece("joint-4", recipes, 401, 384, 822, 829, 611, 1);
        Piece("joint-5", recipes, 822, 396, 1254, 813, 1038, 1);
        Piece("joint-6", recipes, 0, 814, 398, 1254, 199, 1);
        Piece("joint-7", recipes, 398, 829, 825, 1254, 611, 1);
        Piece("invitation", recipes, 825, 813, 1254, 1254, 1040, 1);
        Piece("ice-room", chamber, 0, 0, 1536, 1024, 768, 1);
        for (int i = 0; i < 3; i++)
        {
            int left = i * 418;
            Piece("line-" + i, tools, left, 0, left + 418, 395, left + 209, .69);
        }
        Piece("coil", tools, 10, 400, 402, 791, 206, 1.63);
        Piece("weights", tools, 423, 403, 817, 793, 620, 1.54);
        Piece("ice-scale", tools, 848, 401, 1236, 790, 1042, 1.65);
        Piece("ice-door", tools, 0, 796, 395, 1254, 199, 2.59);
        Piece("bath", tools, 399, 862, 800, 1254, 600, 1.88);
        Piece("ice-bench", tools, 801, 801, 1254, 1254, 1028, 2.09);
        Piece("vault-hall", hall, 0, 0, 1536, 1024, 768, 1);
        for (int i = 0; i < 3; i++)
        {
            int x = i * 418;
            Piece("cask-" + i, fittings, x, 0, x + 418, 406, x + 209, 1.97);
        }
        Piece("rack", fittings, 75, 413, 379, 784, 227, 2.38);
        Piece("vault-door", fittings, 0, 790, 418, 1254, 228, 2.67);
        Piece("cabinet", fittings, 418, 787, 836, 1254, 628, 2.55);
        Piece("decanter", fittings, 836, 788, 1254, 1254, 1028, .92);
        Piece("orchard", orchard, 0, 0, 1536, 1024, 768, 1);
        Piece("tree-0-Regrowing", regrowth, 0, 0, 680, 677, 292, 2.65);
        Piece("tree-1-Regrowing", regrowth, 681, 0, 1432, 677, 1059, 3.22);
        Piece("tree-2-Regrowing", regrowth, 1433, 0, 2172, 704, 1804, 3.36);
        Piece("tree-0-Young", trees, 65, 24, 357, 375, 211, 1.7);
        Piece("tree-0-Bloom", trees, 375, 0, 770, 369, 573, 2.55);
        Piece("tree-0-Ripe", trees, 791, 0, 1254, 368, 1023, 2.74);
        Piece("tree-1-Young", trees, 38, 398, 311, 766, 174, 1.8);
        Piece("tree-1-Bloom", trees, 316, 373, 766, 767, 541, 3.24);
        Piece("tree-1-Ripe", trees, 771, 374, 1254, 767, 1012, 3.34);
        Piece("tree-2-Young", trees, 0, 816, 254, 1224, 137, 1.8);
        Piece("tree-2-Bloom", trees, 257, 771, 748, 1225, 501, 3.38);
        Piece("tree-2-Ripe", trees, 749, 770, 1254, 1225, 1000, 3.44);
        for (int i = 0; i < 3; i++)
        {
            int x = i * 418;
            Piece("fresh-" + i, fruit, x, 0, x + 418, 354, x + 209, .72);
            int start = i * 512;
            Piece("juice-" + i, juice, start, 0, start + 512, 470, start + 256, .83);
        }
        Piece("juice-3", juice, 0, 483, 440, 1000, 220, .83);
        Piece("slaw", juice, 450, 512, 958, 1024, 704, .8);
        Piece("vine-gate", juice, 980, 478, 1536, 1004, 1258, 2.25);
        Piece("bottle-Grape", fruit, 25, 356, 370, 755, 197, .77);
        Piece("bottle-Cider", fruit, 427, 356, 768, 758, 598, .77);
        Piece("bottle-Pear", fruit, 851, 356, 1215, 755, 1033, .77);
        Piece("bottle-Pineapple", fruit, 44, 758, 398, 1254, 221, .77);
        Piece("vinegar", fruit, 405, 790, 774, 1254, 590, .85);
        Piece("fruit-press", fruit, 785, 758, 1254, 1254, 1019, 1.86);
        Piece("brewhouse", brewhouse, 0, 0, 1536, 1024, 768, 1);
        Piece("brew-door", door, 0, 0, 914, 887, 457, 2.65);
        Piece("vat-Empty", vats, 0, 0, 512, 460, 256, 1.63);
        Piece("vat-Brewing", vats, 512, 0, 1024, 460, 768, 1.63);
        Piece("vat-Ready", vats, 1024, 0, 1536, 460, 1280, 1.63);
        Piece("bottle-Wheat", vats, 0, 460, 512, 1024, 256, .77);
        Piece("bottle-Brown", door, 919, 0, 1774, 887, 1346, .77);
        Piece("bottle-Maize", vats, 512, 460, 1024, 1024, 768, .77);
        Piece("bottle-Mead", vats, 1024, 460, 1536, 1024, 1280, .77);
        Piece("culture-shelf", shelf, 0, 0, 1672, 941, 836, 1);
        int[] edges = [0, 406, 826, 1254];
        for (int i = 0; i < 9; i++)
        {
            int x = i % 3 * 418;
            int row = i / 3;
            Piece("culture-" + i, starters, x, edges[row], x + 418, edges[row + 1], x + 209, .57);
        }
        Piece("cellar-room", cellar, 0, 0, 1536, 1024, 768, 1);
        Piece("crock-Empty", vessels, 0, 0, 512, 480, 256, 1.55);
        Piece("crock-Working", vessels, 512, 0, 1024, 480, 768, 1.55);
        Piece("crock-Young", vessels, 1024, 0, 1536, 480, 1280, 1.55);
        Piece("crock-Mature", vessels, 0, 512, 508, 990, 254, 1.55);
        Piece("hatch", vessels, 508, 482, 1024, 1000, 766, 1.56);
        Piece("stand", vessels, 1024, 620, 1536, 950, 1280, 1.21);
        Piece("supper", supper, 0, 0, 1774, 840, 887, 1.94);
        Piece("solstice", solstice, 0, 0, 1672, 941, 836, 1);
        Piece("cheers", cheers, 0, 0, 1672, 941, 836, 1);
        Piece("dusk", dusk, 0, 0, 1672, 941, 836, 1);
        for (int i = 0; i < 6; i++)
        {
            int x = i % 3 * 512;
            int y = i / 3 * 512;
            Piece("pickle-" + i, pickles, x, y, x + 512, y + 512, x + 256, .69);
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

    // Native quad UVs must be ordered. Reflect just the two animal rows
    // once on load so both headings use ordinary atlas frames.
    private static SpriteAtlasResource LeftFacingAnimals(SpriteAtlasResource sheet)
    {
        const int height = 644;
        int stride = (int)sheet.Width * 4;
        byte[] pixels = sheet.Rgba8.AsSpan(0, height * stride).ToArray();
        var rows = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        for (int y = 0; y < height; y++)
        {
            rows.Slice(y * (int)sheet.Width, (int)sheet.Width).Reverse();
        }
        string hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(pixels));
        return new SpriteAtlasResource(new SpriteAssetId("forager-left"), hash,
            sheet.Width, height, pixels, sheet.Sampling);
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

    private static SpriteAtlasResource WildSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "foraging", id + ".png");
        return TinyFarmM24Assets.LoadResource("wild-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource ProvisionSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "provisions", id + ".png");
        return TinyFarmM24Assets.LoadResource("provisions-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource VintageSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "vintage", id + ".png");
        return TinyFarmM24Assets.LoadResource("vintage-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource TastingSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "tastings", id + ".png");
        return TinyFarmM24Assets.LoadResource("tastings-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource MasterSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "master", id + ".png");
        return TinyFarmM24Assets.LoadResource("master-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource VaultSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "vault", id + ".png");
        return TinyFarmM24Assets.LoadResource("vault-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource VineSheet(string id, string hash, byte cutoff, bool whiteMatte = false)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "vine", id + ".png");
        return TinyFarmM24Assets.LoadResource("vine-" + id, path, hash, SpriteSampling.Linear, cutoff, whiteMatte);
    }

    private static SpriteAtlasResource BrewingSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "brewing", id + ".png");
        return TinyFarmM24Assets.LoadResource("brew-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource CultureSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "cultures", id + ".png");
        return TinyFarmM24Assets.LoadResource("culture-" + id, path, hash, SpriteSampling.Linear, cutoff);
    }

    private static SpriteAtlasResource CellarSheet(string id, string hash, byte cutoff)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "art", "cellar", id + ".png");
        return TinyFarmM24Assets.LoadResource("cellar-" + id, path, hash, SpriteSampling.Linear, cutoff);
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
