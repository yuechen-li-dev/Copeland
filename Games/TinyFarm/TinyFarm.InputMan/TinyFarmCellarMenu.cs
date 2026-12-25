using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum CellarButton
{
    West, Middle, East, Turnip, Radish, Carrot, Cabbage, Beans, Peppers, Primary,
    Crocks, Cultures, Journal, Previous, Next, Style, Grade,
    Brews, Wheat, Brown, Maize, Mead, GrapeWine, Cider, PearWine, PineappleWine, Log, Starter,
    Fruit, Orchard, Press, Vinegar, Grape, Apple, Pear, Pineapple,
    Vault, Oak, Mulberry, WestRack, EastRack, Reserve, Blend, Swap, Parent,
    Master, House, Equipment, Trade, Ice, Forecast,
    Circle, Serve, History, Palates, Together, FirstSeat, SecondSeat,
    Grand, GardenCup, CellarCup, Letters, Toast, Album,
    Dairy, PotLeft, PotRight, Upper, Lower, DairyNotes, MilkLot, MilkRecipe, MilkCulture, WheelPress
}

public enum CellarPage { Crocks, Cultures, Journal, Brews, Fruit, Vault, Master, Circle, Grand, Dairy }

public sealed partial class TinyFarmGame
{
    public int Vessel { get; private set; }
    public Pickle Pickling { get; private set; }
    public string CellarNotice { get; private set; } = "";

    public CellarPage BookPage { get; private set; }
    public JarCulture Starter { get; private set; }
    public JarCulture ViewedStarter { get; private set; }
    private CellarStyle chosenMethod;
    private bool keepBest;
    public CellarStyle Method { get; private set; }
    public bool SaveBest { get; private set; }
    public int NoteIndex { get; private set; }

    public Tasting? CurrentNote => TinyFarmCellar.Progress(State).Book?.Notes.ElementAtOrDefault(NoteIndex);

    public CrockBatch CellarPreview
    {
        get
        {
            var cellar = TinyFarmCellar.Progress(State);
            if (cellar.Get(Vessel) is { } batch)
            {
                return batch;
            }
            var recipe = TinyFarmCellar.Recipes[(int)Pickling];
            bool preview = BookPage == CellarPage.Cultures;
            var grade = ProduceCounts.Grade(State, recipe, !(preview ? SaveBest : keepBest));
            var culture = preview ? ViewedStarter : Starter;
            var style = preview ? Method : chosenMethod;
            return new CrockBatch(cellar.Started + 1, Pickling, TinyFarmCommerce.Today(State), culture, style, grade,
                TinyFarmMaster.Capture(State, culture, false));
        }
    }

    public int? NearbyCrock
    {
        get
        {
            if (State.CurrentScene != TinyFarmCellar.Room && State.CurrentScene != TinyFarmBrewing.Room)
            {
                return null;
            }
            var position = State.ActorScene(TinyFarmIds.Player).Position;
            for (int i = 0; i < TinyFarmCellar.Capacity; i++)
            {
                if (Math.Abs(position.X - TinyFarmCellar.Column(i)) <= 1
                    && Math.Abs(position.Y - TinyFarmCellar.Row) <= 1)
                {
                    return i;
                }
            }
            return null;
        }
    }

    private string? CellarNews()
    {
        if (DairyNews() is string dairy)
        {
            return dairy;
        }
        if (State.Slice?.Master?.Cooling?.Due == TinyFarmCommerce.Today(State))
        {
            return "Cold finish ready behind the snowflake door.   TAB then H   Cellarmaster";
        }
        if (BrewNews() is { } ready)
        {
            return ready;
        }
        if (State.Slice?.Vault is { } vault)
        {
            foreach (var vintage in new[] { vault.Oak, vault.Mulberry })
            {
                if (vintage is not null)
                {
                    int age = TinyFarmCommerce.Today(State) - vintage.Drawn;
                    if (age is 7 or TinyFarmCalendar.SeasonLength or TinyFarmCalendar.YearLength)
                    {
                        return $"{vintage.Wood}   /   {vintage.Name} is now {TinyFarmVault.Finish(age)}.   TAB then B   Vault";
                    }
                }
            }
        }
        if (FruitNews() is { } orchard)
        {
            return orchard;
        }
        if (State.Slice?.Cellar is not { } cellar)
        {
            return null;
        }
        int day = TinyFarmCommerce.Today(State);
        for (int i = 0; i < TinyFarmCellar.Capacity; i++)
        {
            if (cellar.Get(i) is not { } batch)
            {
                continue;
            }
            var stage = TinyFarmCellar.Stage(batch, day);
            if (stage != TinyFarmCellar.Stage(batch, day - 1) && TinyFarmCellar.Ready(batch, day) is { } jar)
            {
                return $"Crock {i + 1}   /   {jar.Name} ready.   TAB   Check the cellar book.";
            }
        }
        return null;
    }

    private void OpenCellar()
    {
        Remark = null;
        BookPage = CellarPage.Crocks;
        Starter = TinyFarmMaster.DefaultStarter(State);
        chosenMethod = CellarStyle.Classic;
        keepBest = false;
        NoteIndex = 0;
        Pickling = Pickle.Turnip;
        SelectCrock(NearbyCrock ?? 0);
        BrewChoice = Brew.Wheat;
        BrewStarter = TinyFarmMaster.DefaultStarter(State);
        BrewMethod = CellarStyle.Classic;
        if (State.CurrentScene == TinyFarmBrewing.Room)
        {
            UseCellar(CellarButton.Brews);
        }
        SelectedFruit = NearbyTree ?? Fruit.Grape;
        FruitMode = State.CurrentScene == TinyFarmBrewing.Room ? CellarButton.Press : CellarButton.Orchard;
        if (State.CurrentScene == TinyFarmVine.Room || AtPress)
        {
            UseCellar(CellarButton.Fruit);
        }
        if (State.CurrentScene == TinyFarmVault.Room)
        {
            UseCellar(CellarButton.Vault);
        }
        if (State.CurrentScene == TinyFarmMaster.Room)
        {
            UseCellar(CellarButton.Master);
        }
        if (State.CurrentScene == TinyFarmSceneIds.Tavern && TinyFarmCircle.Enabled(State))
        {
            OpenCircle();
        }
        if (TinyFarmGrand.Enabled(State) && (TinyFarmFestival.Playing(State) || TinyFarmGrand.Guest(State) is not null
            || TinyFarmFerry.AtPier(State) && TinyFarmHarbour.Unlocked(State)))
        {
            OpenGrand();
        }
        uiFlow.Push(TinyFarmScreen.Cellar);
    }

    private void SelectCrock(int index)
    {
        Vessel = index;
        CellarNotice = "";
        if (TinyFarmCellar.Progress(State).Get(Vessel) is { } batch)
        {
            Pickling = batch.Recipe;
        }
    }

    private void HandleCellarInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.DairyPage))
        {
            UseCellar(CellarButton.Dairy);
            return;
        }
        if (input.WasPressed(GameControls.GrandPage))
        {
            UseCellar(CellarButton.Grand);
            return;
        }
        if (input.WasPressed(GameControls.CirclePage))
        {
            UseCellar(BookPage == CellarPage.Circle ? CellarButton.Crocks : CellarButton.Circle);
            return;
        }
        if (input.WasPressed(GameControls.MasterPage))
        {
            UseCellar(BookPage == CellarPage.Master ? CellarButton.Crocks : CellarButton.Master);
            return;
        }
        if (input.WasPressed(GameControls.VaultPage))
        {
            UseCellar(BookPage == CellarPage.Vault ? CellarButton.Crocks : CellarButton.Vault);
            return;
        }
        if (input.WasPressed(GameControls.FruitPage))
        {
            UseCellar(BookPage == CellarPage.Fruit ? CellarButton.Crocks : CellarButton.Fruit);
            return;
        }
        if (input.WasPressed(GameControls.BrewPage))
        {
            UseCellar(BookPage == CellarPage.Brews ? CellarButton.Crocks : CellarButton.Brews);
            return;
        }
        if (BookPage == CellarPage.Brews)
        {
            HandleBrewInput(input);
            return;
        }
        if (BookPage == CellarPage.Vault)
        {
            HandleVaultInput(input);
            return;
        }
        if (BookPage == CellarPage.Master)
        {
            HandleMasterInput(input);
            return;
        }
        if (BookPage == CellarPage.Dairy)
        {
            HandleDairyInput(input);
            return;
        }
        if (BookPage == CellarPage.Grand)
        {
            HandleGrandInput(input);
            return;
        }
        if (BookPage == CellarPage.Circle)
        {
            HandleCircleInput(input);
            return;
        }
        if (BookPage == CellarPage.Fruit)
        {
            HandleFruitInput(input);
            return;
        }
        if (input.WasPressed(GameControls.Kitchen))
        {
            UseCellar(CellarButton.Crocks + ((int)BookPage + 1) % (int)CellarPage.Brews);
            return;
        }
        if (BookPage != CellarPage.Crocks)
        {
            if (input.WasPressed(GameControls.UiLeft))
            {
                UseCellar(CellarButton.Previous);
            }
            else if (input.WasPressed(GameControls.UiRight))
            {
                UseCellar(CellarButton.Next);
            }
            else if (input.WasPressed(GameControls.UiUp))
            {
                UseCellar(CellarButton.Style);
            }
            else if (input.WasPressed(GameControls.UiDown))
            {
                UseCellar(CellarButton.Grade);
            }
            else if (input.WasPressed(GameControls.UiConfirm))
            {
                UseCellar(CellarButton.Primary);
            }
            return;
        }
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            int step = input.WasPressed(GameControls.UiLeft) ? -1 : 1;
            SelectCrock((Vessel + step + TinyFarmCellar.Capacity) % TinyFarmCellar.Capacity);
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int step = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            int count = TinyFarmCellar.Recipes.Count;
            UseCellar(CellarButton.Turnip + ((int)Pickling + step + count) % count);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseCellar(CellarButton.Primary);
        }
    }

    private void BrowseCellar(CellarButton button)
    {
        var cellar = TinyFarmCellar.Progress(State);
        if (button is CellarButton.Previous or CellarButton.Next)
        {
            int step = button == CellarButton.Previous ? -1 : 1;
            if (BookPage == CellarPage.Cultures)
            {
                int count = TinyFarmCultures.Count(State);
                ViewedStarter = (JarCulture)(((int)ViewedStarter + count + step) % count);
            }
            else if (cellar.Book is { } book)
            {
                NoteIndex = (NoteIndex + book.Notes.Count + step) % book.Notes.Count;
            }
            return;
        }
        if (BookPage == CellarPage.Journal || cellar.Get(Vessel) is not null)
        {
            if (button == CellarButton.Primary)
            {
                BookPage = CellarPage.Crocks;
            }
            return;
        }
        switch (button)
        {
            case CellarButton.Primary when TinyFarmCultures.Known(State, ViewedStarter):
                Starter = ViewedStarter;
                chosenMethod = Method;
                keepBest = SaveBest;
                BookPage = CellarPage.Crocks;
                break;
            case CellarButton.Style:
                int count = TinyFarmCultures.Level(TinyFarmCultures.Experience(State));
                Method = (CellarStyle)(((int)Method + 1) % count);
                break;
            case CellarButton.Grade:
                SaveBest = !SaveBest;
                break;
        }
    }

    private void UseCellar(CellarButton button)
    {
        if (button == CellarButton.Dairy && TinyFarmDairy.Enabled(State))
        {
            OpenDairy();
            return;
        }
        if (button == CellarButton.Grand && TinyFarmGrand.Enabled(State))
        {
            OpenGrand();
            return;
        }
        if (button == CellarButton.Circle && TinyFarmCircle.Enabled(State))
        {
            OpenCircle();
            return;
        }
        if (button == CellarButton.Master && TinyFarmMaster.Enabled(State))
        {
            BookPage = CellarPage.Master;
            SelectMaster(NearbyWorkbench ?? CellarButton.House);
            return;
        }
        if (button == CellarButton.Vault && TinyFarmVault.Enabled(State))
        {
            BookPage = CellarPage.Vault;
            SelectStation(VaultStation ?? CellarButton.Oak);
            return;
        }
        if (button == CellarButton.Fruit && TinyFarmVine.Enabled(State))
        {
            BookPage = CellarPage.Fruit;
            CellarNotice = "";
            return;
        }
        if (button == CellarButton.Brews && TinyFarmBrewing.Enabled(State))
        {
            if (BookPage == CellarPage.Fruit && FruitMode == CellarButton.Press)
            {
                BrewChoice = TinyFarmVine.Fruits[(int)SelectedFruit].Brew;
                var brewery = TinyFarmBrewing.Progress(State);
                for (int offset = 0; offset < TinyFarmBrewing.Capacity; offset++)
                {
                    int candidate = (Vessel + offset) % TinyFarmBrewing.Capacity;
                    if (brewery.Get(candidate) is null)
                    {
                        Vessel = candidate;
                        break;
                    }
                }
            }
            BookPage = CellarPage.Brews;
            SelectVat(Vessel);
            return;
        }
        if (button is >= CellarButton.Crocks and <= CellarButton.Journal)
        {
            if (BookPage is CellarPage.Brews or CellarPage.Fruit or CellarPage.Vault or CellarPage.Master or CellarPage.Circle or CellarPage.Grand or CellarPage.Dairy)
            {
                SelectCrock(Vessel);
            }
            BookPage = (CellarPage)(button - CellarButton.Crocks);
            ViewedStarter = TinyFarmCellar.Progress(State).Get(Vessel)?.Culture ?? Starter;
            Method = chosenMethod;
            SaveBest = keepBest;
            NoteIndex = 0;
            CellarNotice = "";
            return;
        }
        if (BookPage == CellarPage.Brews)
        {
            UseBrew(button);
            return;
        }
        if (BookPage == CellarPage.Vault)
        {
            UseVault(button);
            return;
        }
        if (BookPage == CellarPage.Master)
        {
            UseMaster(button);
            return;
        }
        if (BookPage == CellarPage.Dairy)
        {
            UseDairy(button);
            return;
        }
        if (BookPage == CellarPage.Grand)
        {
            UseGrand(button);
            return;
        }
        if (BookPage == CellarPage.Circle)
        {
            UseCircle(button);
            return;
        }
        if (BookPage == CellarPage.Fruit)
        {
            UseFruit(button);
            return;
        }
        if (BookPage != CellarPage.Crocks)
        {
            BrowseCellar(button);
            return;
        }
        if (button > CellarButton.Primary)
        {
            return;
        }
        if (button <= CellarButton.East)
        {
            SelectCrock((int)button);
            return;
        }
        var cellar = TinyFarmCellar.Progress(State);
        var batch = cellar.Get(Vessel);
        if (button != CellarButton.Primary)
        {
            if (batch is null)
            {
                Pickling = (Pickle)(button - CellarButton.Turnip);
                CellarNotice = "";
            }
            return;
        }
        int day = TinyFarmCommerce.Today(State);
        if (State.CurrentScene != TinyFarmCellar.Room || batch is not null && TinyFarmCellar.Ready(batch, day) is null)
        {
            return;
        }
        var action = batch is null ? CellarAction.Pack : CellarAction.Lift;
        var intent = new CellarIntent(action, Vessel, Pickling, day, batch?.Number ?? cellar.Started + 1,
            Starter, chosenMethod, keepBest);
        var result = Execute(intent).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            CellarNotice = result.Reason switch
            {
                IntentReason.MissingIngredient => "Bring the vegetables in your bag. The crock and brine are provided.",
                IntentReason.InventoryFull => "Make space in your bag. The batch will wait here.",
                _ => "Check this crock again before working."
            };
        }
        else if (batch is null)
        {
            var recipe = TinyFarmCellar.Recipes[(int)Pickling];
            CellarNotice = $"Batch {intent.Batch} packed. First taste on {TinyFarmCalendar.Date(day + recipe.YoungDay)}. Check TAB from anywhere.";
        }
        else
        {
            var jar = TinyFarmCellar.Ready(batch, day)!;
            if (CurrentNote is not { } note)
            {
                CellarNotice = $"{jar.Name} in your bag. Eat, gift or ship the jar.";
                Status = CellarNotice;
                return;
            }
            string extra = note.Tip > 0 ? $"   +{note.Tip}c." : "";
            if (TinyFarmCellar.Progress(State).Book?.Experience == note.XP)
            {
                extra += "   Nell sent Abbey Reserve!";
            }
            CellarNotice = $"{jar.Name}   /   +{note.XP} XP{extra}   See Tastings.";
        }
        Status = CellarNotice;
    }
}
