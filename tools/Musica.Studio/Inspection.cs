using Aurelian.Musica;
using Machina.Core.Styling;

namespace Musica.Studio;

internal sealed partial class DeskView
{
    private string Source(PerformedNote n)
    {
        if (n.Origin is { } origin)
        {
            var part = Score.Parts.Single(p => p.Name == n.Part);
            return part.Phrases!.Value[origin.Placement].Phrase.Theme;
        }
        if (n.Harmony != null)
        {
            var part = Score.Parts.Single(p => p.Name == n.Part);
            var settings = part.Accompaniment!;
            var change = settings.Overrides.FirstOrDefault(o =>
                n.Position.Bar >= o.Section.FirstBar && n.Position.Bar < o.Section.FirstBar + o.Section.Bars);
            return (change?.Pattern ?? settings.Pattern).Name;
        }
        return Take.Decisions.Any(d => d.Voice == n.Part && d.Cue.At == n.Position) ? "Dominatus" : "Written attack";
    }

    private void Inspector()
    {
        var n = desk.Selected;
        var part = Score.Parts.Single(p => p.Name == n.Part);
        var expression = n.Expression!;
        Box(1126, 148, 298, 556, Panel, 8);
        Text($"NOTE    /    {n.Id:000}", 1146, 162, 200, Grey, TextSize.Xs);
        Text($"{PitchName(n.Pitch.Midi)}     {n.Part}", 1146, 189, 262, White, TextSize.H1, height: 32);
        Text($"Bar {n.Position.Bar:00}    +{n.Position.Offset} beats    •    MIDI {n.Pitch.Midi}", 1146, 227, 259, Grey);
        void Label(string title, int y)
        {
            Box(1146, y - 8, 256, 1, Line);
            Text(title, 1146, y, 256, Mint, TextSize.Xs);
        }
        void Row(string field, string value, int y)
        {
            Text(field, 1146, y, 83, Grey, TextSize.Sm);
            Text(value, 1228, y, 174, White, TextSize.Sm, TextAlignX.Right);
        }
        Label("ORIGIN", 268);
        Row("Source", Source(n), 295);
        if (n.Origin is { } origin)
        {
            var phrase = part.Phrases!.Value[origin.Placement].Phrase;
            Row("Variation", phrase.Variation ?? "Original", 320);
            Row("Location", $"Step {origin.Step + 1}   /   pass {origin.Repetition + 1}", 345);
        }
        else if (n.Harmony is { } harmony)
        {
            var slot = Score.Harmony!.Value[harmony.Slot];
            Row("Chord", $"{Chord(slot)}   /   change {harmony.Slot + 1}", 320);
            Row("Pattern", $"Hit {harmony.Hit + 1}   /   voice {harmony.Voice + 1}", 345);
        }
        else
        {
            Row("Position", $"{Take.Written(n):0.###} beats", 320);
            Row("Tone", n.Tone.ToString(), 345);
        }
        Label("WRITTEN    →    PERFORMED", 387);
        double delta = (n.Start.ToBeats() - Take.Written(n)) * 1000 / Take.BeatsPerSecond;
        Row("Onset", $"{delta:+0.0;-0.0;0} ms", 414);
        Row("Gate", $"{expression.WrittenGate.ToBeats():0.##}   →   {n.Gate.ToBeats():0.###} beats", 439);
        Row("Velocity", $"{expression.WrittenVelocity:P0}   →   {n.Velocity:P0}", 464);
        Row("Pan", $"{n.Pan:+0%;-0%;0}", 489);
        Label("INSTRUMENT", 531);
        var voice = n.Instrument!;
        Row("Bank", $"{voice.Bank}   /   {voice.Patch}", 558);
        Row("Root", $"{PitchName(voice.Region.Root)}   /   take {voice.Variation + 1}", 583);
        Row("Envelope", $"{voice.AttackMs} ms   /   {voice.ReleaseMs} ms", 608);
        Text(voice.Region.Name, 1146, 639, 257, Gold, TextSize.Sm);
        Text($"Gain  ×{voice.Gain:0.00}     •     {voice.Region.Frames:N0} frames", 1146, 664, 257, Grey, TextSize.Sm);
    }

    private void Details()
    {
        Box(16, 719, 1408, 138, Panel, 7);
        string[] tabs = ["Score MIR", "Performance", "Events", "Diagnostics", "Agents"];
        var sheet = Take.Tracks[^1].Recording;
        if (sheet != null)
        {
            tabs = [.. tabs, "Recording"];
        }
        for (int i = 0; i < tabs.Length; i++)
        {
            Key(tabs[i], new(Act.Inspect, i), 30 + i * 132, 730, 124, desk.Tab == i, Mint, 28, Panel);
        }
        Text($"{Take.Music.Performance.Length} notes      /      {Take.Music.Events.Length} events      /      {Score.Bars} bars",
            910, 733, 490, Grey, TextSize.Sm, TextAlignX.Right);
        var n = desk.Selected;
        void Column(int index, string title, string value, string detail)
        {
            int x = 36 + 347 * index;
            Text(title, x, 767, 326, Grey, TextSize.Xs);
            Text(value, x, 791, 326, White, TextSize.Lg);
            Text(detail, x, 818, 326, Grey, TextSize.Sm);
        }
        switch (desk.Tab)
        {
            case 0:
                var slot = Score.Harmony!.Value.Last(h => h.Start.ToBeats() <= Take.Written(n));
                var section = Score.Sections!.Value.Last(s => s.FirstBar <= n.Position.Bar);
                Column(0, "SECTION", section.Name, $"Bars {section.FirstBar}–{section.FirstBar + section.Bars - 1}");
                Column(1, "HARMONY", $"{Chord(slot)}    /    degree {slot.Symbol.Degree}",
                    string.Join("     ", slot.PitchClasses.Select(p => Names[p])));
                Column(2, "PART", n.Part, $"{Take.Music.Performance.Count(p => p.Part == n.Part)} attacks");
                string detail = $"Written at beat {Take.Written(n):0.###}";
                if (n.Origin is { } origin)
                {
                    var part = Score.Parts.Single(p => p.Name == n.Part);
                    var phrase = part.Phrases!.Value[origin.Placement].Phrase;
                    string order = phrase.Retrograde ? "reverse" : "forward";
                    detail = $"Stretch ×{phrase.Stretch}    /    {phrase.DiatonicSteps:+0;-0;0} steps    /    {order}";
                }
                Column(3, "SOURCE", Source(n), detail);
                break;
            case 1:
                var plan = Take.Music.Plan!;
                var feel = plan.Players.FirstOrDefault(p => p.Part == n.Part)?.Feel ?? new Feel();
                Column(0, "CONDUCTOR", $"{plan.Ensemble.Length} gestures", $"Seed {plan.Seed}    /    gain ×{plan.Gain}");
                Column(1, "PLAYER", $"{feel.TimingMs} ms spread", $"Delay {feel.DelayMs} ms    /    swing {feel.Swing:P0}");
                Column(2, "ARTICULATION", $"Gate ×{feel.Gate}", $"Accent {feel.Accent:P0}    /    dynamics {feel.Dynamics:P0}");
                Column(3, "PERFORMED START", $"{n.Start.ToBeats():0.000} beats", $"Frame {Take.Frame(n.Start.ToBeats()):N0}");
                break;
            case 2:
                var events = Take.Music.Events;
                int index = Array.FindIndex(events.ToArray(), e => e.NoteId == n.Id);
                int first = Math.Clamp(index - 1, 0, events.Length - 4);
                for (int i = 0; i < 4; i++)
                {
                    var e = events[first + i];
                    var note = Take.Music.Performance[e.NoteId];
                    Column(i, $"EVENT {first + i}    /    NOTE {e.NoteId}", $"{e.Action}    {PitchName(note.Pitch.Midi)}    {note.Part}",
                        $"Beat {e.Time.ToBeats():0.000}    /    {e.Time.ToBeats() / Take.BeatsPerSecond:0.000} s");
                }
                break;
            case 3:
                var notes = Take.Music.Performance;
                int tails = notes.Count(p => p.Start + p.Gate > Take.Music.Length);
                Column(0, "COMPILER", "Compiled", $"{Score.Parts.Length} parts    /    {Score.Harmony!.Value.Length} changes");
                Column(1, "INSTRUMENTS", $"{notes.Count(p => p.Instrument != null)} bound", $"{notes.Count(p => p.Instrument == null)} synth fallback");
                Column(2, "LOOP BOUNDARY", $"{tails} crossing gates", "MIDI releases at the boundary");
                Column(3, "STEREO", "48 kHz", $"{Take.Frames:N0} frames per part");
                break;
            case 5 when sheet != null:
                Column(0, "SESSION", sheet.Credit, $"{sheet.Key}    /    {sheet.Meter}    /    {sheet.Bpm} BPM");
                Column(1, "SOURCE", sheet.Asset, $"48 kHz    /    {sheet.ContentHash[..16]}");
                for (int i = 0; i < sheet.Edits.Length; i++)
                {
                    var cut = sheet.Edits[i].Region;
                    int x = 730 + i % 2 * 347;
                    int y = 767 + i / 2 * 40;
                    Text($"BARS {cut.Bar}–{cut.Bar + cut.Bars - 1}    /    ×{cut.Gain:0.##}", x, y, 326, Gold, TextSize.Xs);
                    Text($"From {cut.SourceFrame / (double)sheet.SampleRate:0.000} s    /    fades {cut.FadeInMs}, {cut.FadeOutMs} ms",
                        x, y + 17, 326, White, TextSize.Sm);
                }
                break;
            case 4:
                var decision = Take.Decisions.FirstOrDefault(d => d.Voice == n.Part && d.Cue.At == n.Position);
                if (decision == null)
                {
                    Text("Select a cello note in Spring II or a Reed or Rook note in Rooks to inspect Dominatus choices.", 36, 788, 1100, Grey);
                    break;
                }
                var ranked = decision.Candidates.OrderByDescending(c => c.Utility).ToArray();
                var winner = ranked.Single(c => c.Midi == decision.Midi);
                Column(0, $"CHOSEN    /    {decision.Voice}", $"{PitchName(winner.Midi)}    {winner.Utility:0.000}",
                    $"Target {PitchName(decision.Cue.Target)}   /   heard {(decision.Partner is int p ? PitchName(p) : "rest")}");
                int column = 1;
                foreach (var candidate in ranked.Where(c => c != winner).Take(3))
                {
                    Column(column++, "REJECTED", $"{PitchName(candidate.Midi)}    {candidate.Utility:0.000}",
                        $"Delta {candidate.Utility - winner.Utility:0.000}");
                }
                break;
        }
        Text(desk.Status, 24, 867, 1180, Grey, TextSize.Sm);
        Text("MACHINA     /     M8", 1210, 867, 200, Mint, TextSize.Xs, TextAlignX.Right);
    }
}
