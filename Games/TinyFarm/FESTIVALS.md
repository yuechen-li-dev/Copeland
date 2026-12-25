# Adding events to Willowmere

The [event model](TinyFarm.Core/TinyFarmEvents.cs) owns recurrence, hours,
venue and admission. The [Harvest Fair](TinyFarm.Core/TinyFarmFestival.cs)
uses it for the bells, meal and lanterns. Giant judging, feast dates and
the Grand Vintage also refer to the harvest calendar. Their existing
rewards and saved records stay in those systems.

The [livestock show](TinyFarm.Core/TinyFarmShow.cs) runs as a registered
contest inside the harvest gathering. The [content loader](TinyFarm.Runtime/TinyFarmShowContent.cs)
also accepts independent contests. Additions are authored in C# and ship
with the game.

## An annual event at the shop

The [executable example](TinyFarm.Core.Tests/TinyFarmShowTests.cs) adds a
bell contest at Hilda's shop on Spring 1. It runs on a different date and
in a different scene from the livestock show. Here is the essential setup
for a fixed example entry.

```csharp
var date = new VillageEvent("counter", "Counter day", TinyFarmProvisioner.Shop,
    1, 540, 720, FarmSeason.Spring);
var bell = new FestivalExhibit("visit", "Counter bell", "Spring", "show-trophy",
    0, new ScoreCard(2, 3, 4));
var bells = new ContestClass("bell", "Bells", TinyFarmProvisioner.Hilda,
    "Visit the shop.", "Pitch", "Time", "Echo", 5, 9,
    (_, _) => [new ContestOffer(bell)],
    (_, _, award) => award.Entry == bell,
    Station: new SceneAnchorId("hilda.hearth"));
var definitions = TinyFarmShowContent.Load(new VillageContest(date, [bells]));
```

1. Give the event and each class a stable ID. Omit the season for a
   gathering every season. Opening is inclusive and closing is exclusive,
   in minutes from midnight within the playable day.
2. For a dedicated judging shift, name an existing anchor in the venue.
   The loader adds a required window at priority 210 to the normal NPC
   schedule. The schedule validator checks annual overlaps across 112
   days. Allow for travel. Omit the station when an existing duty brings
   the judge there, as Bram's and Ada's fair shifts do. Admission checks
   the actual actor scene.
3. Return eligible exhibits from a side-effect-free function. Supply an
   existing village frame, an item value, three scores and optional
   producer information. For a donation, attach a function that consumes
   the exact offered unit, including its label. Never remove an item
   during browsing. Use an optional remarks function for judge dialogue.
4. Provide a validator for the saved entry. It must still work after the
   donation, later harvests, renames and retirement. Recompute what can
   be recovered from durable facts. For example, a show animal is keyed
   by home and arrival day. Its name at judging is part of the record.
5. Supply the same content when starting and loading a game. Keep old
   IDs and history rules available or migrate the awards. The catalogue
   rejects duplicate IDs and the save reader rejects unknown awards.

**H** opens the fair at the farm, square or registered venue. **X** cycles
the registered contests and returns to the fair. The menu builds class
tabs and a separate honours book for each contest. The game submits
the event, class, day, album revision and full preview. The resolver checks
attendance, re-creates the offer, pays the prize, updates friendship and
records the result once per class and date. The save contains data only.

## Activities without prizes

Use a `VillageEvent` directly for a gathering. `FallsOn`, `Next`, `Open`
and `Playing` serve the calendar and presentation. Use
`TinyFarmScheduleDay.On(date)` for recurring NPC windows and
`date.Admission(state, day, completed, host)` inside an activity resolver.
The bells are an example of a distinct interaction with its own input,
response and completion state. Scene decorations and unique minigames
remain authored content.

## Verification

From the repository root run

```powershell
dotnet build TinyFarm.slnx -c Release -m:1
dotnet test TinyFarm.slnx -c Release --no-build -m:1
```

See the [livestock route](LIVESTOCK.md#walk-through-two-fairs) for a
two-season check of the player-facing flow.
