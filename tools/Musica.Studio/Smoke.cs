using Avalonia;
using Avalonia.Media.Imaging;

namespace Musica.Studio;

internal sealed partial class StudioSurface
{
    public async Task Smoke(string directory)
    {
        Directory.CreateDirectory(directory);
        async Task Click(Command command)
        {
            if (!desk.View.TryGetActionCenter(command.Id, out var point) || desk.Hit(point) != command)
            {
                throw new InvalidOperationException($"Machina hit test failed for {command} at {point}");
            }
            await Execute(command, point.X);
        }

        void Capture(string name)
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
            bitmap.Render(this);
            bitmap.Save(Path.Combine(directory, name + ".png"));
        }

        static void Check(bool condition, string what)
        {
            if (!condition)
            {
                throw new InvalidOperationException(what);
            }
        }

        var notes = desk.Session.Music.Performance;
        var third = notes.First(n => n.Origin?.Step == 2 && n.Part == "Flute");
        await Click(new(Act.Select, third.Id));
        Check(desk.Selected == third, "Note selection");
        Capture("Spring");
        int recording = desk.Session.Tracks.Length - 1;
        var harp = desk.Session.Tracks[recording];
        Check(harp.Recording?.Track == "Harp", "Spring recording");
        await Click(new(Act.Focus, recording));
        Check(desk.Tab == 5 && desk.FocusTrack < 0, "Recording inspector");
        Capture("Harp");
        await Click(new(Act.Inspect, 0));
        await Click(new(Act.Solo, recording));
        desk.Player.Playing = true;
        float[] solo = new float[48000];
        desk.Player.Read(solo, 0, solo.Length);
        Check(solo.Any(sample => Math.Abs(sample) > .005), "Harp solo");
        await Click(new(Act.Mute, recording));
        desk.Player.Read(solo, 0, solo.Length);
        Check(solo.AsSpan(Session.Rate / 100).IndexOfAnyExcept(0f) < 0, "Harp mute");
        await Click(new(Act.Stop));
        await Click(new(Act.Reset));
        await Click(new(Act.Focus));
        await Click(new(Act.Zoom, Delta: 1));
        await Click(new(Act.Select, third.Id));
        Capture("PianoRoll");
        await Click(new(Act.Focus, -1));
        await Click(new(Act.Zoom, Delta: -1));
        await Click(new(Act.Solo));
        await Click(new(Act.Gain, 0, -1));
        await Click(new(Act.Pan, 0, 10));
        float[] samples = new float[48000];
        desk.Player.Playing = true;
        desk.Player.Read(samples, 0, samples.Length);
        Check(samples.Any(s => s != 0), "Solo stem");
        await Click(new(Act.Export));
        Check(desk.Status.StartsWith("Saved    "), "Desktop export");
        string path = Path.Combine(desk.Status["Saved    ".Length..], "Spring");
        using (var exported = new NAudio.Wave.WaveFileReader(path + ".wav"))
        {
            Check(exported.SampleCount == desk.Session.Frames, "Mix export duration");
            for (int i = 0; i < samples.Length; i += 2)
            {
                var frame = exported.ReadNextSampleFrame();
                Check(Math.Abs(frame[0] - samples[i]) < .0001 && Math.Abs(frame[1] - samples[i + 1]) < .0001,
                    "Exported solo mix differs from audition");
            }
        }
        Check(File.ReadAllText(path + ".takes.json").Contains(harp.Recording!.ContentHash), "Recording sheet");
        Check(File.ReadAllBytes(path + ".mid").SequenceEqual(desk.Session.Music.ToMidi()), "MIDI export");
        Check(File.ReadAllText(path + ".mir.json") == desk.Session.Music.Inspect(), "MIR export");
        await Click(new(Act.Mute));
        desk.Player.Read(samples, 0, samples.Length);
        Check(samples.AsSpan(2 * (Session.Rate / 500)).IndexOfAnyExcept(0f) < 0, "Mute after ramp");
        await Click(new(Act.Reset));
        await Click(new(Act.Stop));
        await Click(new(Act.Section, 1));
        await Click(new(Act.Loop));
        Check(desk.Section.FirstBar == 9 && desk.Loop, "Section loop");
        int start = desk.Player.Frame;
        int length = desk.Session.Frame(16 * desk.Session.BeatsPerBar) - start;
        desk.Player.Playing = true;
        desk.Player.Read(new float[2 * length + 50], 0, 2 * length + 50);
        Check(desk.Player.Frame == start + 25, "Sample-accurate loop");
        await Click(new(Act.Stop));
        await Click(new(Act.Zoom, Delta: 1));
        await Click(new(Act.Seek));
        Check(desk.Bars == 4 && Math.Abs(desk.Beat - 30) < .001, "Zoom and ruler");
        await Click(new(Act.Written));
        for (int i = 1; i < Session.Titles.Length; i++)
        {
            await Click(new(Act.Open, i));
            Check(desk.Session.Name == Session.Titles[i], "Load " + Session.Titles[i]);
            await Click(new(Act.Section, 2));
            Check(desk.Section.FirstBar == 17, "Rounded frame on section start");
            await Click(new(Act.Loop));
            Check(desk.Section.FirstBar == 17, "Section preserved on loop toggle");
            await Click(new(Act.Loop));
            await Click(new(Act.Stop));
            await Click(new(Act.Section, 0));
            bool hasAgent = !desk.Session.Decisions.IsEmpty;
            await Click(new(Act.Inspect, hasAgent ? 4 : i));
            if (hasAgent)
            {
                var decision = desk.Session.Decisions.First();
                var note = desk.Session.Music.Performance.First(n => n.Part == decision.Voice && n.Position == decision.Cue.At);
                await Click(new(Act.Select, note.Id));
            }
            Capture(desk.Session.Name);
        }
        if (StudioApp.Exclusive)
        {
            ArmExclusive();
            Check(device != null, "Exclusive output did not open");
        }
        await Click(new(Act.Play));
        await Task.Delay(700);
        Check(desk.Player.Frame > 0, "Audio device did not advance");
        await Click(new(Act.Play));
        Check(!desk.Player.Playing, "Pause");
        Console.WriteLine($"Native smoke passed, {outputName} advanced to frame {desk.Player.Frame}.");
    }
}
