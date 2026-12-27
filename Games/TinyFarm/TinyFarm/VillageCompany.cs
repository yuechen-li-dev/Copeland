using TinyFarm.Core;

namespace TinyFarm;

internal enum Earshot { Distant, Near, Beside }

internal readonly record struct MusicalGuest(Neighbour? Person, Earshot Range, int Points)
{
    public string Description => Person == null
        ? "none"
        : $"{Person.Name} / {Range} / {TinyFarmFriendships.Rank(Points)}";

    public float Gain(bool reply)
    {
        float distance = Range switch
        {
            Earshot.Beside => 1,
            Earshot.Near => .69f,
            _ => .33f
        };
        if (reply)
        {
            if (Range == Earshot.Distant)
            {
                return 0;
            }
            float response = Points switch
            {
                >= TinyFarmFriendships.Maximum => 1,
                >= TinyFarmFriendships.CloseFriend => .85f,
                >= TinyFarmFriendships.StoryPoints => .52f,
                _ => 0
            };
            return distance * response;
        }
        return distance * (Points == 0 ? .68f : .84f);
    }
}

/// <summary>Quantize spatial observations before requesting music. Walking within a band costs no mix change.</summary>
internal readonly record struct VillageCompany(MusicalGuest First, MusicalGuest Second = default)
{
    public string Description => Second.Person == null
        ? First.Description
        : First.Description + " + " + Second.Description;

    public static VillageCompany Observe(TinyFarmState state, ActorId? speaker = null)
    {
        const long tile = ScenePosition.UnitsPerTile;
        const long reach = TinyFarmSpatialQueries.InteractionRangeUnits;
        var listener = state.ActorScene(TinyFarmIds.Player);
        MusicalGuest first = default;
        MusicalGuest second = default;
        long nearest = long.MaxValue;
        long next = long.MaxValue;
        var people = WillowmereNeighbours.All;
        for (int i = 0; i < people.Count; i++)
        {
            var person = people[i];
            var placement = Locate(state, person.Actor);
            if (placement == null || placement.Scene != listener.Scene ||
                !TinyFarmAgentPolicy.IsScheduled(state.Actor(person.Actor)))
            {
                continue;
            }
            long distance = listener.WorldPosition.SquaredDistance(placement.WorldPosition);
            if (distance > 36 * tile * tile)
            {
                continue;
            }
            // Prefer the person being addressed. Exact ties use the fixed score order.
            long priority = person.Actor == speaker ? -1 : distance;
            if (priority >= next)
            {
                continue;
            }
            var range = distance switch
            {
                <= reach * reach => Earshot.Beside,
                <= 9 * tile * tile => Earshot.Near,
                _ => Earshot.Distant
            };
            var guest = new MusicalGuest(person, range, Points(state, person.Actor));
            if (priority < nearest)
            {
                second = first;
                next = nearest;
                first = guest;
                nearest = priority;
            }
            else
            {
                second = guest;
                next = priority;
            }
        }
        return new VillageCompany(first, second);
    }

    private static ActorSceneState? Locate(TinyFarmState state, ActorId actor)
    {
        var places = state.ActorScenes;
        for (int i = 0; i < places.Count; i++)
        {
            if (places[i].Actor == actor)
            {
                return places[i];
            }
        }
        return null;
    }

    private static int Points(TinyFarmState state, ActorId actor)
    {
        var bonds = state.Slice?.Friends;
        if (bonds != null)
        {
            for (int i = 0; i < bonds.Count; i++)
            {
                if (bonds[i].Villager == actor)
                {
                    return bonds[i].Points;
                }
            }
        }
        return 0;
    }

    public bool TryGain(string track, out float gain)
    {
        var people = WillowmereNeighbours.All;
        for (int i = 0; i < people.Count; i++)
        {
            var person = people[i];
            bool reply = track == person.Reply;
            if (!reply && track != person.Name)
            {
                continue;
            }
            gain = 0;
            if (person == First.Person)
            {
                gain = First.Gain(reply);
            }
            else if (person == Second.Person)
            {
                gain = Second.Gain(reply) * .48f;
            }
            return true;
        }
        gain = 0;
        return false;
    }
}
