using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public Brew BrewChoice { get; private set; }
    public JarCulture BrewStarter { get; private set; }
    public CellarStyle BrewMethod { get; private set; }
    public int BrewPageIndex { get; private set; } = -1;
    public bool ReadingBrews => BrewPageIndex >= 0;
    public BrewNote? BrewRecord => ReadingBrews ? TinyFarmBrewing.Progress(State).Log.ElementAtOrDefault(BrewPageIndex) : null;
    public VatBatch BrewPreview => BrewRecord?.Batch ?? TinyFarmBrewing.Progress(State).Get(Vessel)
        ?? TinyFarmBrewing.Plan(State, BrewChoice, BrewStarter, BrewMethod);

    private string? BrewNews()
    {
        if (State.Slice?.Brewery is not { } book)
        {
            return null;
        }
        for (int i = 0; i < TinyFarmBrewing.Capacity; i++)
        {
            if (book.Get(i) is { } batch && TinyFarmBrewing.Due(batch) == TinyFarmCommerce.Today(State))
            {
                return $"Vat {i + 1}   /   {TinyFarmBrewing.Recipes[(int)batch.Recipe].Drink.Name} ready.   TAB then V   Brews";
            }
        }
        return null;
    }

    private void SelectVat(int vat)
    {
        Vessel = vat;
        BrewPageIndex = -1;
        CellarNotice = "";
        if (TinyFarmBrewing.Progress(State).Get(vat) is { } batch)
        {
            BrewChoice = batch.Recipe;
        }
    }

    private void HandleBrewInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            int step = input.WasPressed(GameControls.UiLeft) ? -1 : 1;
            if (ReadingBrews)
            {
                UseBrew(step < 0 ? CellarButton.Previous : CellarButton.Next);
            }
            else
            {
                SelectVat((Vessel + step + TinyFarmBrewing.Capacity) % TinyFarmBrewing.Capacity);
            }
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int step = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            int count = TinyFarmBrewing.Recipes.Count + 1;
            int index = ReadingBrews ? count - 1 : (int)BrewChoice;
            if (!ReadingBrews && TinyFarmBrewing.Progress(State).Get(Vessel) is not null)
            {
                UseBrew(CellarButton.Log);
                return;
            }
            UseBrew(CellarButton.Wheat + (index + step + count) % count);
        }
        else if (input.WasPressed(GameControls.Kitchen))
        {
            UseBrew(CellarButton.Starter);
        }
        else if (input.WasPressed(GameControls.BrewStyle))
        {
            UseBrew(CellarButton.Style);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseBrew(CellarButton.Primary);
        }
    }

    private void UseBrew(CellarButton button)
    {
        var book = TinyFarmBrewing.Progress(State);
        var batch = book.Get(Vessel);
        CellarNotice = "";
        if (button <= CellarButton.East)
        {
            SelectVat((int)button);
        }
        else if (button == CellarButton.Log)
        {
            BrewPageIndex = 0;
        }
        else if (button is >= CellarButton.Wheat and <= CellarButton.PineappleWine)
        {
            SelectVat(Vessel);
            if (batch is null)
            {
                BrewChoice = (Brew)(button - CellarButton.Wheat);
            }
        }
        else if (ReadingBrews)
        {
            if (button == CellarButton.Primary)
            {
                SelectVat(Vessel);
            }
            else if (book.Log.Count > 0 && button is CellarButton.Previous or CellarButton.Next)
            {
                int step = button == CellarButton.Previous ? -1 : 1;
                BrewPageIndex = (BrewPageIndex + step + book.Log.Count) % book.Log.Count;
            }
        }
        else if (batch is null && button == CellarButton.Starter)
        {
            do
            {
                BrewStarter = (JarCulture)(((int)BrewStarter + 1) % TinyFarmCultures.Count(State));
            }
            while (!TinyFarmCultures.Known(State, BrewStarter));
        }
        else if (batch is null && button == CellarButton.Style)
        {
            int level = TinyFarmCultures.Level(TinyFarmCultures.Experience(State));
            BrewMethod = (CellarStyle)(((int)BrewMethod + 1) % level);
        }
        else if (button == CellarButton.Primary && State.CurrentScene == TinyFarmBrewing.Room)
        {
            ApplyBrew(batch);
        }
    }

    private void ApplyBrew(VatBatch? batch)
    {
        int day = TinyFarmCommerce.Today(State);
        if (TinyFarmBrewing.Stage(batch, day) == VatStage.Brewing)
        {
            return;
        }
        var plan = BrewPreview;
        var action = batch is null ? BrewAction.Fill : BrewAction.Bottle;
        var intent = new BrewIntent(action, Vessel, plan.Recipe, day, plan.Number, plan.Culture, plan.Style);
        var result = Execute(intent).Results[0];
        var row = TinyFarmBrewing.Recipes[(int)plan.Recipe];
        if (result.Status != IntentResultStatus.Accepted)
        {
            CellarNotice = result.Reason switch
            {
                IntentReason.InventoryFull => "Make space for one bottle. The brew will keep.",
                IntentReason.MissingIngredient => "Missing supplies. " + row.Source,
                _ => "Check this vat again before working."
            };
        }
        else if (batch is null)
        {
            CellarNotice = $"Vat {Vessel + 1} filled. {row.Drink.Name} ready on {TinyFarmCalendar.Date(TinyFarmBrewing.Due(plan))}.";
        }
        else
        {
            int tip = TinyFarmBrewing.Tip(plan);
            string bonus = tip > 0 ? $"   +{tip}c" : "";
            string use = row.Order is null ? "P for vinegar or ship it." : "M for delivery orders.";
            CellarNotice = $"{row.Drink.Name} bottled   /   +{TinyFarmBrewing.Award(plan)} XP{bonus}   /   {use}";
        }
        Status = CellarNotice;
    }
}
