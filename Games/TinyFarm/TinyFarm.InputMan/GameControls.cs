using InputMan.Core;

namespace TinyFarm.InputMan;

/// <summary>Application-owned logical control declarations. InputMan remains unaware of game meaning.</summary>
public static class GameControls
{
    public static readonly ActionMapId Gameplay = new("Gameplay");
    public static readonly ActionMapId Ui = new("UI");
    public static readonly ActionMapId TextEntry = new("TextEntry");
    public static readonly ActionMapId Shortcuts = new("Shortcuts");
    public static readonly ActionMapId Dialogue = new("Dialogue");
    public static readonly ActionMapId Rebind = new("Rebind");

    public static readonly ActionId Save = new("Save");
    public static readonly ActionId Load = new("Load");
    public static readonly ActionId Quit = new("Quit");
    public static readonly ActionId ToggleHud = new("Presentation.ToggleHud");
    public static readonly ActionId ToggleInspector = new("Presentation.ToggleInspector");
    public static readonly ActionId CleanCapture = new("Presentation.CleanCapture");
    public static readonly ActionMapId System = new("System");
    public static readonly ActionId Interact = new("Interact");
    public static readonly ActionId Pause = new("Pause");
    public static readonly ActionId ToggleInventory = new("ToggleInventory");
    public static readonly ActionId ToggleStats = new("ToggleStats");
    public static readonly ActionId DairyPage = new("UI.DairyPage");
    public static readonly ActionId GrandPage = new("UI.GrandPage");
    public static readonly ActionId CirclePage = new("UI.CirclePage");
    public static readonly ActionId MasterPage = new("UI.MasterPage");
    public static readonly ActionId VaultPage = new("UI.VaultPage");
    public static readonly ActionId FruitPage = new("UI.FruitPage");
    public static readonly ActionId BrewPage = new("UI.BrewPage");
    public static readonly ActionId BrewStyle = new("UI.BrewStyle");
    public static readonly ActionId Kitchen = new("UI.Kitchen");
    public static readonly ActionId UiConfirm = new("UI.Confirm");
    public static readonly ActionId UiPurchase = new("UI.Purchase");
    public static readonly ActionId UiCancel = new("UI.Cancel");
    public static readonly ActionId UiUp = new("UI.Up");
    public static readonly ActionId UiDown = new("UI.Down");
    public static readonly ActionId UiLeft = new("UI.Left");
    public static readonly ActionId UiRight = new("UI.Right");
    public static readonly ActionId UiSearchFinish = new("UI.SearchFinish");
    public static readonly ActionId Hotbar1 = new("Hotbar1");
    public static readonly ActionId Hotbar2 = new("Hotbar2");
    public static readonly ActionId Hotbar3 = new("Hotbar3");
    public static readonly ActionId Hotbar4 = new("Hotbar4");
    public static readonly ActionId UseSelected = new("UseSelected");
    public static readonly ActionId CycleCell = new("CycleCell");
    public static readonly ActionId Almanac = new("Almanac");
    public static readonly ActionId Cellar = new("Cellar");
    public static readonly ActionId Feast = new("Feast");
    public static readonly ActionId Glass = new("Glass");
    public static readonly ActionId Ferry = new("Ferry");
    public static readonly ActionId Lane = new("Lane");
    public static readonly ActionId Trade = new("Trade");
    public static readonly ActionId Friends = new("Friends");
    public static readonly ActionId Fair = new("Fair");
    public static readonly ActionId Giants = new("Giants");
    public static readonly ActionId Fields = new("Fields");
    public static readonly ActionId Charge = new("Charge");
    public static readonly ActionId CycleSeed = new("CycleSeed");
    public static readonly ActionId Sword = new("Sword");
    public static readonly ActionId Dodge = new("Dodge");
    public static readonly ActionId Eat = new("Eat");
    public static readonly ActionId Sleep = new("Sleep");
    public static readonly ActionId DialogueAdvance = new("DialogueAdvance");
    public static readonly ActionId DialogueChoiceUp = new("DialogueChoiceUp");
    public static readonly ActionId DialogueChoiceDown = new("DialogueChoiceDown");
    public static readonly ActionId DialogueConfirm = new("DialogueConfirm");
    public static readonly ActionId DialogueCancel = new("DialogueCancel");
    public static readonly AxisId MoveX = new("MoveX");
    public static readonly AxisId MoveY = new("MoveY");
    public static readonly Axis2Id Move = new("Move");

    /// <summary>The Sleeping Spring's own InputMan profile (the game shell translates its actions into these).</summary>
    public static InputProfile CreateProfile()
    {
        List<Binding> gameplayBindings =
        [
            Bind.Action(Controls.Gamepad(GamepadButton.West), Sword),
            Bind.Action(Controls.Gamepad(GamepadButton.DpadUp), Hotbar1),
            Bind.Action(Controls.Gamepad(GamepadButton.DpadDown), Hotbar2),
            Bind.Action(Controls.Gamepad(GamepadButton.DpadLeft), Hotbar3),
            Bind.Action(Controls.Gamepad(GamepadButton.DpadRight), Hotbar4),
            Bind.Action(Controls.Gamepad(GamepadButton.North), UseSelected),
            Bind.Action(Controls.Gamepad(GamepadButton.RightStick), CycleCell, name: "CycleCell.Gamepad"),
            Bind.Action(Controls.Key(KeyboardKey.Q), CycleCell, name: "CycleCell.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.U), Almanac, name: "Almanac.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.Tab), Cellar, name: "Cellar.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.Z), Feast, name: "Feast.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.O), Glass, name: "Glass.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.Y), Ferry, name: "Ferry.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.L), Lane, name: "Lane.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.M), Trade, name: "Trade.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.P), Friends, name: "Friends.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.H), Fair, name: "Fair.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.V), Giants, name: "Giants.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.F), Fields, name: "Fields.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.G), Charge, name: "Charge.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.T), CycleSeed, name: "CycleSeed.Keyboard"),
            Bind.Action(Controls.Gamepad(GamepadButton.LeftStick), CycleSeed, name: "CycleSeed.Gamepad"),
            .. Input.Wasd(MoveX, MoveY),
            .. Input.GamepadLeftStick(MoveX, MoveY, deadzone: 0.15f),
            Bind.Action(Controls.Key(KeyboardKey.E), Interact, name: "Interact.Keyboard"),
            Bind.Action(Controls.Gamepad(GamepadButton.South), Interact, name: "Interact.Gamepad"),
            Bind.Action(Controls.Key(KeyboardKey.Escape), Pause, name: "Pause.Keyboard"),
            Bind.Action(Controls.Gamepad(GamepadButton.Start), Pause, name: "Pause.Gamepad"),
            Bind.Action(Controls.Key(KeyboardKey.I), ToggleInventory, name: "Inventory.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.C), ToggleStats, name: "Stats.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.Number1), Hotbar1, name: "Hotbar1.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.Number2), Hotbar2, name: "Hotbar2.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.Number3), Hotbar3, name: "Hotbar3.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.Number4), Hotbar4, name: "Hotbar4.Keyboard"),
            Bind.Action(Controls.Key(KeyboardKey.K), UseSelected, name: "UseSelected.Keyboard"),
            Bind.ActionChord(
                Controls.Key(KeyboardKey.F),
                Interact,
                ButtonEdge.Pressed,
                name: "Interact.AlternateChord",
                modifiers: Controls.Key(KeyboardKey.LeftShift)),
            Bind.Action(Controls.Key(KeyboardKey.J), Sword),
            Bind.Action(Controls.Key(KeyboardKey.Space), Dodge),
            Bind.Action(Controls.Key(KeyboardKey.R), Eat),
            Bind.Action(Controls.Key(KeyboardKey.B), Sleep),
            Bind.Action(Controls.Gamepad(GamepadButton.East), Dodge),
            Bind.Action(Controls.Gamepad(GamepadButton.RightShoulder), Eat),
            Bind.Action(Controls.Gamepad(GamepadButton.Back), ToggleInventory),
        ];

        return Input.Profile(
            [
                Input.Map(System, 300, [
                    Bind.Action(Controls.Key(KeyboardKey.F9), ToggleHud),
                    Bind.Action(Controls.Key(KeyboardKey.F10), ToggleInspector),
                    Bind.Action(Controls.Key(KeyboardKey.F11), CleanCapture)
                ]),
                Input.Map(Shortcuts, 20, [
                    Bind.Action(Controls.Key(KeyboardKey.F), Save),
                    Bind.Action(Controls.Key(KeyboardKey.N), Load),
                    Bind.Action(Controls.Key(KeyboardKey.Q), Quit)
                ]),
                Input.Map(TextEntry, 400, [
                    Bind.Action(Controls.Key(KeyboardKey.Enter), UiSearchFinish),
                    Bind.Action(Controls.Key(KeyboardKey.Escape), UiCancel),
                    Bind.Action(Controls.Gamepad(GamepadButton.East), UiCancel)
                ]),
                Input.Map(
                    Dialogue,
                    200,
                    [
                        Bind.Action(Controls.Gamepad(GamepadButton.DpadUp), DialogueChoiceUp),
                        Bind.Action(Controls.Gamepad(GamepadButton.DpadDown), DialogueChoiceDown),
                        Bind.Action(Controls.Key(KeyboardKey.Space), DialogueAdvance, consume: ConsumeMode.ControlOnly),
                        Bind.Action(Controls.Key(KeyboardKey.ArrowUp), DialogueChoiceUp, consume: ConsumeMode.ControlOnly),
                        Bind.Action(Controls.Key(KeyboardKey.ArrowDown), DialogueChoiceDown, consume: ConsumeMode.ControlOnly),
                        Bind.Action(Controls.Key(KeyboardKey.E), DialogueConfirm, consume: ConsumeMode.ControlOnly),
                        Bind.Action(Controls.Key(KeyboardKey.Enter), DialogueConfirm, consume: ConsumeMode.ControlOnly),
                        Bind.Action(Controls.Gamepad(GamepadButton.South), DialogueConfirm, consume: ConsumeMode.ControlOnly),
                        Bind.Action(Controls.Key(KeyboardKey.Escape), DialogueCancel, consume: ConsumeMode.ControlOnly),
                        Bind.Action(Controls.Gamepad(GamepadButton.East), DialogueCancel, consume: ConsumeMode.ControlOnly),
                    ]),
                Input.Map(
                    Ui,
                    100,
                    [
                        Bind.Action(Controls.Key(KeyboardKey.Y), DairyPage),
                        Bind.Action(Controls.Key(KeyboardKey.G), GrandPage),
                        Bind.Action(Controls.Key(KeyboardKey.T), CirclePage),
                        Bind.Action(Controls.Key(KeyboardKey.H), MasterPage),
                        Bind.Action(Controls.Gamepad(GamepadButton.LeftStick), MasterPage),
                        Bind.Action(Controls.Key(KeyboardKey.B), VaultPage),
                        Bind.Action(Controls.Gamepad(GamepadButton.RightStick), VaultPage),
                        Bind.Action(Controls.Key(KeyboardKey.P), FruitPage),
                        Bind.Action(Controls.Gamepad(GamepadButton.LeftShoulder), FruitPage),
                        Bind.Action(Controls.Key(KeyboardKey.V), BrewPage),
                        Bind.Action(Controls.Gamepad(GamepadButton.West), BrewPage),
                        Bind.Action(Controls.Key(KeyboardKey.R), BrewStyle),
                        Bind.Action(Controls.Gamepad(GamepadButton.RightShoulder), BrewStyle),
                        Bind.Action(Controls.Key(KeyboardKey.X), Kitchen),
                        Bind.Action(Controls.Gamepad(GamepadButton.North), Kitchen),
                        Bind.Action(Controls.Key(KeyboardKey.Enter), UiPurchase),
                        Bind.Action(Controls.Gamepad(GamepadButton.South), UiPurchase),
                        Bind.Action(Controls.Key(KeyboardKey.Enter), UiConfirm),
                        Bind.Action(Controls.Key(KeyboardKey.ArrowUp), UiUp),
                        Bind.Action(Controls.Key(KeyboardKey.ArrowDown), UiDown),
                        Bind.Action(Controls.Key(KeyboardKey.ArrowLeft), UiLeft),
                        Bind.Action(Controls.Key(KeyboardKey.ArrowRight), UiRight),
                        Bind.Action(Controls.Gamepad(GamepadButton.DpadUp), UiUp),
                        Bind.Action(Controls.Gamepad(GamepadButton.DpadDown), UiDown),
                        Bind.Action(Controls.Gamepad(GamepadButton.DpadLeft), UiLeft),
                        Bind.Action(Controls.Gamepad(GamepadButton.DpadRight), UiRight),
                        Bind.Action(Controls.Key(KeyboardKey.I), UiCancel),
                        Bind.Action(Controls.Key(KeyboardKey.C), UiCancel),
                        Bind.Action(Controls.Key(KeyboardKey.E), UiConfirm, consume: ConsumeMode.ControlOnly, name: "Confirm.Keyboard"),
                        Bind.Action(Controls.Gamepad(GamepadButton.South), UiConfirm, consume: ConsumeMode.ControlOnly, name: "Confirm.Gamepad"),
                        Bind.Action(Controls.Key(KeyboardKey.Escape), UiCancel, consume: ConsumeMode.ControlOnly, name: "Cancel.Keyboard"),
                        Bind.Action(Controls.Gamepad(GamepadButton.East), UiCancel, consume: ConsumeMode.ControlOnly, name: "Cancel.Gamepad"),
                    ]),
                Input.Map(Gameplay, 10, gameplayBindings, canConsume: false),
                Input.Map(Rebind, 1000, [], canConsume: true),
            ],
            [Input.Axis2(Move, MoveX, MoveY)]);
    }
}
