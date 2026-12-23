using Aurelian.Games;
using Dominatus.Game;

if (args.Contains("--balance") || args.Contains("--command-bench"))
{
    BattleReport.Run(args);
    return;
}

if (args.Contains("--transit-bench"))
{
    TransitBench.Run(args.Contains("--all-pairs"));
    return;
}

bool crossingStudy = args.Contains("--crossing-study", StringComparer.Ordinal);
bool command = args.Contains("--command") || args.Contains("--command-study");
bool liveStudy = args.Contains("--war-study") || args.Contains("--command-study");
bool armed = args.Contains("--armed-crossing");
if (command && armed)
    throw new ArgumentException("Command requires the mixed deployment.");
bool war = command || armed || liveStudy || args.Contains("--war");
if (war && (crossingStudy || args.Contains("--crossing")))
    throw new ArgumentException("Choose a battle or a crossing.");
var game = new FleetGame
{
    CommandMode = command,
    ArmedCrossing = armed,
    Large = war || args.Contains("--large"),
    Crossing = !war && (crossingStudy || args.Contains("--large") || args.Contains("--crossing"))
};
if (liveStudy || crossingStudy || args.Contains("--battle-study", StringComparer.Ordinal))
{
    var launch = GameLaunchOptions.Parse(args);
    if (launch.Playtest || launch.Headless || launch.LaunchSmoke)
        throw new ArgumentException("The battle study requires the interactive window and wall clock.");
    GameApp.Run(game, args, game.StartStudy);
}
else
{
    GameApp.Run(game, args);
}
