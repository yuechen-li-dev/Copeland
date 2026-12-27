using Aurelian.Audio;
using TinyFarm.Core;

namespace TinyFarm;

internal static class WillowmerePreview
{
    // Use the real director and Music bus. Only the calendar and walking are scripted.
    public static void Write(string directory)
    {
        Directory.CreateDirectory(directory);
        (int Seconds, VillageSound Sound)[] walk =
        [
            (5, new(FarmSeason.Spring, Venue.Farm)),
            (6, new(FarmSeason.Spring, Venue.Water, Wet: true)),
            (6, new(FarmSeason.Spring, Venue.Village)),
            (8, new(FarmSeason.Spring, Venue.Festival)),
            (8, new(FarmSeason.Summer, Venue.Village)),
            (6, new(FarmSeason.Summer, Venue.Hearth)),
            (8, new(FarmSeason.Summer, Venue.Festival)),
            (8, new(FarmSeason.Autumn, Venue.Woods)),
            (7, new(FarmSeason.Autumn, Venue.Cellar, Evening: true)),
            (7, new(FarmSeason.Autumn, Venue.Ruins)),
            (12, new(FarmSeason.Winter, Venue.Farm, Wet: true)),
            (11, new(FarmSeason.Winter, Venue.Hearth, Evening: true))
        ];

        var output = new NullAudioOutputBackend();
        using var bus = new AurelianAudioRuntime(new AudioResourceScope(), output);
        using var conductor = new WillowmereMusic(bus, walk[0].Sound);
        using var trace = File.CreateText(Path.Combine(directory, "Willowmere-Walk.tsv"));
        trace.WriteLine("request_s\tentry_frame\tentry_s\ttitle\tarrangement\tbar");
        MusicPreview.WriteWave(directory, "Willowmere-Walk", walk.Sum(step => step.Seconds) * 48000, Blocks());

        IEnumerable<float[]> Blocks()
        {
            var player = conductor.Player;
            int second = 0;
            foreach (var step in walk)
            {
                conductor.Visit(step.Sound);
                // No wall-clock dependency in a faster-than-real-time render.
                conductor.Ready.GetAwaiter().GetResult();
                conductor.Visit(step.Sound);
                bool logged = false;
                for (int i = 0; i < step.Seconds * 10; i++)
                {
                    bus.Update(TimeSpan.FromMilliseconds(100));
                    if (!logged && player.Pending == null)
                    {
                        long frame = player.LastChangeFrame;
                        trace.WriteLine(FormattableString.Invariant(
                            $"{second}\t{frame}\t{frame / 48000d:F3}\t{player.Current.Movement.Score.Title}\t{player.Current.Name}\t{player.Bar}"));
                        logged = true;
                    }
                    yield return output.LastSubmission;
                }
                second += step.Seconds;
            }
        }
    }
}
