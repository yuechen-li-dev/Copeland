string? Option(string name)
{
    int index = Array.IndexOf(args, name);
    if (index < 0) return null;
    if (index + 1 == args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        throw new ArgumentException($"Provide a value for {name}.");
    return args[index + 1];
}

try
{
    if (args.Contains("--network-peer")) return ForestClearing.RunRemotePiper();
    if (args.Contains("--dev")) DevSession.Start();
    if (Option("--forest-pack") is { } source)
    {
        ForestTexturePack.Pack(source);
        return 0;
    }
    var routes = Path.Combine("Games", "MountainPass", "Routes");
    if (!Directory.Exists(routes)) routes = Path.Combine(AppContext.BaseDirectory, "Routes");
    string file = Option("--route") ?? Path.Combine(routes, "summit.json");
    string directory = Path.GetFullPath(Option("--assets") ?? "artifacts/local/forest/assets");
    string output = Path.GetFullPath(Option("--output") ?? "artifacts/local/forest/pass");
    if (args.Contains("--network-rally"))
    {
        if (args.Contains("--race")) throw new ArgumentException("Choose --race or --network-rally.");
        int speed = int.Parse(Option("--network-speed") ?? "1");
        return ForestClearing.RunNetworkRally(directory, file, output, speed);
    }
    bool capture = args.Contains("--capture") || args.Contains("--physics-only");
    var options = args.Append("--stage").ToList();
    if (!capture && !options.Contains("--play")) options.Add("--play");
    if (capture) options.Remove("--play");
    ForestClearing.Start(directory, output, options.ToArray(), file);
    return 0;
}
catch (StageLoadingScreen.ClosedException)
{
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Mountain Pass failed. {error}");
    return 1;
}

// Retain the existing graphics proof entry point for the clearing, loop and legacy stages.
public static class MountainPassDemo
{
    public static void Run(string directory, string output, string[] args, string recipe, string road, string? surfaces)
    {
        ForestClearing.Run(directory, output, args, recipe, road, surfaces);
    }
}
