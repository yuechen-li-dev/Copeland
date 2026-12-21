using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum GlassButton { Garden, Curing, Sweets, Cacao, Vanilla, Pineapple, Primary, Special }

public sealed partial class TinyFarmGame
{
    public bool AtGlassDoor
    {
        get
        {
            if (!TinyFarmGlass.Open(State) || State.CurrentScene != TinyFarmSceneIds.Farm)
            {
                return false;
            }
            var tile = State.ActorScene(TinyFarmIds.Player).Position;
            return tile.X is >= 11 and <= 13 && tile.Y is 4 or 5
                && TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes) is null;
        }
    }

    public GlassButton GlassPage { get; private set; }
    public GlassCrop GlassSelection { get; private set; }
    public string GlassNotice { get; private set; } = "";

    public GlassAction? GlassWork
    {
        get
        {
            if (!TinyFarmGlass.Invited(State))
            {
                return null;
            }
            if (State.Slice!.Glass is not { } garden)
            {
                return GlassAction.Build;
            }
            if (!TinyFarmGlass.Open(State))
            {
                return null;
            }
            if (GlassPage == GlassButton.Sweets)
            {
                return GlassAction.Make;
            }
            if (GlassPage == GlassButton.Curing)
            {
                if (garden.Tray is not { } tray)
                {
                    return GlassAction.Prepare;
                }
                if (tray.Crop != GlassSelection || TinyFarmCommerce.Today(State) < TinyFarmGlass.TrayDue(tray))
                {
                    return null;
                }
                return TinyFarmGlass.NeedsTurn(tray) ? GlassAction.Turn : GlassAction.Collect;
            }
            return TinyFarmGlass.Stage(State, GlassSelection) switch
            {
                GlassStage.Empty => GlassAction.Plant,
                GlassStage.Flowering => GlassAction.Tend,
                GlassStage.Ripe => GlassAction.Pick,
                _ when TinyFarmGlass.CanSun(State, GlassSelection) => GlassAction.Sun,
                _ => null
            };
        }
    }

    private void OpenGlass()
    {
        Remark = null;
        GlassNotice = "";
        GlassPage = GlassButton.Garden;
        GlassSelection = GlassCrop.Cacao;
        uiFlow.Push(TinyFarmScreen.Glass);
    }

    private void HandleGlassInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            int step = input.WasPressed(GameControls.UiLeft) ? 2 : 1;
            UseGlass((GlassButton)(((int)GlassPage + step) % 3));
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int step = input.WasPressed(GameControls.UiUp) ? 2 : 1;
            UseGlass(GlassButton.Cacao + ((int)GlassSelection + step) % 3);
        }
        else if (input.WasPressed(GameControls.Kitchen))
        {
            UseGlass(GlassButton.Special);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseGlass(GlassButton.Primary);
        }
    }

    private void UseGlass(GlassButton button)
    {
        GlassNotice = "";
        if (button is not (GlassButton.Primary or GlassButton.Special))
        {
            if (!TinyFarmGlass.Open(State))
            {
                return;
            }
            if (button is GlassButton.Garden or GlassButton.Curing or GlassButton.Sweets)
            {
                GlassPage = button;
                if (button == GlassButton.Curing && State.Slice!.Glass!.Tray is { } tray)
                {
                    GlassSelection = tray.Crop;
                }
            }
            else
            {
                GlassSelection = (GlassCrop)(button - GlassButton.Cacao);
            }
            return;
        }

        if (GlassWork is not { } work || !TinyFarmGlass.AtHome(State))
        {
            return;
        }
        if (button == GlassButton.Special)
        {
            if (work != GlassAction.Tend)
            {
                return;
            }
            work = GlassAction.SpecialCare;
        }
        var crop = GlassSelection;
        int day = TinyFarmCommerce.Today(State);
        var result = Execute(new GlassIntent(work, crop, day)).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            GlassNotice = result.Reason switch
            {
                IntentReason.InventoryFull => "Free a bag slot or split a full stack. Your work is safe.",
                IntentReason.MissingIngredient when work == GlassAction.SpecialCare =>
                    "Bring the import from Willow Landing or choose ordinary care.",
                IntentReason.MissingIngredient => "Bring the ingredients in your bag. Check the curing tray for supplies.",
                IntentReason.InsufficientSpirit => "Rest or eat something to restore SP.",
                IntentReason.InsufficientFunds => "The glazier needs 48 coins for the panes and copper pipes.",
                _ => "Check the date and the selected plant."
            };
            return;
        }

        var variety = TinyFarmGlass.Plants[(int)crop];
        var cure = TinyFarmGlass.Cures[(int)crop];
        var sweet = TinyFarmGlass.Sweets[(int)crop];
        GlassNotice = work switch
        {
            GlassAction.Build => "The glazier sets the last pane. Nima's plants arrive at dawn.",
            GlassAction.Plant => $"{variety.Name} planted. The wick keeps the pot watered between visits.",
            GlassAction.Sun => "A little more light brings flowering one dawn closer. The mirror resets tomorrow.",
            GlassAction.Tend => $"Tended and watered. Pick on {TinyFarmCalendar.Date(day + variety.Ripen)} or later.",
            GlassAction.SpecialCare => $"Special care applied for this harvest. Pick from {TinyFarmCalendar.Date(TinyFarmGlass.Due(crop, State.Slice!.Glass!.Plant(crop)!))}.",
            GlassAction.Pick => $"{variety.Harvest} x{result.Events[0].Amount} picked. New growth has started. Try the curing tray.",
            GlassAction.Prepare => "One batch on the tray. It will wait for you.",
            GlassAction.Turn => "The scent has changed. Finish drying in the air above the flue.",
            GlassAction.Collect => $"{cure.Name} x{cure.Count} collected. The tray is free.",
            _ when State.Slice!.Glass!.FirstSweet == day => $"{sweet.Name} made. Z   Plan a feast. Check the board tomorrow for Bram.",
            _ => $"{sweet.Name} made. Ship it, share it or keep it for the road."
        };
        Status = GlassNotice;
    }
}
