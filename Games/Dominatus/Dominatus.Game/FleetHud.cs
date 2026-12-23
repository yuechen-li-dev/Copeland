using System.Numerics;
using Aurelian.Games;

namespace Dominatus.Game;

internal sealed partial class FleetGame
{
    private const uint Ice = 0x70DEFFFF;
    private const uint Flame = 0xFF9065FF;
    private const uint White = 0xE6F2FFFF;
    private const uint Green = 0x7BF6C6FF;
    private const uint Muted = 0x98B0CAFF;
    private const uint Ink = 0x061021ED;

    private void DrawStaff(Admiral fleet, int x, int y, uint color, GameHud hud)
    {
        string heading = battle.Tick == 0 ? "STANDBY" : fleet.Plan.ToString().ToUpperInvariant();
        string detail = "AWAITING DEPLOYMENT";
        if (battle.Tick > 0)
        {
            var tasks = fleet.Groups.Where(g => g.Fast && g.Count > 0)
                .GroupBy(g => g.Task)
                .Select(group => $"{group.Count()} {group.Key.ToString().ToUpperInvariant()}");
            detail = string.Join("   ", tasks);
            if (detail.Length == 0) detail = "WINGS LOST OR DETACHED";
            if (fleet.Plan == FleetPlan.Concentrate)
            {
                int sector = fleet.Flank < 0 ? 1 : 5;
                int wings = fleet.Groups.Count(g => g.Fast && g.Count > 0);
                detail = $"FLANK {sector}   {fleet.Ready} / {wings} WINGS READY";
            }
            if (fleet.Reserve != null)
            {
                detail = $"WING {fleet.Reserve.Sector + 3}   RELIEVE LINE {fleet.Distress!.Sector + 3}";
                color = Green;
            }
        }
        hud.Text(heading, x, y + 6, 225, 22, color, GameHudTextSize.Medium);
        hud.Text(detail, x, y + 32, 230, 19, White);
    }

    public void BuildHud(GameHud hud)
    {
        int mid = hud.Width / 2;
        int bottom = hud.Height - 74;
        int seconds = battle.Tick / Battle.Rate;
        bool finished = battle.Outcome != Result.Fighting;
        string mode = fast ? "2X" : "1X";
        if (planning) mode = "PAUSED";
        if (finished) mode = "FINAL";

        hud.Panel(mid - 268, 14, 536, 50, Ink);
        hud.Text($"DOMINION  {battle.Dominion:00}", mid - 252, 23, 150, 22, Ice, GameHudTextSize.Medium);
        hud.Text($"COLLECTIVE  {battle.Collective:00}", mid + 110, 23, 156, 22, Flame, GameHudTextSize.Medium);
        hud.Text(battle.Exercise ? "FLEET TRANSIT" : "VESPER STRAIT", mid - 53, 19, 130, 18, White);
        hud.Text($"{seconds / 60:00}:{seconds % 60:00}  {mode}", mid - 53, 39, 130, 18, Muted);
        int left = battle.Exercise ? 40 : 22;
        int right = battle.Exercise ? 40 : 28;
        if (battle.LargeFleet) left = right = 500;
        DrawStrength(mid - 251, battle.Dominion, left, Ice);
        DrawStrength(mid + 111, battle.Collective, right, Flame);

        void DrawStrength(int x, int alive, int initial, uint color)
        {
            int segments = Math.Min(initial, 40);
            int pitch = 140 / segments;
            for (int i = 0; i < segments; i++)
                hud.Panel(x + i * pitch, 49, pitch - 1, 4, i * initial < alive * segments ? color : 0x23364AFF);
        }

        if (!finished && battle.Staff is { Blue: { } blue, Red: { } red })
        {
            int y = study == null ? 68 : bottom;
            hud.Panel(mid - 298, y, 596, 58, Ink);
            DrawStaff(blue, mid - 283, y, Ice, hud);
            DrawStaff(red, mid + 62, y, Flame, hud);
            hud.Text("SHOTS", mid - 23, y + 9, 66, 18, Muted);
            hud.Text($"{battle.Volleys:0000}", mid - 23, y + 31, 66, 20, White, GameHudTextSize.Medium);
            if (study != null) return;
        }

        if (battle.LiveFleet && study != null && !finished)
        {
            int engaged = battle.Ships.Count(s => s.Alive && s.Action == Maneuver.Engage);
            int fallingBack = battle.Ships.Count(s => s.Alive && s.Action == Maneuver.Withdraw);
            hud.Panel(mid - 222, bottom + 16, 444, 40, Ink);
            hud.Text($"ENGAGED   {engaged}", mid - 204, bottom + 28, 140, 18, Ice);
            hud.Text($"WITHDRAWING   {fallingBack}", mid - 68, bottom + 28, 168, 18, Flame);
            hud.Text($"SHOTS   {battle.Volleys}", mid + 100, bottom + 28, 120, 18, White);
            return;
        }

        if (battle.Exercise && study != null)
        {
            int holding = battle.Ships.Count(s => s.Order.Kind == OrderKind.Hold);
            float high = battle.Ships.Max(s => s.Position.Y);
            float low = battle.Ships.Min(s => s.Position.Y);
            hud.Panel(mid - 222, bottom + 16, 468, 40, Ink);
            hud.Text($"ALT   {low:+0.0;-0.0;0.0}  /  {high:+0.0;-0.0;0.0}", mid - 203, bottom + 28, 164, 18, Ice);
            if (battle.Tick > 0)
                hud.Text($"MIN GAP   {battle.MinimumClearance:0.00}", mid - 38, bottom + 28, 130, 18, White);
            hud.Text($"ARRIVED   {holding:00}", mid + 100, bottom + 28, 144, 18, Green);
            return;
        }

        if (drag is { } start)
        {
            var low = Vector2.Min(start, cursor);
            var high = Vector2.Max(start, cursor);
            float x = low.X * hud.Width;
            float y = low.Y * hud.Height;
            float w = (high.X - low.X) * hud.Width;
            float h = (high.Y - low.Y) * hud.Height;
            if (w > 1 && h > 1)
            {
                hud.Panel(x, y, w, h, 0x58DBFF24);
                hud.Panel(x, y, w, 1, Ice);
                hud.Panel(x, y + h, w, 1, Ice);
                hud.Panel(x, y, 1, h, Ice);
                hud.Panel(x + w, y, 1, h, Ice);
            }
        }

        if (finished)
        {
            string result = battle.Outcome.ToString().ToUpperInvariant();
            hud.Panel(mid - 180, hud.Height / 2 - 60, 360, 120, Ink);
            hud.Panel(mid - 180, hud.Height / 2 - 60, 360, 3, White);
            hud.Text(result, mid - 150, hud.Height / 2 - 38, 310, 48, White, GameHudTextSize.Large);
            hud.Text("R   REDEPLOY      ESC   MENU", mid - 150, hud.Height / 2 + 19, 320, 22, Ice);
            return;
        }
        var ids = selection.Snapshot();
        string label = ids.Count == 0 ? "FLEET COMMAND" : $"{ids.Count:00} SELECTED";
        string detail = lastOrder;
        int inspect = hover;
        if (inspect < 0 && ids.Count == 1) inspect = ids[0];
        if (inspect >= 0 && battle.Ships[inspect].Alive)
        {
            var ship = battle.Ships[inspect];
            label = ship.Spec.Class.ToString().ToUpperInvariant();
            detail = $"{ship.Order.Kind.ToString().ToUpperInvariant()}   HP {ship.Hull:0} SH {ship.Shield:0} Y {ship.Position.Y:0}";
        }
        if (destination is { } marker) detail = $"SET ALTITUDE   {marker.Y:+0.0;-0.0;0.0}";
        hud.Panel(16, bottom, 226, 58, Ink);
        hud.Panel(16, bottom, 3, 58, battle.Hostile(inspect) ? Flame : Ice);
        hud.Text(label, 30, bottom + 7, 207, 21, White, GameHudTextSize.Medium);
        hud.Text(detail, 30, bottom + 32, 207, 19, Muted);

        hud.Panel(250, bottom, hud.Width - 502, 58, Ink);
        hud.Text("DRAG select   RMB order   ALT + RMB drag height   F fleet   H hold", 262, bottom + 8, hud.Width - 521, 21, White);
        hud.Text("WASD pan   Q E orbit   I K tilt   WHEEL zoom   V drill   B transit   N battle   J command   L orders", 262, bottom + 31, hud.Width - 521, 21, Muted);
        hud.Panel(hud.Width - 244, bottom, 228, 58, Ink);
        string prompt = battle.Tick == 0 ? "DEPLOY" : "RESUME";
        if (!planning) prompt = "PAUSE";
        hud.Text($"SPACE   {prompt}", hud.Width - 229, bottom + 7, 213, 24, Green, GameHudTextSize.Medium);
        hud.Text(battle.Exercise ? "Weapons safe" : "Destroy the Collective", hud.Width - 229, bottom + 32, 213, 19, White);
    }
}
