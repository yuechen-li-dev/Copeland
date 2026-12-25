using Dominatus.Core.Nodes;
using Dominatus.OptFlow;

namespace TinyFarm.Core;

internal sealed partial class TinyFarmWoolRoutine : DominatusAgent<WoolObservation, WoolGoal>
{
    [DominatusState("TinyFarm.Wool.Routine", Root = true)]
    private IEnumerator<AiStep> PickActivity()
    {
        yield return Decide(
            Option(WoolGoal.Nest, obs => obs.Hour >= 20 ? 1f : 0f),
            Option(WoolGoal.Pond, Pond),
            Option(WoolGoal.Shelter, Shelter),
            Option(WoolGoal.Trough, obs => obs.Hour == 6 || obs.Hungry ? .94f : .12f),
            Option(WoolGoal.Rooting, Rooting),
            Option(WoolGoal.Ridge, Ridge),
            Option(WoolGoal.Meadow, obs => obs.Tended ? .81f : .68f));
    }

    private static float Rooting(WoolObservation obs)
    {
        bool canRoot = obs.Kind == FibreKind.Pig && !obs.Frost && obs.Hour is 8 or 10 or 16;
        return canRoot ? .90f : 0f;
    }

    private static float Ridge(WoolObservation obs)
    {
        bool walksRidge = obs.Kind == FibreKind.Alpaca && obs.Hour is 10 or 12 or 14;
        return walksRidge ? .88f : 0f;
    }

    private static float Pond(WoolObservation obs)
    {
        if (obs.Kind != FibreKind.Duck || obs.Frost || obs.Hour == 6)
        {
            return 0;
        }
        return obs.Wet || obs.Hour is 8 or 10 or 14 ? .89f : .54f;
    }

    private static float Shelter(WoolObservation obs)
    {
        if (obs.Wet && (obs.Kind != FibreKind.Duck || obs.Frost))
        {
            return .97f;
        }
        if (obs.Hour == 18 || obs.Frost && obs.Hour == 8)
        {
            return .92f;
        }
        return obs.Kind == FibreKind.Rabbit && obs.Hour == 12 ? .74f : .11f;
    }
}
