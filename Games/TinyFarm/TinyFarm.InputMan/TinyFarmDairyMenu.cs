using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public int DairyStation { get; private set; }
    public int MilkIndex { get; private set; }
    public int DairyPageIndex { get; private set; }
    public DairyRecipe MilkRecipe { get; private set; }
    public DairyCulture MilkCulture { get; private set; }
    public MilkChoice? SelectedMilk => TinyFarmDairy.Choices(State).ElementAtOrDefault(MilkIndex);
    public DairyNote? SelectedNote => TinyFarmDairy.Progress(State).Journal.ElementAtOrDefault(DairyPageIndex);

    public DairyBatch? MilkBatch => DairyStation switch
    {
        0 or 1 => TinyFarmDairy.Progress(State).Pot(DairyStation),
        2 or 3 => TinyFarmDairy.Progress(State).Shelf(DairyStation - 2),
        _ => SelectedNote?.Batch
    };

    public DairyIntent DairyOrder(bool press = false)
    {
        var action = DairyStation switch
        {
            2 or 3 => DairyAction.Cut,
            _ when press => DairyAction.Press,
            _ when MilkBatch is null => DairyAction.Set,
            _ => DairyAction.Collect
        };
        return new DairyIntent(action, TinyFarmCommerce.Today(State), TinyFarmDairy.Progress(State).Revision,
            DairyStation % 2, MilkRecipe, MilkCulture, SelectedMilk?.Source);
    }

    private int? NearbyDairy
    {
        get
        {
            if (State.CurrentScene != TinyFarmCellar.Room || !TinyFarmDairy.Enabled(State))
            {
                return null;
            }
            var position = State.ActorScene(TinyFarmIds.Player).Position;
            if (position.Y is not (4 or 5))
            {
                return null;
            }
            return position.X switch
            {
                4 => 0,
                5 => 1,
                9 => 2,
                10 => 3,
                _ => null
            };
        }
    }

    private string? DairyNews()
    {
        if (State.Slice?.Dairy is not { } book)
        {
            return null;
        }
        int day = TinyFarmCommerce.Today(State);
        for (int i = 0; i < 2; i++)
        {
            if (book.Pot(i) is { } batch && batch.Due == day)
            {
                return $"{batch.Culture}   /   {batch.Recipe} ready in pot {i + 1}.   TAB then Y   Milk & Rennet";
            }
            if (book.Shelf(i) is { } cheese && cheese.Age(day) is 7 or 28 or 112)
            {
                string name = TinyFarmDairy.Wheel(cheese.Age(day)).Name;
                return $"{name}   /   {cheese.Age(day)} days on the shelf.   TAB then Y   Milk & Rennet";
            }
        }
        return null;
    }

    private void OpenDairy()
    {
        BookPage = CellarPage.Dairy;
        DairyStation = 0;
        DairyPageIndex = 0;
        MilkIndex = 0;
        MilkRecipe = DairyRecipe.Yogurt;
        MilkCulture = DairyCulture.Hearth;
        CellarNotice = "";
    }

    private void HandleDairyInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            int step = input.WasPressed(GameControls.UiLeft) ? -1 : 1;
            UseDairy(CellarButton.PotLeft + (DairyStation + step + 5) % 5);
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            UseDairy(input.WasPressed(GameControls.UiUp) ? CellarButton.Previous : CellarButton.Next);
        }
        else if (input.WasPressed(GameControls.Kitchen))
        {
            UseDairy(CellarButton.MilkLot);
        }
        else if (input.WasPressed(GameControls.BrewStyle))
        {
            UseDairy(MilkBatch is null ? CellarButton.MilkCulture : CellarButton.WheelPress);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseDairy(CellarButton.Primary);
        }
    }

    private void UseDairy(CellarButton button)
    {
        CellarNotice = "";
        if (button is >= CellarButton.PotLeft and <= CellarButton.DairyNotes)
        {
            DairyStation = button - CellarButton.PotLeft;
            return;
        }
        var book = TinyFarmDairy.Progress(State);
        int step = button == CellarButton.Previous ? -1 : 1;
        if (DairyStation == 4)
        {
            if (book.Journal.Count > 0 && button is CellarButton.Previous or CellarButton.Next)
            {
                DairyPageIndex = (DairyPageIndex + step + book.Journal.Count) % book.Journal.Count;
            }
            return;
        }
        if (DairyStation < 2 && MilkBatch is null)
        {
            switch (button)
            {
                case CellarButton.MilkLot:
                    MilkIndex = (MilkIndex + 1) % Math.Max(1, TinyFarmDairy.Choices(State).Length);
                    return;
                case CellarButton.MilkCulture:
                    MilkCulture = MilkCulture == DairyCulture.Hearth ? DairyCulture.Brook : DairyCulture.Hearth;
                    return;
                case CellarButton.MilkRecipe:
                case CellarButton.Previous:
                case CellarButton.Next:
                    MilkRecipe = (DairyRecipe)(((int)MilkRecipe + step + 3) % 3);
                    return;
            }
        }
        bool press = button == CellarButton.WheelPress;
        if (press && (DairyStation >= 2 || MilkBatch?.Recipe != DairyRecipe.Curd)
            || !press && button != CellarButton.Primary)
        {
            return;
        }
        var order = DairyOrder(press);
        if (TinyFarmDairy.Blocked(State, order) is string problem)
        {
            CellarNotice = problem;
            return;
        }
        var result = Execute(order).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            CellarNotice = result.Reason == IntentReason.InventoryFull
                ? "Make room in your bag. This batch can wait." : "Check the dairy book again.";
            return;
        }
        MilkIndex = 0;
        DairyPageIndex = 0;
        if (press)
        {
            DairyStation = book.Upper is null ? 2 : 3;
            CellarNotice = "The screw draws out the whey overnight. First cut in seven dawns.";
        }
        else if (order.Action == DairyAction.Set)
        {
            CellarNotice = $"Pot set. Ready on {TinyFarmDairy.Stamp(MilkBatch!.Due)}. It will keep until you return.";
        }
        else
        {
            var note = SelectedNote!;
            CellarNotice = $"{Definitions.Item(note.Product).Name} in your bag. Batch {note.Batch.Number} recorded in the dairy book.";
        }
        Status = CellarNotice;
    }
}
