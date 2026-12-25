using Dominatus.Core.Nodes;
using Dominatus.OptFlow;

namespace TinyFarm.Core;

// Each animal brings its own saved history to the two-hour shift.
internal sealed partial class TinyFarmHerdRoutine : DominatusAgent<BarnObservation, BarnGoal>
{
    [DominatusState("TinyFarm.Barn.Routine", Root = true)]
    private IEnumerator<AiStep> PickActivity()
    {
        yield return Decide(
            Option(BarnGoal.Sleep, obs => obs.Hour >= 20 || obs.Hour < 6 ? 1f : 0f),
            Option(BarnGoal.Shelter, ShelterValue),
            Option(BarnGoal.Manger, MealValue),
            Option(BarnGoal.Company, SocialValue),
            Option(BarnGoal.Graze, GrazingValue),
            Option(BarnGoal.Browse, BrowsingValue));
    }

    private static float ShelterValue(BarnObservation obs)
    {
        if (obs.Wet)
        {
            return .96f;
        }
        if (obs.Hour == 18 || obs.Winter && obs.Hour is 8 or 16)
        {
            return .89f;
        }
        return .12f;
    }

    private static float MealValue(BarnObservation obs)
    {
        if (obs.Hour == 6 && obs.Grazed is null)
        {
            return .98f;
        }
        return obs.Hungry && obs.Hour is 8 or 14 ? .86f : .18f;
    }

    private static float SocialValue(BarnObservation obs)
    {
        if (!obs.Paired || obs.Met)
        {
            return 0f;
        }
        if (obs.Hour == 12)
        {
            return .93f;
        }
        return obs.Brushed && obs.Trust >= 3 && obs.Hour == 10 ? .84f : .28f;
    }

    private static float GrazingValue(BarnObservation obs)
    {
        if (obs.Divided)
        {
            return obs.Grazed == PaddockSide.West ? .79f : 0f;
        }
        if (obs.Kind == DairyKind.Cow)
        {
            return obs.Hour == 14 ? .48f : .72f;
        }
        return obs.Hour == 10 ? .68f : .36f;
    }

    private static float BrowsingValue(BarnObservation obs)
    {
        if (obs.Divided)
        {
            return obs.Grazed == PaddockSide.East ? .79f : 0f;
        }
        if (obs.Kind == DairyKind.Goat)
        {
            return obs.Hour == 10 ? .51f : .78f;
        }
        return obs.Hour == 14 ? .65f : .29f;
    }
}
