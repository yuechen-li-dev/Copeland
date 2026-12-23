using System.Numerics;
using Dominatus.RTSBenchmark.Simulation;

namespace Dominatus.Game;

// Use the Vesper roster proportions rounded to complete 500-ship wings.
// Randomness is confined to assigning the slots before deployment.
internal static class WarFleet
{
    public static Battle Create(int seed = 17, string variant = "mixed", bool exhaustive = false)
    {
        if (variant is "transit" or "duel")
        {
            var crossing = Battle.Crossing(large: true, exhaustive: exhaustive, armed: true);
            if (variant == "duel")
            {
                foreach (var ship in crossing.Ships)
                    ship.Order = default;
            }
            return crossing;
        }

        var roster = new List<Spawn>(1000);
        var random = new Random(seed);
        foreach (bool blue in new[] { true, false })
        {
            int[] counts = blue ? [68, 136, 114, 68, 46, 68] : [179, 89, 89, 36, 54, 53];
            var slots = new List<ShipClass>(500);
            foreach (var type in Enum.GetValues<ShipClass>())
            {
                var spec = ShipClassDefinition.Get(type);
                if ((spec.Faction == Faction.Dominion) != blue) continue;
                slots.AddRange(Enumerable.Repeat(type, counts[(int)type % 6]));
            }
            var mix = slots.ToArray();
            random.Shuffle(mix);
            // Upgrade a subset in place so the other ships keep their slots.
            if (!blue && variant is ("parity" or "heavy"))
            {
                int upgrades = variant == "parity" ? 37 : 90;
                int[] drones = Enumerable.Range(0, mix.Length).Where(i => mix[i] == ShipClass.NeedleDrone).ToArray();
                random.Shuffle(drones);
                foreach (int slot in drones.Take(upgrades))
                    mix[slot] = ShipClass.SynapseCruiser;
            }
            if (variant == "range" || variant == "blue-front" && blue || variant == "red-front" && !blue)
                mix = mix.OrderByDescending(type => ShipClassDefinition.Get(type).Range).ToArray();

            for (int i = 0; i < mix.Length; i++)
            {
                int rank = i / 100;
                float start = variant == "ambush" ? 9 : 40;
                float x = start + 15 * rank;
                float y = (i / 25 % 4 - 1.5f) * 15;
                float z = (i % 25 - 12) * 15;
                // Counterfactual range controls are confined to the benchmark.
                // Never edit the shared class definitions.
                float standard = ShipClassDefinition.Get(ShipClass.MissileCorvette).Range;
                float spread = ShipClassDefinition.Get(mix[i]).Range - standard;
                float? range = variant switch
                {
                    "half-gap" => (standard + .5f * spread) * .72f,
                    "quarter-gap" => (standard + .25f * spread) * .72f,
                    "equal-range" => standard * .72f,
                    "drone-range" when mix[i] == ShipClass.NeedleDrone => standard * .72f,
                    _ => null
                };
                var position = new Vector3(blue ? -x : x, y, z);
                roster.Add(new Spawn(roster.Count, mix[i], position, range));
            }
        }
        var battle = new Battle(roster, new Vector3(200, 60, 215), exhaustive)
        {
            WithdrawalEnabled = variant != "no-withdraw",
            DominionRegroups = variant != "free-speed",
            CollectiveRegroups = variant is not ("free-speed" or "red-sprint")
        };
        switch (variant)
        {
            case "fire-only":
                battle.Commission(true, true, maneuver: false);
                break;
            case "command":
            case "maneuver":
                battle.Commission(true, true, coordinateFire: variant == "command");
                break;
            case "red-command":
            case "red-maneuver":
                battle.Commission(false, true, coordinateFire: variant == "red-command");
                break;
            case "blue-command":
                battle.Commission(true, false);
                break;
        }
        return battle;
    }
}
