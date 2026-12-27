using NAudio.Wave;

namespace Musica.Studio;

/// <summary>Print the four movements and a matched comparison using the actual desk transport.</summary>
internal static class Concert
{
    public static void Counterpoint(string directory)
    {
        var study = Session.Load(5);
        study.Export(directory);
        var options = new System.Text.Json.JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(Path.Combine(directory, "Spring.decisions.json"),
            System.Text.Json.JsonSerializer.Serialize(study.Decisions, options));

        var format = new WaveFormat(Session.Rate, 16, 2);
        using var listening = new WaveFileWriter(Path.Combine(directory, "Two-Banks.wav"), format);
        float[] breath = new float[Session.Rate];
        int phrase = study.Frame(8 * study.BeatsPerBar);
        void Excerpt(string label, Func<string, bool> include)
        {
            foreach (var track in study.Tracks)
            {
                track.Muted = !include(track.Name);
            }
            Console.WriteLine($"{listening.TotalTime.TotalSeconds:F3}s   {label}");
            Print(study, listening, phrase, fadeMs: 190, tailMs: 40);
            listening.WriteSamples(breath, 0, breath.Length);
        }

        Excerpt("Original spring", name => name != "Cello");
        Excerpt("Cello alone", name => name == "Cello");
        Excerpt("Flute and cello", name => name is "Flute" or "Cello");
        foreach (var track in study.Tracks)
        {
            track.Muted = false;
        }
        Console.WriteLine($"{listening.TotalTime.TotalSeconds:F3}s   Full arrangement");
        Print(study, listening, study.Frames, fadeMs: 650);
    }

    public static void Export(string directory)
    {
        Directory.CreateDirectory(directory);
        var format = new WaveFormat(Session.Rate, 16, 2);
        using var album = new WaveFileWriter(Path.Combine(directory, "Willowmere.wav"), format);
        using var reel = new WaveFileWriter(Path.Combine(directory, "Willowmere-AB.wav"), format);
        using var cues = File.CreateText(Path.Combine(directory, "Willowmere.tsv"));
        cues.WriteLine("movement\ttrack\talbum_s\tcomparison_written_s\tcomparison_hybrid_s");

        float[] rest = new float[2 * Session.Rate];
        for (int i = 0; i < 4; i++)
        {
            var session = Session.Load(i);
            if (i != 0)
            {
                album.WriteSamples(rest, 0, rest.Length);
                reel.WriteSamples(rest, 0, rest.Length);
            }
            double start = album.TotalTime.TotalSeconds;
            session.Export(directory);
            // Release the loop gently for a standalone listen. Leave the individual loop exports untouched.
            Print(session, album, session.Frames, fadeMs: 650);
            int opening = session.Frame(4 * session.BeatsPerBar);

            // Reuse the very same performance. Only the mute changes between passes.
            var take = session.Tracks.Single(track => track.Recording != null);
            double written = reel.TotalTime.TotalSeconds;
            take.Muted = true;
            Print(session, reel, opening, fadeMs: 220, tailMs: 40);
            reel.WriteSamples(rest, 0, rest.Length / 2);
            double hybrid = reel.TotalTime.TotalSeconds;
            take.Muted = false;
            Print(session, reel, opening, fadeMs: 220, tailMs: 40);
            cues.WriteLine(FormattableString.Invariant(
                $"{session.Name}\t{take.Name}\t{start:F3}\t{written:F3}\t{hybrid:F3}"));
        }
    }

    private static void Print(Session session, WaveFileWriter file, int frames, int fadeMs, int tailMs = 0)
    {
        var player = new Transport(session) { Playing = true };
        int fade = Session.Rate * fadeMs / 1000;
        // A few milliseconds of silence exclude early attacks belonging to the next bar.
        int end = frames - Session.Rate * tailMs / 1000;
        float[] samples = new float[8192];
        for (int start = 0; start < frames; start += samples.Length / 2)
        {
            int count = Math.Min(frames - start, samples.Length / 2);
            player.Read(samples, 0, count * 2);
            for (int i = Math.Max(0, end - fade - start); i < count; i++)
            {
                float gain = Math.Max(0, end - start - i - 1) / (float)fade;
                samples[2 * i] *= gain;
                samples[2 * i + 1] *= gain;
            }
            file.WriteSamples(samples, 0, count * 2);
        }
    }
}
