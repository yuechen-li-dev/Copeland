using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    private GrandEntry[] grandTray = [];
    private HarbourRoute grandRoute;
    public GrandPage GrandTab { get; private set; }
    public int GrandIndex { get; private set; }
    public bool SecondLabel { get; private set; }
    public GrandMemory? Keepsake => GrandTab == GrandPage.Album
        ? TinyFarmGrand.Progress(State).Album.ElementAtOrDefault(GrandIndex) : null;
    public GrandOrder? GrandLetter => GrandTab == GrandPage.Letters
        ? TinyFarmGrand.Progress(State).Order ?? TinyFarmGrand.Offer(State, grandRoute) : Keepsake?.Letter;
    public GrandEntry? GrandSelection => GrandTab == GrandPage.Album
        ? Keepsake?.Entry : GrandLetter?.Cargo ?? grandTray.ElementAtOrDefault(GrandIndex);
    public ActorId? ToastGuest => GrandTab == GrandPage.Toast ? TinyFarmGrand.Guest(State) : Keepsake?.Guest;
    public int GrandCount => GrandTab == GrandPage.Album ? TinyFarmGrand.Progress(State).Album.Count : grandTray.Length;

    private void OpenGrand()
    {
        BookPage = CellarPage.Grand;
        grandRoute = HarbourRoute.Growers;
        if (TinyFarmFerry.AtPier(State) && TinyFarmHarbour.Unlocked(State))
        {
            SelectGrand(GrandPage.Letters);
        }
        else if (TinyFarmGrand.Guest(State) is not null && !TinyFarmGrand.Done(State, GrandPage.Toast))
        {
            SelectGrand(GrandPage.Toast);
        }
        else
        {
            SelectGrand(GrandPage.Garden);
        }
    }

    private void SelectGrand(GrandPage page)
    {
        GrandTab = page;
        GrandIndex = 0;
        SecondLabel = false;
        CellarNotice = "";
        if (page == GrandPage.Album || GrandLetter?.Cargo is not null)
        {
            grandTray = [];
            return;
        }
        grandTray = TinyFarmGrand.Tray(State, page);
        if (page == GrandPage.Toast)
        {
            var guest = TinyFarmGrand.Guest(State);
            bool dry = guest is { } friend && TinyFarmCircle.Dry(friend);
            int day = TinyFarmCommerce.Today(State);
            grandTray = grandTray.OrderBy(entry => !TinyFarmGrand.Mature(entry, day) || dry && entry.Bottle is not null).ToArray();
        }
        else if (page == GrandPage.Letters && TinyFarmGrand.Progress(State).Order is { } order)
        {
            grandTray = grandTray.OrderBy(entry => !TinyFarmGrand.Matches(order, entry)).ToArray();
        }
    }

    private void HandleGrandInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int step = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            SelectGrand((GrandPage)(((int)GrandTab + step + 5) % 5));
        }
        else if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            UseGrand(input.WasPressed(GameControls.UiLeft) ? CellarButton.Previous : CellarButton.Next);
        }
        else if (input.WasPressed(GameControls.Kitchen))
        {
            UseGrand(CellarButton.Swap);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseGrand(CellarButton.Primary);
        }
    }

    private void UseGrand(CellarButton button)
    {
        CellarNotice = "";
        var book = TinyFarmGrand.Progress(State);
        if (button is >= CellarButton.GardenCup and <= CellarButton.Album)
        {
            SelectGrand((GrandPage)(button - CellarButton.GardenCup));
        }
        else if (button is CellarButton.Previous or CellarButton.Next)
        {
            int count = Math.Max(1, GrandCount);
            int step = button == CellarButton.Next ? 1 : -1;
            GrandIndex = (GrandIndex + step + count) % count;
            SecondLabel = false;
        }
        else if (button == CellarButton.Swap)
        {
            if (GrandTab == GrandPage.Letters && book.Order is null)
            {
                grandRoute = (HarbourRoute)(((int)grandRoute + 1) % TinyFarmHarbour.Partners.Count);
            }
            else if (GrandSelection?.Bottle?.Second is not null)
            {
                SecondLabel = !SecondLabel;
            }
        }
        else if (button == CellarButton.Primary)
        {
            if (GrandTab == GrandPage.Album)
            {
                SelectGrand(Keepsake?.Page ?? GrandPage.Garden);
                return;
            }
            if (TinyFarmGrand.Closed(State, GrandTab, GrandSelection) is not null)
            {
                return;
            }
            var action = GrandTab switch
            {
                GrandPage.Garden => GrandAction.Garden,
                GrandPage.Cellar => GrandAction.Cellar,
                GrandPage.Toast => GrandAction.Toast,
                _ when book.Order is null => GrandAction.Sign,
                _ when book.Order.Sent == 0 => GrandAction.Dispatch,
                _ => GrandAction.Collect
            };
            var sample = GrandSelection?.Sample;
            if (action is GrandAction.Sign or GrandAction.Collect)
            {
                sample = null;
            }
            var intent = new GrandIntent(action, TinyFarmCommerce.Today(State), book.Revision,
                TinyFarmVault.Progress(State).Revision, sample?.Product, sample?.Lot ?? 0, GrandLetter?.Route ?? grandRoute);
            if (Execute(intent).Results[0].Status != IntentResultStatus.Accepted)
            {
                CellarNotice = "Could not record this entry. Nothing was spent.";
                return;
            }
            // Signing changes the terms on the page, never the bottle under the cursor.
            if (action != GrandAction.Sign)
            {
                SelectGrand(action == GrandAction.Dispatch ? GrandPage.Letters : GrandPage.Album);
            }
        }
    }
}
