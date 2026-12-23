using System.Diagnostics;
using Aurelian.Games;

internal static partial class ForestClearing
{
    private sealed partial class ForestDrive
    {
        // Apply the same digital input and handoff used by the live event loop.
        // No pose edits, scripted impulses or network substitutions in the contact test.
        private void CheckRaceTick(bool contactCheck)
        {
            var race = duel!;
            if (race.Studying)
            {
                race.StudyStep();
                return;
            }
            int tick = race.Ticks;
            // Get across the loose start before the two lines converge at the first bend.
            bool dirt = stage!.Kind(0) == SurfaceKind.Dirt;
            int takeover = dirt ? 210 : 300;
            int release = dirt ? 318 : 382;
            bool steer = contactCheck && tick >= takeover && tick < release;
            if (contactCheck && tick == release) race.SetHuman(false);
            var keys = RallyInput.Keys(false, steer, steer, false, false, false);
            race.Advance(keys);
        }

        public void CheckDuel(string output, bool contactCheck)
        {
            var race = duel!;
            race.Start();
            var timeout = Stopwatch.StartNew();
            for (int i = 0; i < 60000 && !race.Complete; i++)
            {
                CheckRaceTick(contactCheck);
                // Give the other process time to read observations between decisions.
                if (i % 5 == 0) Thread.Sleep(1);
                if (race.Waiting && timeout.Elapsed.TotalSeconds > 10)
                    throw new TimeoutException("Race start timed out.");
            }
            for (int i = 0; i < 120 && race.Complete && !race.Confirmed; i++)
            {
                race.Advance(default);
                Thread.Sleep(2);
            }
            race.Report(output, contactCheck);
            if (!race.Complete || !race.Confirmed) throw new InvalidDataException("Race did not finish.");
        }

        private void CaptureDuel(string output, bool sequence, bool contactCheck, Func<float, bool, byte[]?> draw,
            NativeGameGraphics graphics)
        {
            Directory.CreateDirectory(output);
            var race = duel!;
            if (race.Studying) LinkPrediction(race);
            for (int i = 0; i < 12; i++) draw(1f / 30, false);
            using var video = sequence ? File.Create(Path.Combine(output, "race.rgba")) : null;
            using var wave = sequence && audio != null ? new RallyRecording(Path.Combine(output, "race.wav")) : null;
            for (int frame = 1; frame <= 390; frame++)
            {
                for (int i = 0; i < 4; i++) CheckRaceTick(contactCheck);
                string? photo = frame switch
                {
                    24 => "grid",
                    145 => "race",
                    181 => "challenge",
                    270 => "pursuit",
                    390 => "exit",
                    _ => null
                };
                var pixels = draw(1f / 30, sequence || photo != null);
                if (photo != null)
                    NativeGameGraphics.WritePng(Path.Combine(output, photo + ".png"),
                        graphics.Width, graphics.Height, pixels!);
                if (video != null)
                {
                    video.Write(pixels!);
                    wave?.Append(frame * 4, audio!.VideoFrame);
                }
            }
            if (race.Studying) race.SaveStudy(output);
            else race.Report(output, contactCheck);
        }
    }
}
