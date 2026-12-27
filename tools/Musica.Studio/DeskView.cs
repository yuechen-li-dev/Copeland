using Aurelian.Musica;
using Machina.Core.Actions;
using Machina.Core.Authoring;
using Machina.Core.Nodes;
using Machina.Core.Semantics;
using Machina.Core.Styling;
using Machina.Pipeline;

namespace Musica.Studio;

internal sealed partial class DeskView(Desk desk)
{
    public const int Width = 1440;
    public const int Height = 900;
    public const int RollX = 250;
    public const int RollWidth = 862;
    private const int Top = 224;
    private const int Bottom = 626;
    private const uint Ink = 0x10151e;
    private const uint Panel = 0x181f2b;
    private const uint Line = 0x2c3646;
    private const uint Button = 0x273142;
    private const uint White = 0xecf1fa;
    private const uint Grey = 0xa1b2c9;
    private const uint Mint = 0x77e3bd;
    private const uint Gold = 0xfad18b;
    private static readonly uint[] Palette = [Mint, 0x82baff, Gold, 0xef99b1, 0xb3a0ff, 0x75d8e8, 0xffac83];
    private readonly List<UiNode> nodes = [];
    private Session Take => desk.Session;
    private ScoreMir Score => desk.Score;
    private double BarWidth => (double)RollWidth / desk.Bars;
    private double Left => desk.LeftBar * Take.BeatsPerBar;
    private double X(double beat) => RollX + (beat - Left) * BarWidth / Take.BeatsPerBar;
    private static ColorToken Color(uint rgb) => new(rgb << 8 | 255);

    public MachinaPreparedPresentation Build()
    {
        Header();
        Roll();
        Inspector();
        Details();
        var tree = UI.Surface("desk", Width, Height, Color(Ink), children: nodes);
        return new MachinaPresentationPipeline().Prepare(tree, Width, Height);
    }

    private void Box(double x, double y, double w, double h, uint fill, double radius = 0,
        Command? command = null, string label = "")
    {
        UiStyle? style = radius > 0 ? new(Shape: UiShapeKind.RoundedRect, CornerRadius: radius) : null;
        var box = UI.Rect(width: w, height: h, color: Color(fill), style: style);
        if (command is { } action)
        {
            box = box with
            {
                Id = action.Id.ToNodeId(),
                Semantics = new UiSemantics(UiRole.Button, label, Focusable: true),
                DeclaredAction = UiAction.Typed(action.Id, action)
            };
        }
        nodes.Add(UI.At(box, x: x, y: y, width: w, height: h));
    }

    private void Text(string label, double x, double y, double width, uint color = White,
        TextSize size = TextSize.Md, TextAlignX align = TextAlignX.Left, double height = 22)
    {
        var style = new TextStyle(Color(color), size, align, TextAlignY.Center);
        var text = new TextNode(label, style) { FillAvailableSpace = true };
        nodes.Add(UI.At(text, x: x, y: y, width: width, height: height));
    }

    private void Key(string label, Command command, double x, double y, double w,
        bool on = false, uint accent = Mint, double h = 30, uint off = Button)
    {
        Box(x, y, w, h, on ? accent : off, 5, command, label);
        Text(label, x, y, w, on ? Ink : White, TextSize.Sm, TextAlignX.Center, h);
    }

    private void Header()
    {
        Box(0, 0, Width, 62, Panel);
        int[] bars = [13, 25, 18, 30, 17];
        for (int i = 0; i < bars.Length; i++)
        {
            Box(24 + i * 6, 31 - bars[i] / 2d, 4, bars[i], Mint, 2);
        }
        Text("Musica", 66, 18, 97, White, TextSize.H2);
        Text("Conductor’s Desk", 162, 20, 190, Grey, TextSize.Lg);
        for (int i = 0; i < Session.Titles.Length; i++)
        {
            string name = Session.Titles[i];
            Key(name, new(Act.Open, i), 411 + i * 107, 14, 100, Take.Name == name, Mint, 34, Ink);
        }
        Key(Take.Tracks[^1].Recording == null ? "Export   WAV  /  MIDI  /  MIR" : "Export   Mix  /  Score  /  Takes", new(Act.Export), 1192, 14, 224, h: 34);
        Text(Take.Name == "Rooks" ? "DOMINATUS    /    COUNTERPOINT" : "WILLOWMERE    /    " + Take.Name.ToUpperInvariant(),
            24, 75, 360, Mint, TextSize.Xs);
        Text(Score.Title, 23, 98, 370, White, TextSize.H1, height: 34);
        Key(desk.Player.Playing ? "Ⅱ   Pause" : "▶   Play", new(Act.Play), 412, 86, 94, true, Mint, 38);
        Key("■   Stop", new(Act.Stop), 514, 86, 84, h: 38);
        Key("↻   Section", new(Act.Loop), 606, 86, 112, desk.Loop, Gold, 38);
        Box(738, 80, 185, 48, Panel, 6);
        string mode = Score.Key.Mode == Mode.Major ? "major" : "minor";
        Text($"{Score.Key.Tonic} {mode}     /     {Score.Meter}     /     {Score.Bpm} BPM", 945, 94, 270, Grey);
        Key("−", new(Act.Zoom, Delta: -1), 1220, 89, 36);
        Text($"{desk.Bars} bars", 1256, 93, 80, White, TextSize.Sm, TextAlignX.Center);
        Key("+", new(Act.Zoom, Delta: 1), 1336, 89, 36);
        Box(16, 148, 1096, 76, Panel, 6);
        Text("MIXER", 30, 158, 80, Grey, TextSize.Xs);
        Key("Reset", new(Act.Reset), 141, 157, 88, h: 24);
        Key(desk.Written ? "Written" : "Performed", new(Act.Written), 29, 188, 108, h: 26);
        Key("‹", new(Act.Page, Delta: -1), 149, 188, 37, h: 26);
        Key("›", new(Act.Page, Delta: 1), 192, 188, 37, h: 26);
        var sections = Score.Sections!.Value;
        double w = (double)RollWidth / sections.Length;
        for (int i = 0; i < sections.Length; i++)
        {
            var section = sections[i];
            Key($"{section.FirstBar:00}    {section.Name}", new(Act.Section, i), RollX + i * w, 153,
                w - 4, desk.Section == section, Mint);
        }
        Box(RollX, 187, RollWidth, 37, Ink, command: new(Act.Seek), label: "Seek on ruler");
        for (int b = 0; b < desk.Bars; b++)
        {
            Text($"{desk.LeftBar + b + 1:00}", RollX + b * BarWidth + 5, 193, 24, Grey, TextSize.Xs);
        }
        foreach (var slot in Score.Harmony ?? [])
        {
            double x = X(slot.Start.ToBeats());
            double span = slot.Length.ToBeats() * BarWidth / Take.BeatsPerBar;
            if (x < RollX || x >= RollX + RollWidth)
            {
                continue;
            }
            double indent = slot.Position.Offset == default ? 27 : 2;
            Text(Chord(slot), x + indent, 193, Math.Max(20, span - indent), Gold, TextSize.Sm);
        }
    }

    private void Waveform(Stem stem, double y, double height, uint color)
    {
        double beatsPerPixel = Take.BeatsPerBar / BarWidth;
        for (int x = 0; x < RollWidth; x += 3)
        {
            int start = Take.Frame(Left + x * beatsPerPixel);
            int end = Take.Frame(Left + Math.Min(x + 3, RollWidth) * beatsPerPixel);
            float peak = 0;
            for (int i = start * 2; i < end * 2; i += 16)
            {
                peak = Math.Max(peak, Math.Max(Math.Abs(stem.Samples[i]), Math.Abs(stem.Samples[i + 1])));
            }
            if (peak > .0001f)
            {
                double amplitude = Math.Clamp(peak * height * 1.45, 1, height / 2 - 5);
                Box(RollX + x, y + height / 2 - amplitude, 2, 2 * amplitude, color);
            }
        }
    }

    private void Roll()
    {
        var tracks = Take.Tracks;
        double row = (double)(Bottom - Top) / tracks.Length;
        for (int i = 0; i < tracks.Length; i++)
        {
            double y = Top + row * i;
            Stem stem = tracks[i];
            uint color = stem.Recording == null ? Palette[i] : Palette[^1];
            bool active = !stem.Muted && (stem.Solo || !tracks.Any(t => t.Solo));
            Box(16, y, 232, row - 1, Panel);
            Box(16, y + 5, 3, row - 11, color);
            Box(RollX, y, RollWidth, row - 1, i % 2 == 0 ? 0x1c2533u : Panel);
            bool focused = desk.FocusTrack == i;
            double nameWidth = desk.FocusTrack < 0 ? 132 : 96;
            if (stem.Recording == null)
            {
                Box(26, y + 5, nameWidth, 25, focused ? color : Panel, 4, new(Act.Focus, i), stem.Name);
                Text(stem.Name, 31, y + 7, nameWidth - 5, focused ? Ink : color, TextSize.Lg);
            }
            else
            {
                Box(26, y + 5, nameWidth, 25, desk.Tab == 5 ? Button : Panel, 4, new(Act.Focus, i), stem.Name);
                Text("REC   " + stem.Name, 31, y + 7, nameWidth, color, TextSize.Sm);
            }
            if (desk.FocusTrack >= 0)
            {
                Key("M", new(Act.Mute, i), 129, y + 6, 26, stem.Muted, 0xef99b1, 24);
                Key("S", new(Act.Solo, i), 159, y + 6, 26, stem.Solo, Gold, 24);
                Text($"Gain {stem.GainDb} dB     Pan {stem.Pan}", 31, y + row - 30, 154, active ? White : Grey, TextSize.Sm);
                continue;
            }
            Key("M", new(Act.Mute, i), 161, y + 6, 32, stem.Muted, 0xef99b1, 24);
            Key("S", new(Act.Solo, i), 198, y + 6, 32, stem.Solo, Gold, 24);
            double controls = y + row - 26;
            Key("−", new(Act.Gain, i, -1), 29, controls, 22, h: 22);
            Text($"{stem.GainDb} dB", 51, controls, 54, Grey, TextSize.Sm, TextAlignX.Center);
            Key("+", new(Act.Gain, i, 1), 105, controls, 22, h: 22);
            Key("‹", new(Act.Pan, i, -10), 140, controls, 22, h: 22);
            string pan = stem.Pan == 0 ? "C" : (stem.Pan < 0 ? "L" : "R") + Math.Abs(stem.Pan);
            Text(pan, 162, controls, 46, Grey, TextSize.Sm, TextAlignX.Center);
            Key("›", new(Act.Pan, i, 10), 208, controls, 22, h: 22);
        }
        int topPitch = 0;
        double keyHeight = 0;
        if (desk.FocusTrack >= 0)
        {
            string name = tracks[desk.FocusTrack].Name;
            var pitches = Take.Music.Performance.Where(n => n.Part == name).Select(n => n.Pitch.Midi).ToArray();
            topPitch = pitches.Max() + 1;
            int keys = Math.Max(12, topPitch - pitches.Min() + 2);
            keyHeight = (double)(Bottom - Top) / keys;
            for (int i = 0; i < keys; i++)
            {
                int pitch = topPitch - i;
                double y = Top + i * keyHeight;
                bool black = pitch % 12 is 1 or 3 or 6 or 8 or 10;
                Box(194, y, 55, keyHeight - .6, black ? Line : 0xc5d0df);
                Box(RollX, y, RollWidth, keyHeight - .6, black ? 0x151c27u : 0x202a3a);
                if (keyHeight >= 15 || pitch % 12 == 0)
                {
                    Text(PitchName(pitch), 194, y - 1, 55, black ? White : Ink, TextSize.Xs, TextAlignX.Center, Math.Max(16, keyHeight));
                }
            }
        }
        Box(16, Bottom, 232, 78, Panel);
        if (desk.FocusTrack >= 0)
        {
            Key("All parts", new(Act.Focus, -1), 137, 649, 92);
        }
        Text("VELOCITY", 30, 640, 170, Grey, TextSize.Xs);
        Text(desk.Selected.Part, 30, 662, 180, White);
        Box(RollX, Bottom, RollWidth, 78, 0x141b26);
        int beats = (int)Take.BeatsPerBar;
        for (int i = 0; i < desk.Bars * beats; i++)
        {
            Box(RollX + BarWidth * i / beats, Top, 1, 704 - Top, i % beats == 0 ? 0x394556u : 0x232d3b);
        }
        for (int i = 0; i < tracks.Length; i++)
        {
            if (desk.FocusTrack >= 0 && desk.FocusTrack != i)
            {
                continue;
            }
            Stem track = tracks[i];
            bool audible = !track.Muted && (track.Solo || !tracks.Any(t => t.Solo));
            if (track.Recording != null)
            {
                Waveform(track, Top + row * i, row, audible ? Palette[^1] : 0x526077);
                continue;
            }
            var notes = Take.Music.Performance.Where(n => n.Part == track.Name).ToArray();
            int low = notes.Min(n => n.Pitch.Midi);
            int high = notes.Max(n => n.Pitch.Midi);
            double spacing = (row - 26) / Math.Max(9, high - low);
            foreach (var n in notes)
            {
                double written = Take.Written(n);
                double start = desk.Written ? written : n.Start.ToBeats();
                double length = desk.Written ? n.Expression!.WrittenGate.ToBeats() : n.Gate.ToBeats();
                double x = Math.Max(RollX, X(start));
                double end = Math.Min(RollX + RollWidth, X(start + length));
                if (end - x < 1)
                {
                    continue;
                }
                double y = Top + row * i + row / 2 - 4 - (n.Pitch.Midi - (high + low) * .5) * spacing;
                double w = Math.Max(2, end - x - 1.6);
                double height = 8;
                if (desk.FocusTrack >= 0)
                {
                    y = Top + (topPitch - n.Pitch.Midi) * keyHeight + 2;
                    height = Math.Max(4, keyHeight - 4);
                }
                uint color = audible ? Palette[i] : 0x526077;
                if (n == desk.Selected)
                {
                    Box(x - 2, y - 2, w + 4, height + 4, White, 3);
                    color = Mint;
                }
                Box(x, y, w, height, color, 2, new(Act.Select, n.Id), $"{track.Name} {PitchName(n.Pitch.Midi)}");
                if (w >= 34 && height >= 17)
                {
                    Text(PitchName(n.Pitch.Midi), x, y, w, Ink, TextSize.Xs, TextAlignX.Center, height);
                }
                if (desk.Selected.Part == track.Name)
                {
                    double velocity = (desk.Written ? n.Expression!.WrittenVelocity : n.Velocity) * 66;
                    Box(x, 699 - velocity, Math.Min(6, w), velocity, n == desk.Selected ? White : color, 1);
                }
            }
        }
    }

    private static readonly string[] Names = ["C", "C♯", "D", "E♭", "E", "F", "F♯", "G", "A♭", "A", "B♭", "B"];
    private static string PitchName(int pitch) => Names[pitch % 12] + (pitch / 12 - 1);
    private static string Chord(HarmonicSlot slot)
    {
        var pitches = slot.PitchClasses;
        int third = (pitches[1] - pitches[0] + 12) % 12;
        int fifth = (pitches[2] - pitches[0] + 12) % 12;
        string quality = (third, fifth) switch
        {
            (3, 6) => "dim",
            (3, _) => "m",
            (5, _) => "sus4",
            (2, _) => "sus2",
            (_, 8) => "aug",
            _ => ""
        };
        return Names[pitches[0]] + quality;
    }
}
