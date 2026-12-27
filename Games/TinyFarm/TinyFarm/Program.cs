using Aurelian.Games;
using TinyFarm;
using TinyFarm.Native;

int bankOption = Array.IndexOf(args, "--render-orchard");
if (bankOption >= 0)
{
    if (bankOption + 1 >= args.Length)
    {
        throw new ArgumentException("--render-orchard requires an output directory.");
    }
    MusicPreview.WriteOrchard(Path.GetFullPath(args[bankOption + 1]));
    return;
}

int performanceOption = Array.IndexOf(args, "--render-performances");
if (performanceOption >= 0)
{
    if (performanceOption + 1 >= args.Length)
    {
        throw new ArgumentException("--render-performances requires an output directory.");
    }
    MusicPreview.WritePerformances(Path.GetFullPath(args[performanceOption + 1]));
    return;
}

int rooksOption = Array.IndexOf(args, "--render-rooks");
if (rooksOption >= 0)
{
    if (rooksOption + 1 >= args.Length)
    {
        throw new ArgumentException("--render-rooks requires an output directory.");
    }
    MusicPreview.WriteRooks(Path.GetFullPath(args[rooksOption + 1]));
    return;
}

int duetOption = Array.IndexOf(args, "--render-ash-duet");
if (duetOption >= 0)
{
    if (duetOption + 1 >= args.Length)
    {
        throw new ArgumentException("--render-ash-duet requires an output directory.");
    }
    MusicPreview.WriteDuet(Path.GetFullPath(args[duetOption + 1]));
    return;
}

int overtureOption = Array.IndexOf(args, "--render-willow-overture");
if (overtureOption >= 0)
{
    if (overtureOption + 1 >= args.Length)
    {
        throw new ArgumentException("--render-willow-overture requires an output directory.");
    }
    MusicPreview.WriteOverture(Path.GetFullPath(args[overtureOption + 1]));
    return;
}

int neighboursOption = Array.IndexOf(args, "--render-neighbours");
if (neighboursOption >= 0)
{
    if (neighboursOption + 1 >= args.Length)
    {
        throw new ArgumentException("--render-neighbours requires an output directory.");
    }
    WillowmerePreview.WriteNeighbours(Path.GetFullPath(args[neighboursOption + 1]));
    return;
}

int laneMusicOption = Array.IndexOf(args, "--render-east-lane");
if (laneMusicOption >= 0)
{
    if (laneMusicOption + 1 >= args.Length)
    {
        throw new ArgumentException("--render-east-lane requires an output directory.");
    }
    WillowmerePreview.WriteEastLane(Path.GetFullPath(args[laneMusicOption + 1]));
    return;
}

int suiteOption = Array.IndexOf(args, "--render-willowmere");
if (suiteOption >= 0)
{
    if (suiteOption + 1 >= args.Length)
    {
        throw new ArgumentException("--render-willowmere requires an output directory.");
    }
    WillowmerePreview.Write(Path.GetFullPath(args[suiteOption + 1]));
    return;
}

int scoreOption = Array.IndexOf(args, "--render-first-ferry");
if (scoreOption >= 0)
{
    if (scoreOption + 1 >= args.Length)
    {
        throw new ArgumentException("--render-first-ferry requires an output directory.");
    }
    FirstFerryPreview.Write(Path.GetFullPath(args[scoreOption + 1]));
    return;
}

int bakeOption = Array.IndexOf(args, "--bake-terrain");
if (bakeOption >= 0)
{
    if (bakeOption + 1 >= args.Length)
    {
        throw new ArgumentException("--bake-terrain requires a ground output directory.");
    }
    TinyFarmTerrainBake.Write(Path.Combine(AppContext.BaseDirectory, "Assets"), Path.GetFullPath(args[bakeOption + 1]));
    return;
}

int evidenceOption = Array.IndexOf(args, "--terrain-evidence");
if (evidenceOption >= 0)
{
    if (evidenceOption + 1 >= args.Length)
    {
        throw new ArgumentException("--terrain-evidence requires the native comparison output directory.");
    }
    TinyFarmTerrainEvidence.Write(Path.GetFullPath(args[evidenceOption + 1]));
    return;
}

TinyFarmTerrainMode terrain = TinyFarmTerrainMode.Multiscale;
int terrainOption = Array.IndexOf(args, "--terrain");
if (terrainOption >= 0)
{
    if (terrainOption + 1 >= args.Length || !Enum.TryParse(args[terrainOption + 1], ignoreCase: true, out terrain)
        || !Enum.IsDefined(terrain))
    {
        throw new ArgumentException("--terrain requires legacy, alpha, detail or multiscale.");
    }
}
GameApp.Run(new TinyFarmApp(terrain: terrain, firstFerry: args.Contains("--first-ferry")), args);
