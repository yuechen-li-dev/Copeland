using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Dominatus.RTSBenchmark.Simulation;

namespace Dominatus.Game;

internal sealed class BattleReport
{
    internal class Battery
    {
        public int Shots { get; set; }
        public int Damage { get; set; }
        public int First { get; set; }
    }

    private sealed class FleetTotals : Battery
    {
        public int PeakFocus { get; set; }
        public int Wasted { get; set; }
    }

    private readonly Battery[] guns = Enum.GetValues<ShipClass>().Select(_ => new Battery()).ToArray();
    private readonly FleetTotals blue = new();
    private readonly FleetTotals red = new();
    private readonly int[] targeting = new int[1000];

    public void Fire(Ship shooter, Ship target, int tick)
    {
        int count = ++targeting[target.Id];
        Count(guns[(int)shooter.Spec.Class]);
        var fleet = shooter.Blue ? blue : red;
        Count(fleet);
        fleet.PeakFocus = Math.Max(fleet.PeakFocus, count);

        void Count(Battery battery)
        {
            if (battery.Shots == 0) battery.First = tick;
            battery.Shots++;
            battery.Damage += (int)shooter.Spec.Damage;
        }
    }

    public void Resolve(Ship target, float hits)
    {
        if (hits <= 0) return;
        targeting[target.Id] = 0;
        var shooters = target.Blue ? red : blue;
        shooters.Wasted += (int)Math.Max(0, hits - target.Hull - target.Shield);
    }

    public static void Run(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        int index = Array.IndexOf(args, "--seed");
        if (index == args.Length - 1 || Array.IndexOf(args, "--case") == args.Length - 1)
            throw new ArgumentException("Provide a value after --seed or --case.");
        int seed = index < 0 ? 17 : int.Parse(args[index + 1]);
        int which = Array.IndexOf(args, "--case");
        string[] variants =
        [
            "mixed", "no-withdraw", "free-speed", "red-sprint", "range",
            "blue-front", "red-front", "ambush", "parity", "heavy",
            "half-gap", "quarter-gap", "equal-range", "drone-range", "duel", "transit"
        ];
        if (args.Contains("--command-bench"))
            variants = ["mixed", "red-maneuver", "red-command", "blue-command", "fire-only", "maneuver", "command"];
        if (which >= 0 && !variants.Contains(args[which + 1]))
            throw new ArgumentException("Unknown battle variant.");
        foreach (string variant in variants)
        {
            if (which >= 0 && args[which + 1] != variant) continue;
            if (which < 0 && args.Contains("--paired") && variant is ("duel" or "transit")) continue;
            var battle = WarFleet.Create(seed, variant);
            var report = new BattleReport();
            battle.Report = report;
            Console.WriteLine(report.Fight(battle, seed, variant));
        }
    }

    private static float Durability(Battle battle, bool blueTeam) =>
        battle.Ships.Where(ship => ship.Blue == blueTeam).Sum(ship => ship.Spec.Hull + ship.Spec.ShieldOrCarapace);

    private static object? Orders(Admiral? admiral)
    {
        if (admiral == null || admiral.History.Count == 0) return null;
        return new
        {
            admiral.Flank,
            changes = admiral.Groups.Sum(group => group.Changes),
            plans = admiral.History.Select(entry => new { entry.Tick, name = entry.Plan.ToString() })
        };
    }

    private string Fight(Battle battle, int seed, string variant)
    {
        var startingZ = battle.Ships.Select(ship => ship.Position.Z).ToArray();
        var crossed = new bool[battle.Ships.Length];
        int reliefTicks = 0;
        var times = new List<double>();
        var samples = new List<object>();
        int duration = variant == "transit" ? 45 : 180;
        while (battle.Outcome == Result.Fighting && battle.Tick < duration * Battle.Rate)
        {
            long start = Stopwatch.GetTimestamp();
            battle.Step();
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if (battle.Staff?.Blue?.Reserve != null) reliefTicks++;
            foreach (var ship in battle.Ships)
            {
                if (Math.Abs(ship.Position.Z - startingZ[ship.Id]) >= 60)
                    crossed[ship.Id] = true;
            }
            if (battle.Tick % (5 * Battle.Rate) == 0 || battle.Outcome != Result.Fighting)
            {
                samples.Add(new
                {
                    battle.Tick, battle.Dominion, battle.Collective,
                    blueShift = battle.Ships.Count(s => s.Blue && crossed[s.Id]),
                    redShift = battle.Ships.Count(s => !s.Blue && crossed[s.Id]),
                    repositioning = battle.Ships.Count(s => s.Alive && s.Action == Maneuver.Reposition),
                    blueShots = blue.Shots, redShots = red.Shots,
                    engaging = battle.Ships.Count(s => s.Alive && s.Action == Maneuver.Engage),
                    withdrawing = battle.Ships.Count(s => s.Alive && s.Action == Maneuver.Withdraw)
                });
            }
        }

        var classes = battle.Ships.GroupBy(s => s.Spec.Class).Select(group => new
        {
            type = group.Key.ToString(), ships = group.Count(), alive = group.Count(s => s.Alive),
            neverFired = group.Count(s => s.LastShot < 0),
            withdrew = group.Count(s => s.Retreated),
            battery = guns[(int)group.Key]
        });
        times.Sort();
        return JsonSerializer.Serialize(new
        {
            variant, seed, outcome = battle.Outcome.ToString(), battle.Tick,
            blueDurability = Durability(battle, true), redDurability = Durability(battle, false),
            battle.Dominion, battle.Collective, battle.Volleys, battle.MinimumClearance,
            battle.PeakAltitude, meanMs = times.Average(), p99Ms = times[(int)(times.Count * .99)],
            blueShift = battle.Ships.Count(s => s.Blue && crossed[s.Id]),
            redShift = battle.Ships.Count(s => !s.Blue && crossed[s.Id]),
            reliefTicks,
            blueOrders = Orders(battle.Staff?.Blue), redOrders = Orders(battle.Staff?.Red),
            worstMs = times[^1], blue, red, samples, classes
        });
    }
}
