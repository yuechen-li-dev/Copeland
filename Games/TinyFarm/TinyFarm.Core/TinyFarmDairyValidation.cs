namespace TinyFarm.Core;

public static partial class TinyFarmDairy
{
    public static void Validate(TinyFarmState state)
    {
        int day = TinyFarmCommerce.Today(state);
        foreach (var animal in state.Slice?.Barn?.Herd ?? [])
        {
            if (animal.MilkDiet is { } diet && (animal.MilkDay == 0 || !ValidDiet(diet)))
            {
                throw new InvalidDataException("Invalid diet for held milk.");
            }
        }
        if (state.Slice?.Dairy is not { } book)
        {
            return;
        }
        int pots = (book.Left is null ? 0 : 1) + (book.Right is null ? 0 : 1);
        if (!Enabled(state) || book.Revision < 1 || book.Revision == int.MaxValue
            || book.Started < 0 || book.Started > 2L * day || book.Revision < book.Started
            || book.Hearth < 0 || book.Brook < 0 || (long)book.Hearth + book.Brook + pots != book.Started
            || book.Labels is null || book.Journal is null || book.Journal.Count > Pages
            || book.Upper is not null && book.Upper.Pressed == book.Lower?.Pressed)
        {
            throw new InvalidDataException("Invalid dairy ledger or press schedule.");
        }

        var batches = new HashSet<int>();
        var finished = new Dictionary<int, DairyNote>();
        int shelves = 0;
        for (int slot = 0; slot < 2; slot++)
        {
            if (book.Pot(slot) is { } pot)
            {
                CheckBatch(pot);
                if (pot.Pressed != 0 || !batches.Add(pot.Number))
                {
                    throw new InvalidDataException("Invalid dairy pot.");
                }
            }
            if (book.Shelf(slot) is { } wheel)
            {
                CheckBatch(wheel);
                if (wheel.Pressed == 0 || !batches.Add(wheel.Number))
                {
                    throw new InvalidDataException("Invalid cheese shelf.");
                }
                shelves++;
            }
        }
        if (book.Journal.Count != Math.Min(Pages, book.Started - pots - shelves))
        {
            throw new InvalidDataException("Missing dairy notes.");
        }
        int latest = day;
        foreach (var note in book.Journal)
        {
            CheckNote(note);
            if (note.Finished > latest || !batches.Add(note.Batch.Number))
            {
                throw new InvalidDataException("Invalid dairy journal order.");
            }
            latest = note.Finished;
            finished.Add(note.Batch.Number, note);
        }
        var labelled = new HashSet<int>();
        foreach (var label in book.Labels)
        {
            if (label is null || (label.Milk is null) == (label.Note is null)
                || label.Owner != TinyFarmIds.Player && !state.Actors.Any(actor =>
                    actor.Id == label.Owner && actor.Agent?.Container is not null))
            {
                throw new InvalidDataException("Invalid dairy label.");
            }
            if (label.Note is { } note)
            {
                CheckNote(note);
                int number = note.Batch.Number;
                if (!labelled.Add(number) || batches.Contains(number) && finished.GetValueOrDefault(number) != note
                    || !batches.Contains(number) && (book.Journal.Count < Pages || note.Finished > latest))
                {
                    throw new InvalidDataException("Conflicting dairy labels.");
                }
            }
            else
            {
                CheckMilk(label.Milk!, day);
            }
        }
        foreach (var group in book.Labels.GroupBy(label => (label.Owner, label.Product)))
        {
            if (group.Count() > state.ProductCount(group.Key.Owner, group.Key.Product))
            {
                throw new InvalidDataException("Dairy labels exceed inventory.");
            }
        }

        void CheckMilk(MilkOrigin source, int before)
        {
            var animal = TinyFarmBarn.Find(state, source.Kind);
            var previous = TinyFarmNursery.Book(state).Retired.FirstOrDefault(row =>
                row.Animal.Home == TinyFarmNursery.Home(source.Kind) && source.Produced <= row.Moved);
            if (animal is null || !TinyFarmPasture.ValidName(source.Name) || !ValidDiet(source.Diet)
                || source.Produced <= (previous?.Animal.HomeDay ?? animal.HomeDay) + animal.Maturity
                || source.Produced > (previous?.Animal.Milked ?? animal.Milked)
                || source.Produced > before || source.Rich && source.Kind != DairyKind.Cow)
            {
                throw new InvalidDataException("Invalid milk provenance.");
            }
        }

        void CheckBatch(DairyBatch batch)
        {
            if (batch.Number < 1 || batch.Number > book.Started || !Enum.IsDefined(batch.Recipe)
                || !Enum.IsDefined(batch.Culture) || batch.Generation < 1 || batch.Generation > book.Generation(batch.Culture)
                || batch.Started < 1 || batch.Started > day
                || batch.Pressed != 0 && (batch.Recipe != DairyRecipe.Curd || batch.Pressed < batch.Due || batch.Pressed > day))
            {
                throw new InvalidDataException("Invalid cultured batch.");
            }
            if (batch.Source is { } milk)
            {
                CheckMilk(milk, batch.Started);
            }
        }

        void CheckNote(DairyNote note)
        {
            if (note?.Batch is not { } batch || note.Finished < batch.Due || note.Finished > day
                || batch.Pressed > 0 && batch.Age(note.Finished) < 7)
            {
                throw new InvalidDataException("Invalid dairy finish date.");
            }
            CheckBatch(batch);
        }
    }

    private static bool ValidDiet(string diet) => diet is "Unknown" or "Hay"
        || Enum.GetNames<Ration>().Contains(diet) || Enum.GetNames<ForageCrop>().Contains(diet);
}
