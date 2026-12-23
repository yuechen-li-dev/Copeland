using System.Numerics;
using Aurelian.Games;
using Aurelian.Rendering.Contracts.Models;
using Aurelian.Runtime;
using Aurelian.Strategy;
using InputMan.Core;

namespace Dominatus.Game;

internal sealed class TacticalCamera
{
    public Vector3 Bounds = Battle.Strait;
    public Vector2 Center;
    public float Yaw;
    public float Distance = 116;
    public float Pitch = -1.04f;
    public Vector3 Direction => Camera3D.Direction(Yaw, Pitch);
    public Vector3 Eye => World(Center) - Direction * Distance;

    public static Vector3 World(Vector2 point) => new(point.X, 0, point.Y);

    public Matrix4x4 Matrix(float aspect) => Camera3D.Matrix(Eye, Direction, aspect, far: Bounds == Battle.Strait ? 680 : 2000);

    public bool Project(Vector3 position, Vector2 surface, out Vector2 pixel) =>
        Camera3D.TryProject(position, Matrix(surface.X / surface.Y), surface, out pixel);

    public bool Pick(Vector2 pixel, Vector2 surface, out Vector2 position)
    {
        bool hit = Camera3D.TryPickPlane(pixel, surface, Matrix(surface.X / surface.Y), 0, out var world);
        position = new(world.X, world.Z);
        return hit;
    }

    public void Update(GameTick tick)
    {
        var input = tick.Input;
        Pitch = Math.Clamp(Pitch + input.Axis("steeper", "lower") * tick.Seconds, -1.47f, -.08f);
        Yaw += input.Axis("left.turn", "right.turn") * tick.Seconds * 1.5f;
        var right = new Vector2(MathF.Cos(Yaw), MathF.Sin(Yaw));
        var down = new Vector2(-right.Y, right.X);
        var pan = right * input.Axis("left", "right") + down * input.Axis("up", "down");
        Center += pan * Distance * tick.Seconds * .72f;
        var pointer = input.Pointer;
        float zoom = input.Axis("out", "in") * tick.Seconds + pointer.Wheel.Y * .12f;
        if (zoom != 0)
        {
            Vector2 anchor = default;
            bool follow = pointer.Present && pointer.Wheel.Y != 0 && Pick(pointer.Position, pointer.Surface, out anchor);
            Distance = Math.Clamp(Distance * MathF.Exp(-zoom), 24, Bounds == Battle.Strait ? 210 : 850);
            if (follow && Pick(pointer.Position, pointer.Surface, out var after))
                Center += anchor - after;
        }
        var limits = new Vector2(Bounds.X, Bounds.Z);
        Center = Vector2.Clamp(Center, -limits, limits);
    }
}

internal sealed partial class FleetGame : IGame
{
    public bool CommandMode { get; set; }
    private bool showOrders = true;
    public bool ArmedCrossing { get; set; }
    public bool Large { get; set; }
    public bool Crossing { get; set; }
    private Vector3? destination;
    private float anchorY;
    private Battle battle = new();
    private Battle? deployment;
    private TacticalCamera camera = new();
    private EntitySelection<int> selection = new();
    private readonly FleetScene scene = new();
    private Vector2? drag;
    private Vector2 cursor;
    private bool planning = true;
    private bool fast;
    private int hover = -1;
    private int substep;
    private double phase;
    private float Lag => planning || battle.Tick == 0 || battle.Outcome != Result.Fighting
        ? 0 : (float)Math.Clamp(1 - phase, 0, 1);
    private GameContext? context;
    private string lastOrder = "AUTONOMOUS";
    private static readonly string[] Groups = ["wing1", "wing2", "wing3"];

    public GameManifest Manifest { get; } = new("dominatus", "DOMINATUS", new GameInputLayout(
    [
        new("select", "Select or drag", GameControl.Mouse(MouseButton.Primary)),
        new("order", "Move or focus fire", GameControl.Mouse(MouseButton.Secondary)),
        new("add", "Extend selection", GameControl.Key(KeyboardKey.LeftShift)),
        new("store", "Store group", GameControl.Key(KeyboardKey.LeftControl)),
        new("wing1", "Group 1", GameControl.Key(KeyboardKey.Number1)),
        new("wing2", "Group 2", GameControl.Key(KeyboardKey.Number2)),
        new("wing3", "Group 3", GameControl.Key(KeyboardKey.Number3)),
        new("all", "Select fleet", GameControl.Key(KeyboardKey.F)),
        new("center", "Frame selection", GameControl.Key(KeyboardKey.C)),
        new("hold", "Hold position", GameControl.Key(KeyboardKey.H)),
        new("auto", "Return to captains", GameControl.Key(KeyboardKey.G)),
        new("plan", "Tactical pause", GameControl.Key(KeyboardKey.Space)),
        new("speed", "Double speed", GameControl.Key(KeyboardKey.T)),
        new("height", "Set elevation", GameControl.Key(KeyboardKey.LeftAlt)),
        new("lower", "Lower view", GameControl.Key(KeyboardKey.K)),
        new("steeper", "Raise view", GameControl.Key(KeyboardKey.I)),
        new("command", "Launch fleet command", GameControl.Key(KeyboardKey.J)),
        new("vectors", "Toggle battlegroup orders", GameControl.Key(KeyboardKey.L)),
        new("war", "Launch 500 vs 500 combat", GameControl.Key(KeyboardKey.N)),
        new("mass", "Launch thousand-ship transit", GameControl.Key(KeyboardKey.B)),
        new("crossing", "Toggle crossing exercise", GameControl.Key(KeyboardKey.V)),
        new("restart", "Restart battle", GameControl.Key(KeyboardKey.R)),
        new("left", "Pan left", GameControl.Key(KeyboardKey.A)),
        new("right", "Pan right", GameControl.Key(KeyboardKey.D)),
        new("up", "Pan forward", GameControl.Key(KeyboardKey.W)),
        new("down", "Pan back", GameControl.Key(KeyboardKey.S)),
        new("left.turn", "Rotate left", GameControl.Key(KeyboardKey.Q)),
        new("right.turn", "Rotate right", GameControl.Key(KeyboardKey.E)),
        new("in", "Zoom in", GameControl.Key(KeyboardKey.Z)),
        new("out", "Zoom out", GameControl.Key(KeyboardKey.X))
    ]) { Pointer = true })
    {
        Tagline = "THE VESPER STRAIT    /    FLEET COMMAND",
        ControlsHint = "SPACE DEPLOY     DRAG SELECT     RIGHT CLICK ORDER     ESC MENU",
        DefaultDisplay = new(1440, 900),
        Graphics = Graphics3DSettings.Default with
        {
            SunDirection = Vector3.Normalize(new Vector3(-.6f, .65f, -.7f)),
            SunColor = new(1, .92f, .84f),
            SunIntensity = 3.5f,
            SkyAmbient = new(.36f, .45f, .65f),
            GroundAmbient = new(.14f, .19f, .3f),
            Shadows = false,
            AntiAliasing = AntiAliasing3D.None,
            BloomIntensity = .23f,
            BloomThreshold = .85f
        }
    };

    public void AttachGraphics(NativeGameGraphics graphics)
    {
        // Generate the procedural texture before the host's frame clock starts.
        scene.Prepare();
        if (Large)
        {
            // Prime the movement and captain code on a disposable formation.
            // The roster shown behind the title is still at step zero.
            if (CommandMode) CreateBattle().Step();
            else if (Crossing) Battle.Crossing().Step();
            else new Battle().Step();
        }
    }

    public void Start(GameContext services)
    {
        context = services;
        services.AddTone("order", 565, .075f);
        services.AddTone("start", 350, .16f);
        if (Large)
        {
            deployment = CreateBattle();
            battle = deployment;
            camera = DefaultCamera();
        }
    }

    private TacticalCamera DefaultCamera()
    {
        var view = new TacticalCamera { Bounds = battle.Limits };
        if (battle.LargeFleet || battle.Exercise)
        {
            view.Distance = battle.LargeFleet ? 445 : 145;
            view.Pitch = battle.LargeFleet ? -1.24f : -.64f;
        }
        return view;
    }

    private Battle CreateBattle()
    {
        if (ArmedCrossing) return Battle.Crossing(large: true, armed: true);
        if (Crossing) return Battle.Crossing(Large);
        if (CommandMode) return WarFleet.Create(variant: "command");
        return Large ? WarFleet.Create() : new Battle();
    }

    public void NewGame()
    {
        battle = deployment ?? CreateBattle();
        deployment = null;
        destination = null;
        selection = new EntitySelection<int>();
        camera = DefaultCamera();
        planning = true;
        fast = false;
        substep = 0;
        phase = 0;
        hover = -1;
        drag = null;
        lastOrder = "AUTONOMOUS";
    }

    public void Update(GameUpdate update)
    {
        if (!planning && battle.Outcome == Result.Fighting)
            phase += update.Elapsed.TotalSeconds * Battle.Rate * (fast ? 2 : 1);
    }

    public void OnFrame(GameFrame frame)
    {
        if (!frame.Playing)
        {
            drag = null;
            destination = null;
        }
        phase = Math.Clamp(phase, 0, 1);
        study?.Sample(frame, battle);
        if (study != null)
        {
            if (battle.Exercise || battle.ArmedCrossing) TrackCrossing();
            else if (battle.Staff != null) TrackCommand(frame);
            else if (battle.LiveFleet) TrackBattle(frame);
        }
    }

    public void FixedUpdate(GameTick tick)
    {
        var input = tick.Input;
        if (input.WasPressed("vectors")) showOrders = !showOrders;
        if (input.WasPressed("mass") || input.WasPressed("war") || input.WasPressed("command"))
        {
            ArmedCrossing = false;
            CommandMode = input.WasPressed("command");
            Large = true;
            Crossing = input.WasPressed("mass");
            NewGame();
            return;
        }
        if (input.WasPressed("crossing"))
        {
            ArmedCrossing = false;
            CommandMode = false;
            Large = false;
            Crossing = !battle.Exercise && !battle.LiveFleet;
            NewGame();
            return;
        }
        if (input.WasPressed("restart"))
        {
            NewGame();
            return;
        }
        camera.Update(tick);
        if (input.WasPressed("center"))
        {
            var ids = selection.Snapshot();
            if (ids.Count == 0)
                camera = DefaultCamera();
            else
            {
                var mean = ids.Aggregate(Vector3.Zero, (p, id) => p + battle.Ships[id].Position) / ids.Count;
                camera.Center = new Vector2(mean.X, mean.Z);
            }
        }
        if (battle.Outcome != Result.Fighting) return;
        if (input.WasPressed("plan"))
        {
            planning = !planning;
            context?.PlaySound("start", .18f);
        }
        if (input.WasPressed("speed")) fast = !fast;
        SelectionInput(input);
        if (input.WasPressed("hold")) Issue(new Order(OrderKind.Hold));
        if (input.WasPressed("auto")) Issue(new Order(OrderKind.Auto));
        if (planning) return;

        substep += fast ? 2 : 1;
        if (substep >= 2)
        {
            substep -= 2;
            battle.Step();
            phase -= 1;
            selection.Prune(battle.Friendly);
        }
    }

    private void Issue(Order order)
    {
        if (battle.Command(selection.Snapshot(), order))
        {
            lastOrder = order.Kind.ToString().ToUpperInvariant();
            context?.PlaySound("order", .14f);
        }
        else
            lastOrder = "SELECT SHIPS";
    }

    private void SelectionInput(GameInputState input)
    {
        var change = input.IsDown("add") ? SelectionChange.Add : SelectionChange.Replace;
        if (input.WasPressed("all"))
            selection.Apply(Enumerable.Range(0, battle.Ships.Length), SelectionChange.Replace, battle.Friendly);
        for (int i = 0; i < Groups.Length; i++)
        {
            if (!input.WasPressed(Groups[i])) continue;
            if (input.IsDown("store")) selection.StoreGroup(i + 1);
            else selection.RecallGroup(i + 1, change, battle.Friendly);
        }

        var pointer = input.Pointer;
        hover = -1;
        if (!pointer.Present) return;
        cursor = pointer.Position / pointer.Surface;
        float closest = float.MaxValue;
        foreach (var ship in battle.Ships)
        {
            if (!ship.Alive || !camera.Project(ship.DisplayPosition(Lag), pointer.Surface, out var pixel)) continue;
            float gap = Vector2.Distance(pixel, pointer.Position);
            float radius = Math.Max(12, 4.5f * ship.Scale * pointer.Surface.Y / camera.Distance);
            if (gap <= radius && gap < closest)
            {
                hover = ship.Id;
                closest = gap;
            }
        }
        if (input.WasPressed("select")) drag = cursor;
        if (input.WasReleased("select") && drag is { } start)
        {
            if (((cursor - start) * pointer.Surface).Length() < 5)
                selection.Apply([hover], change, battle.Friendly);
            else
            {
                var min = Vector2.Min(cursor, start);
                var max = Vector2.Max(cursor, start);
                var enclosed = new List<int>();
                foreach (var ship in battle.Ships)
                {
                    if (!camera.Project(ship.DisplayPosition(Lag), pointer.Surface, out var pixel)) continue;
                    var point = pixel / pointer.Surface;
                    if (point.X >= min.X && point.X <= max.X && point.Y >= min.Y && point.Y <= max.Y)
                        enclosed.Add(ship.Id);
                }
                selection.Apply(enclosed, change, battle.Friendly);
            }
            drag = null;
        }
        if (input.WasPressed("order"))
        {
            if (input.IsDown("height") && camera.Pick(pointer.Position, pointer.Surface, out var anchor))
            {
                destination = TacticalCamera.World(anchor);
                anchorY = cursor.Y;
            }
            else if (battle.Hostile(hover))
                Issue(new Order(OrderKind.Focus, Target: hover));
            else if (camera.Pick(pointer.Position, pointer.Surface, out var point))
                Issue(new Order(OrderKind.Move, TacticalCamera.World(point)));
        }
        if (destination is { } marker)
        {
            marker.Y = Math.Clamp((anchorY - cursor.Y) * camera.Distance, -battle.Limits.Y, battle.Limits.Y);
            destination = marker;
            if (input.WasReleased("order"))
            {
                Issue(new Order(OrderKind.Move, marker));
                destination = null;
            }
        }
    }

    public (double X, double Y)? ActionPoint(string action, GameViewRequest surface)
    {
        if (!action.StartsWith("ship.", StringComparison.Ordinal) || !int.TryParse(action.AsSpan(5), out int id) ||
            (uint)id >= battle.Ships.Length || !battle.Ships[id].Alive)
            return null;
        Vector2 size = new(surface.Width, surface.Height);
        if (!camera.Project(battle.Ships[id].DisplayPosition(Lag), size, out var pixel)) return null;
        return (pixel.X / size.X, pixel.Y / size.Y);
    }

    public GameView View(GameViewRequest request) =>
        new(scene.Draw(battle, camera, selection, hover, request.Aspect, destination, Lag, showOrders),
            camera.Matrix(request.Aspect), camera.Eye);

    public void Observe(GameFacts facts)
    {
        facts.Set("crossing", battle.Exercise);
        facts.Set("command", battle.Staff != null);
        facts.Set("vectors", showOrders);
        if (battle.Tick > 0 && battle.Staff is { Blue: { } blue, Red: { } red })
        {
            facts.Set("bluePlan", blue.Plan.ToString());
            facts.Set("redPlan", red.Plan.ToString());
        }
        facts.Set("war", battle.LiveFleet);
        facts.Set("volleys", battle.Volleys);
        facts.Set("peakHeight", battle.PeakAltitude);
        if (battle.Tick > 0) facts.Set("clearance", battle.MinimumClearance);
        facts.Set("altitude", battle.Ships[0].Position.Y);
        facts.Set("goalHeight", battle.Ships[0].Order.Point.Y);
        facts.Set("selected", selection.Snapshot().Count);
        facts.Set("order", lastOrder);
        facts.Set("battle", battle.Outcome.ToString());
        facts.Set("planning", planning);
        facts.Set("step", battle.Tick);
        facts.Set("dominion", battle.Dominion);
        facts.Set("collective", battle.Collective);
        facts.Set("moving", battle.Ships.Count(s => s.Alive && s.Order.Kind == OrderKind.Move));
        facts.Set("focused", battle.Ships.Count(s => s.Alive && s.Order.Kind == OrderKind.Focus));
        facts.Set("holding", battle.Ships.Count(s => s.Alive && s.Order.Kind == OrderKind.Hold));
    }

    public void Dispose() { }
}
