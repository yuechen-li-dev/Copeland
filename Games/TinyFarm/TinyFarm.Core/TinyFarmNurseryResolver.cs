namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveNursery(TinyFarmState state, ActorState actor, IntentEnvelope envelope, NurseryIntent order)
    {
        if (!actor.IsPlayer || definitions is null || !TinyFarmNursery.Enabled(state)
            || state.CurrentScene != TinyFarmNursery.Common)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        if (TinyFarmNursery.Blocked(state, order) is not null)
        {
            return Rejected(envelope, IntentReason.NurseryUnavailable);
        }

        var book = TinyFarmNursery.Book(state);
        if (order.Action == NurseryAction.Reserve)
        {
            var pair = new Pairing(order.Home, order.Match, order.Day, order.HomeDay);
            book = book with { Pending = pair };
            ReplaceActor(state, actor with { Money = actor.Money - TinyFarmNursery.Price });
        }
        else
        {
            var resident = TinyFarmNursery.Residents(state).Single(row => row.Home == order.Home);
            var child = TinyFarmNursery.Child(TinyFarmNursery.Line(state, order.Home), order.Match);
            string name = TinyFarmNursery.YoungName(state, order.Home);
            var entry = new Retirement(resident, book.Pending!, order.Day, name);
            book = new NurseryProgress([.. book.Retired, entry]);
            WelcomeYoung(state, definitions, order.Home, name, order.Day, child.Temper);
        }
        state.Slice = state.Slice! with { Nursery = book };
        return Accepted(envelope, new GameEvent(GameEventKind.NurseryChanged, actor.Id,
            Day: order.Day, Amount: order.Action == NurseryAction.Reserve ? -TinyFarmNursery.Price : 0));
    }

    private static void WelcomeYoung(TinyFarmState state, TinyFarmDefinitions definitions,
        AnimalHome home, string name, int day, Temper temper)
    {
        var slice = state.Slice!;
        // Leave existing supplies in their original order. The nursery tops
        // up space on the rack, never displacing a player's balanced feed.
        var meals = Enumerable.Repeat(Ration.Protein, TinyFarmNursery.Meals);
        if (TinyFarmNursery.Hen(home))
        {
            var yard = slice.Pasture!;
            var birds = yard.Flock.ToArray();
            birds[(int)home] = new Chicken(name, day, Temper: temper);
            var feed = yard.Feed.Concat(meals).Take(TinyFarmPasture.TroughSize).ToArray();
            state.Slice = slice with { Pasture = yard with { Birds = birds, Trough = feed, Revision = yard.Revision + 1 } };
        }
        else if (home is AnimalHome.Cow or AnimalHome.Goat)
        {
            var barn = slice.Barn!;
            var herd = barn.Herd.ToArray();
            int index = Array.FindIndex(herd, animal => TinyFarmNursery.Home(animal.Kind) == home);
            var old = herd[index];
            var feed = old.Meals.Concat(meals).Take(TinyFarmBarn.RackSize).ToArray();
            herd[index] = new DairyAnimal(old.Kind, name, day, feed, Since: state.Minute, Temper: temper);
            state.Slice = slice with { Barn = TinyFarmBarn.Plan(barn with { Herd = herd }, definitions, state.Minute) };
        }
        else
        {
            var wool = slice.Wool!;
            var animals = wool.Animals.ToArray();
            int index = Array.FindIndex(animals, animal => TinyFarmNursery.Home(animal.Kind) == home);
            var old = animals[index];
            var feed = old.Rack.Concat(Enumerable.Repeat(WoolFeed.Protein, TinyFarmNursery.Meals))
                .Take(TinyFarmWool.RackSize).ToArray();
            var young = new FibreAnimal(old.Kind, name, day, feed, Since: state.Minute, Temper: temper);
            animals[index] = TinyFarmWool.Plan(young, definitions, state.Minute);
            state.Slice = slice with { Wool = wool with { Animals = animals, Revision = wool.Revision + 1 } };
        }
    }
}
