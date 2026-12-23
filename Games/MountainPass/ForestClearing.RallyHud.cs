using System.Numerics;
using Aurelian.Games;

internal static partial class ForestClearing
{
    private sealed partial class ForestDrive
    {
        private void RallyHud(GameHud hud)
        {
            var car = duel?.PlayerCar ?? this.car;
            var command = duel?.PlayerCommand ?? this.command;
            const uint panel = 0x0B191FE3;
            const uint light = 0xFFFCEDFF;
            const uint muted = 0xBBCFCFFF;
            const uint amber = 0xFFBA43FF;
            const uint mint = 0x71E6BBFF;
            int y = hud.Height - 100;
            var kind = stage!.SurfaceAt(location, body.Pose.Position);
            string surface = kind.ToString().ToUpperInvariant();
            string gear = car.Gear < 0 ? "R" : car.Gear.ToString();
            int speed = (int)Math.Round(Math.Abs(car.Speed) * 3.6f);

            if (duel != null) RaceHud(hud, duel);
            else if (piper is not null && !finished)
            {
                int left = hud.Width - 263;
                hud.Panel(left, 24, 239, 64, panel);
                hud.Panel(left, 24, 3, 64, mint);
                string device = Driver == Pilot.PiperPad ? "PAD" : "KEYS";
                hud.Text($"PIPER   /   {device}", left + 14, 30, 190, 20, mint);
                hud.Text(piper.Intent.ToString().ToUpperInvariant(), left + 14, 54, 127, 22, light);
                hud.Text($"{piper.Observation.TargetSpeed * 3.6f:F0} km/h", left + 153, 54, 82, 22, amber);
            }

            hud.Panel(24, y, 215, 76, panel);
            hud.Panel(24, y, 3, 76, amber);
            hud.Text($"{speed}", 38, y + 8, 68, 38, light, GameHudTextSize.Large);
            hud.Text("km/h", 98, y + 20, 48, 21, muted);
            hud.Panel(187, y + 9, 38, 34, amber);
            hud.Text(gear, 199, y + 11, 24, 32, 0x0B191FFF, GameHudTextSize.Medium);
            for (int i = 0; i < 18; i++)
            {
                uint color = i >= 15 ? amber : mint;
                if (car.Rpm < 6900 * (i + 1) / 18) color = 0x5C6E70AC;
                hud.Panel(38 + 10.5 * i, y + 48, 9, 4, color);
            }
            hud.Text(surface, 38, y + 55, 96, 20, light);
            hud.Text($"{car.Rpm:F0} rpm", 152, y + 55, 86, 20, muted);
            if (pack is not null && stageTicks > 0 && !finished)
            {
                // Actual front-wheel direction and pedal demand, including the
                // return to centre after a short key press.
                hud.Panel(24, y - 29, 215, 25, panel);
                hud.Panel(38, y - 18, 106, 3, muted);
                hud.Panel(90, y - 22, 2, 11, muted);
                float angle = car.Steering / Aurelian.Physics3D.RaycastCar3D.MaxSteer;
                hud.Panel(88 + Math.Round(50 * angle), y - 22, 6, 11, amber);
                float pedal = Math.Max(command.Brake, Math.Abs(command.Throttle));
                int fill = (int)Math.Round(67 * pedal);
                hud.Panel(158, y - 20, 67, 7, 0x5C6E70AC);
                if (fill > 0) hud.Panel(158, y - 20, fill, 7, command.Brake > 0 ? amber : mint);
                if (command.Handbrake) hud.Panel(158, y - 20, 67, 7, amber);

                float pace = RallySpeed(stage);
                if (car.Speed > pace + 1.5f)
                {
                    hud.Panel(24, y - 64, 215, 30, panel);
                    hud.Text("BRAKE", 38, y - 59, 90, 22, amber);
                    hud.Text($"{pace * 3.6f:F0} km/h", 154, y - 59, 78, 22, light);
                }
            }

            int x = hud.Width - 263;
            hud.Panel(x, y, 239, 76, panel);
            hud.Panel(x, y, 3, 76, mint);
            string number = $"SS {pack?.Number ?? 1:00}";
            hud.Text(finished ? "FINISH" : number, x + 14, y + 9, 72, 22, amber);
            var time = TimeSpan.FromSeconds(stageTicks * Dt);
            hud.Text($"{time:mm\\:ss\\.ff}", x + 114, y + 5, 118, 30, light, GameHudTextSize.Medium);
            hud.Panel(x + 14, y + 35, 210, 4, 0x5C6E70AC);
            // Analytic shape bindings include the exact width. Use the 210 visible
            // pixel steps so the progress bar cannot fill the descriptor cache.
            int progressWidth = (int)MathF.Round(210 * location.Station / road.Length);
            if (progressWidth > 0) hud.Panel(x + 14, y + 35, progressWidth, 4, mint);
            hud.Text($"{location.Station / 1000:F2} / {road.Length / 1000:F2} km", x + 14, y + 47, 136, 21, light);
            hud.Text($"{location.Center.Y:F0} m", x + 174, y + 47, 60, 21, muted);

            var next = stage.Next(location.Station);
            if (pack is not null && (duel == null || stageTicks > 0 && !finished)) StageCard(hud, pack);
            if (next is { } change && change.Station - location.Station <= 120)
            {
                hud.Panel(x, y - 36, 239, 31, panel);
                hud.Text($"Next   {change.Kind.ToString().ToUpperInvariant()}", x + 14, y - 31, 144, 24, amber);
                hud.Text($"{change.Station - location.Station:F0} m", x + 174, y - 31, 64, 24, light);
            }
        }

        private void RaceHud(GameHud hud, Duel race)
        {
            const uint ink = 0x0B191FED;
            const uint paper = 0xFFF6DEFF;
            const uint mint = 0x71E6BBFF;
            const uint orange = 0xFF884EFF;
            int x = hud.Width - 332;
            hud.Panel(x, 24, 308, 116, ink);
            hud.Panel(x, 24, 308, 3, mint);
            hud.Text(pack!.Name.ToUpperInvariant(), x + 16, 36, 193, 20, paper);
            hud.Text(race.Ahead ? "1 / 2" : "2 / 2", x + 238, 33, 62, 25, mint, GameHudTextSize.Medium);
            void Row(int y, bool rival)
            {
                uint color = rival ? orange : mint;
                string label = rival ? "07   PIPER   /   REMOTE" : "03   PIPER   /   LOCAL";
                if (!rival && race.Human) label = "03    YOU";
                if (!rival && race.Predicting) label = $"03   YOU   /   {race.RoundTripMs} ms";
                int time = rival ? race.RivalFinish : race.LocalFinish;
                string gap = "";
                if (time > 0) gap = TimeSpan.FromSeconds(time * Dt).ToString(@"mm\:ss\.ff");
                else if (rival) gap = race.Lagging ? "WAIT" : $"{-race.Gap:+0.0;-0.0;0.0} m";
                hud.Panel(x + 16, y + 2, 3, 17, color);
                hud.Text(label, x + 29, y, 187, 22, color);
                hud.Text(gap, x + 219, y, 86, 22, paper);
            }
            Row(68, !race.Ahead);
            Row(99, race.Ahead);
            if (race.Waiting || race.Countdown > 0 || race.Ticks < 100)
            {
                int center = hud.Width / 2;
                string count = race.Waiting ? "LINK" : "GO";
                if (!race.Waiting && race.Countdown > 0) count = ((race.Countdown + 119) / 120).ToString();
                hud.Panel(center - 58, 67, 116, 64, ink);
                hud.Panel(center - 58, 128, 116, 3, mint);
                hud.Text(count, center - count.Length * 11, 78, 103, 44, paper, GameHudTextSize.Large);
            }
            if (race.Contact)
            {
                hud.Panel(x, 147, 308, 34, ink);
                hud.Text("CONTACT    /    03 + 07", x + 16, 154, 260, 21, orange);
            }
            if (finished || race.Ticks < 1080)
            {
                string hint = race.Human ? "P    Give control to Piper" : "WASD    Take over car 03";
                if (finished) hint = race.Ahead ? "1st    /    HOME    Restart" : "2nd    /    HOME    Restart";
                hud.Panel(hud.Width / 2 - 158, hud.Height - 73, 316, 42, ink);
                hud.Text(hint, hud.Width / 2 - 137, hud.Height - 63, 290, 24, paper);
            }
        }

        private void StageCard(GameHud hud, RoutePack route)
        {
            const uint ink = 0x0B191FEA;
            const uint paper = 0xFFF6DEFF;
            const uint mint = 0x71E6BBFF;
            const uint amber = 0xFFBA43FF;
            if (!finished && stageTicks > 0)
            {
                // Read the bend directly from the upcoming road, including on custom routes.
                float station = location.Station + Math.Clamp(car.Speed * 1.6f, 12, 42);
                var a = road.At(station - 12).Forward;
                var b = road.At(station + 22).Forward;
                float angle = MathF.Atan2(Vector3.Cross(a, b).Y, a.X * b.X + a.Z * b.Z);
                if (MathF.Abs(angle) < .29f) return;
                string direction = angle < 0 ? "RIGHT" : "LEFT";
                string bend = MathF.Abs(angle) > .55f ? "TIGHT " + direction : direction;
                hud.Panel(24, 24, 174, 52, ink);
                hud.Panel(24, 24, 4, 52, amber);
                hud.Text("BEND AHEAD", 40, 29, 148, 16, amber);
                hud.Text(bend, 40, 44, 150, 29, paper, GameHudTextSize.Medium);
                return;
            }

            int rows = finished ? Math.Min(splits.Count, 4) : 0;
            int height = 160 + 21 * rows;
            if (!finished) height += 23;
            hud.Panel(24, 24, 360, height, ink);
            hud.Panel(24, 24, 4, height, finished ? mint : amber);
            string tag = finished ? "STAGE COMPLETE" : "MOUNTAIN PASS";
            hud.Text($"{tag}    /    SS {route.Number:00}", 44, 38, 320, 22, finished ? mint : amber);
            hud.Text(route.Name, 44, 60, 326, 39, paper, GameHudTextSize.Large);
            string status = $"{road.Length / 1000:F2} km    /    {stage!.Kind(0).ToString().ToUpperInvariant()} START";
            if (finished)
            {
                status = $"TIME    {TimeSpan.FromSeconds(stageTicks * Dt):mm\\:ss\\.fff}";
                for (int i = 0; i < rows; i++)
                {
                    var split = TimeSpan.FromSeconds(splits[i]);
                    hud.Text($"{i + 1} km    {split:mm\\:ss\\.fff}", 44, 126 + 21 * i, 310, 20, paper);
                }
            }
            hud.Text(status, 44, 102, 320, 22, mint);
            if (!finished)
                hud.Text("WASD  Drive     SPACE  Brake     R  Recover", 44, 125, 320, 22, paper);
            hud.Panel(44, height - 8, 318, 1, 0xFFFFFF42);
            string prompt = finished ? "HOME  Restart" : "P  Piper    TAB  Auto";
            if (route.Next is not null) prompt += "     N  Next stage";
            hud.Text(prompt, 44, height + 1, 326, 20, paper);
        }
    }
}
