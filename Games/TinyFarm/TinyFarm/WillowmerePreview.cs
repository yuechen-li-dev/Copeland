using Aurelian.Audio;
using Aurelian.Musica;
using TinyFarm.Core;
using static TinyFarm.WillowmereNeighbours;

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

        Walk(directory, "Willowmere-Walk", walk);
    }

    public static void WriteEastLane(string directory)
    {
        Directory.CreateDirectory(directory);
        Households[] stages = [Households.None, Households.Iona, Households.Corin, Households.Both];
        var spring = WillowmereMusic.Prepare(FarmSeason.Spring);
        Compare(directory, "Four-Springs", spring, 1, 8, stages.Select(stage =>
            new VillageSound(FarmSeason.Spring, Venue.Village, Residents: stage)).ToArray());
        // In this walk Corin arrives first. The two entrances happen in place on the next bar.
        const Households both = Households.Both;
        Walk(directory, "A-Year-on-East-Lane", [
            (7, new(FarmSeason.Spring, Venue.Village)),
            (7, new(FarmSeason.Spring, Venue.Village, Residents: Households.Corin)),
            (15, new(FarmSeason.Spring, Venue.Village, Residents: both)),
            (14, new(FarmSeason.Spring, Venue.Festival, Residents: both)),
            (7, new(FarmSeason.Summer, Venue.Orchard, Residents: both)),
            (7, new(FarmSeason.Summer, Venue.Village, Residents: both)),
            (9, new(FarmSeason.Autumn, Venue.Harbour, Residents: both)),
            (8, new(FarmSeason.Autumn, Venue.Water, Wet: true, Residents: both)),
            (12, new(FarmSeason.Winter, Venue.Woods, Residents: both)),
            (25, new(FarmSeason.Winter, Venue.Festival, Residents: both))
        ], fadeEnding: true);
    }

    public static void WriteNeighbours(string directory)
    {
        Directory.CreateDirectory(directory);
        const int friend = TinyFarmFriendships.StoryPoints;
        const int close = TinyFarmFriendships.CloseFriend;
        static VillageCompany Meet(Neighbour person, int points, Neighbour? other = null)
        {
            var lead = new MusicalGuest(person, Earshot.Beside, points);
            var second = other == null ? default : new MusicalGuest(other, Earshot.Near, TinyFarmFriendships.StoryPoints);
            return new VillageCompany(lead, second);
        }

        var square = new VillageSound(FarmSeason.Spring, Venue.Village);
        var spring = WillowmereMusic.Prepare(FarmSeason.Spring);
        Compare(directory, "Six-Greetings", spring, 9, 4, [square, .. All.Select(person =>
            square with { Company = Meet(person, close) })]);

        // Hold the same two bars fixed. First walk closer, then stay put as the bond grows.
        Compare(directory, "At-Brams-Table", spring, 1, 2, [
            square with { Company = new VillageCompany(new MusicalGuest(Bram, Earshot.Distant, 0)) },
            square with { Company = new VillageCompany(new MusicalGuest(Bram, Earshot.Near, 0)) },
            square with { Company = Meet(Bram, 0) },
            square with { Company = Meet(Bram, friend) },
            square with { Company = Meet(Bram, close) },
            square with { Company = Meet(Bram, TinyFarmFriendships.Maximum) }
        ]);

        // Compress the passage of days. The player never stops or seeks when company changes.
        Walk(directory, "Within-Earshot", [
            (4, square),
            (3, square with { Company = new VillageCompany(new MusicalGuest(Ada, Earshot.Distant, 0)) }),
            (4, square with { Company = new VillageCompany(new MusicalGuest(Ada, Earshot.Near, 0)) }),
            (3, square with { Company = Meet(Ada, 0) }),
            (7, square with { Company = Meet(Ada, friend) }),
            (8, square with { Company = Meet(Ada, close) }),
            (7, square with { Company = Meet(Ada, close, Bram) }),
            (7, square),
            (7, new(FarmSeason.Summer, Venue.Hearth, Company: Meet(Sela, close))),
            (7, new(FarmSeason.Summer, Venue.Village, Company: Meet(Bram, close, Sela))),
            (8, new(FarmSeason.Autumn, Venue.Woods, Company: Meet(Mara, friend))),
            (9, new(FarmSeason.Autumn, Venue.Water, Company: Meet(Elias, close, Mara))),
            (12, new(FarmSeason.Winter, Venue.Hearth, Company: Meet(Nell, close))),
            (13, new(FarmSeason.Winter, Venue.Festival, Residents: Households.Both, Company: Meet(Nell, close, Elias))),
            (12, new(FarmSeason.Winter, Venue.Festival, Residents: Households.Both))
        ], fadeEnding: true, showCompany: true);
    }

    private static void Compare(string directory, string name, PreparedMovement spring,
        int bar, int bars, VillageSound[] stages)
    {
        int phrase = spring.BarStart(bar + bars) - spring.BarStart(bar);
        int gap = spring.SampleRate / 2;
        using var cues = File.CreateText(Path.Combine(directory, name + ".tsv"));
        cues.WriteLine("start_s\tarrangement");
        MusicPreview.WriteWave(directory, name, stages.Length * phrase + (stages.Length - 1) * gap, Blocks());

        IEnumerable<float[]> Blocks()
        {
            int start = 0;
            foreach (var sound in stages)
            {
                if (start > 0)
                {
                    yield return new float[gap * 2];
                    start += gap;
                }
                var mix = sound.Arrange(spring);
                var player = new AdaptiveMusic(mix, bar);
                string label = mix.Name;
                if (sound.Company.First.Person != null)
                {
                    label += " / " + sound.Company.Description;
                }
                cues.WriteLine(FormattableString.Invariant($"{start / (double)spring.SampleRate:F3}\t{label}"));
                var samples = new float[phrase * 2];
                player.Render(samples);
                // Cut before the expressive pickup into the next section.
                FadeOut(samples, phrase - spring.SampleRate / 25, spring.SampleRate / 5);
                yield return samples;
                start += phrase;
            }
        }
    }

    private static void FadeOut(Span<float> stereo, int endFrame, int fadeFrames)
    {
        for (int i = Math.Max(0, endFrame - fadeFrames); i < stereo.Length / 2; i++)
        {
            float gain = Math.Max(0, endFrame - i - 1) / (float)fadeFrames;
            stereo[2 * i] *= gain;
            stereo[2 * i + 1] *= gain;
        }
    }

    private static void Walk(string directory, string name, (int Seconds, VillageSound Sound)[] walk,
        bool fadeEnding = false, bool showCompany = false)
    {
        var output = new NullAudioOutputBackend();
        using var bus = new AurelianAudioRuntime(new AudioResourceScope(), output);
        using var conductor = new WillowmereMusic(bus, walk[0].Sound);
        using var trace = File.CreateText(Path.Combine(directory, name + ".tsv"));
        trace.WriteLine("request_s\tentry_frame\tentry_s\ttitle\tarrangement\tbar" + (showCompany ? "\tcompany" : ""));
        int total = walk.Sum(step => step.Seconds) * conductor.Player.SampleRateHz;
        MusicPreview.WriteWave(directory, name, total, Blocks());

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
                        string company = showCompany ? "\t" + conductor.PlayingCompany.Description : "";
                        trace.WriteLine(FormattableString.Invariant(
                            $"{second}\t{frame}\t{frame / 48000d:F3}\t{player.Current.Movement.Score.Title}\t{player.Current.Name}\t{player.Bar}{company}"));
                        logged = true;
                    }
                    var samples = output.LastSubmission;
                    if (fadeEnding)
                    {
                        int end = total - (int)player.RenderedFrames + samples.Length / 2;
                        FadeOut(samples, end, player.SampleRateHz * 3 / 4);
                    }
                    yield return samples;
                }
                second += step.Seconds;
            }
        }
    }
}
