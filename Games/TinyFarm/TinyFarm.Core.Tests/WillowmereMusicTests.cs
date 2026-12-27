using Aurelian.Audio;
using Aurelian.Games;
using Aurelian.Musica;
using TinyFarm.InputMan;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class WillowmereMusicTests
{
    [Theory]
    [InlineData(FarmSeason.Spring, "Harp")]
    [InlineData(FarmSeason.Summer, "Bodhran")]
    [InlineData(FarmSeason.Autumn, "Viola")]
    [InlineData(FarmSeason.Winter, "Glass")]
    public void SeasonalRecordingsEnterAtTheOpeningAndFestivalWithABreakForTheBridge(FarmSeason season, string name)
    {
        var movement = WillowmereMusic.Prepare(season);
        Assert.Equal(name, movement.TrackNames[^1]);
        var solo = new MusicArrangement("Recording", movement, part => part == name ? 1 : 0);
        float[] audio = new float[2 * movement.SampleRate];
        foreach (int bar in new[] { 1, 9, 17 })
        {
            var player = new AdaptiveMusic(solo, bar);
            player.Render(audio);
            Assert.Equal(bar != 9, audio.Any(sample => Math.Abs(sample) > .005f));
        }
        CheckHouseholds(movement, season);
        WillowmereNeighbourTests.CheckVoices(movement, season);

        if (season == FarmSeason.Summer)
        {
            var hearth = new VillageSound(season, Venue.Hearth).Arrange(movement);
            var written = new MusicArrangement("Indoor", movement, part => part switch
            {
                "Fiddle" or "Flute" => .28f,
                "Accordion" or "Pizzicato" => .67f,
                _ => 0
            });
            var expected = new float[audio.Length];
            new AdaptiveMusic(hearth).Render(audio);
            new AdaptiveMusic(written).Render(expected);
            Assert.True(expected.AsSpan().SequenceEqual(audio));
        }
    }

    private static void CheckHouseholds(PreparedMovement movement, FarmSeason season)
    {
        int[] Signature(string part, int bar)
        {
            var voice = movement.Score.Parts.Single(p => p.Name == part);
            var opening = voice.Bars.Single(b => b.Number == bar);
            return opening.Notes.Select(n => n.Pitch.Absolute!.Value.Midi).ToArray();
        }

        var key = movement.Score.Key;
        foreach (int entrance in new[] { 1, 17 })
        {
            var seed = new[] { 1, 3, 5, 3 }.Select(d => key.Resolve(new Degree(d, 5)).Midi);
            var oar = new[] { 5, 1, 3 }.Select(d => key.Resolve(new Degree(d, 3)).Midi);
            Assert.Equal(seed, Signature("Iona", entrance));
            Assert.Equal(oar, Signature("Corin", entrance));
        }

        var square = new VillageSound(season, Venue.Village);
        float[] Opening(VillageSound sound)
        {
            var player = new AdaptiveMusic(sound.Arrange(movement));
            var audio = new float[2 * movement.BarStart(3)];
            player.Render(audio);
            return audio;
        }

        var baseline = Opening(square);
        var iona = Opening(square with { Residents = Households.Iona });
        var corin = Opening(square with { Residents = Households.Corin });
        var both = Opening(square with { Residents = Households.Both });
        Assert.False(baseline.AsSpan().SequenceEqual(iona));
        Assert.False(baseline.AsSpan().SequenceEqual(corin));
        Assert.False(iona.AsSpan().SequenceEqual(corin));
        Assert.False(both.AsSpan().SequenceEqual(iona));
        Assert.False(both.AsSpan().SequenceEqual(corin));
        var orchard = new VillageSound(season, Venue.Orchard, Residents: Households.Iona);
        var harbour = new VillageSound(season, Venue.Harbour, Residents: Households.Corin);
        Assert.True(Opening(orchard).AsSpan().SequenceEqual(Opening(orchard with { Residents = Households.Both })));
        Assert.True(Opening(harbour).AsSpan().SequenceEqual(Opening(harbour with { Residents = Households.Both })));

        // Exercise the busiest complete arrangement, including the last-bar cadence and loop.
        foreach (var venue in new[] { Venue.Village, Venue.Festival })
        {
            var sound = new VillageSound(season, venue, Residents: Households.Both);
            var player = new AdaptiveMusic(sound.Arrange(movement));
            var block = new float[8192];
            float peak = 0;
            while (player.RenderedFrames < movement.Frames)
            {
                player.Render(block);
                foreach (float sample in block)
                {
                    peak = Math.Max(peak, Math.Abs(sample));
                }
            }
            Assert.InRange(peak, .01f, .9999f);
        }
    }

    [Fact]
    public void NewHouseholdsJoinOnTheBarWithoutRestartingEvenDuringTheFair()
    {
        using var bus = new AurelianAudioRuntime(new AudioResourceScope(), new NullAudioOutputBackend());
        var square = new VillageSound(FarmSeason.Spring, Venue.Village);
        using var music = new WillowmereMusic(bus, square);
        var player = music.Player;
        var movement = player.Current.Movement;
        player.Render(new float[512]);

        void Change(VillageSound next, int expectedBar, string label)
        {
            int boundary = movement.BarStart(player.Bar + 1);
            int delay = boundary - player.SourceFrame;
            music.Visit(next);
            Assert.Equal(label, player.Pending?.Name);
            player.Render(new float[delay * 2]);
            Assert.NotNull(player.Pending);
            player.Render(new float[512]);
            Assert.Same(movement, player.Current.Movement);
            Assert.Equal(movement.BarStart(expectedBar) + 256, player.SourceFrame);
            Assert.Equal(label, player.Current.Name);
        }

        Change(square with { Residents = Households.Corin }, 2, "Village + Corin");
        Change(square with { Residents = Households.Both }, 3, "Village + Iona + Corin");
        Change(square, 4, "Village");
        var festival = square with { Venue = Venue.Festival, Residents = Households.Iona };
        Change(festival, 17, "Festival + Iona");
        Change(festival with { Residents = Households.Both }, 18, "Festival + Iona + Corin");
    }

    [Fact]
    public async Task WalkSleepCelebrateAndReloadOnOneGameMusicVoice()
    {
        string directory = Path.Combine(Path.GetTempPath(), "tinyfarm-music", Guid.NewGuid().ToString("N"));
        var output = new NullAudioOutputBackend();
        var app = new TinyFarmApp(legacySaveDirectory: directory);
        using var session = new GameSession(app, directory, output);
        var music = Assert.IsType<WillowmereMusic>(app.Music);
        var player = music.Player;
        var walk = new TinyFarmWalkthrough(app.Game);

        AudioVoiceId Voice() => Assert.Single(session.Audio.Inspect().ActiveVoices, v => v.Bus == AudioBusId.Music).Voice;
        void Tick() => session.Advance(TimeSpan.Zero);
        void Hear(string expected)
        {
            Tick();
            session.Audio.Update(TimeSpan.FromSeconds(3.25));
            Assert.Equal(expected, player.Current.Name);
            Assert.Null(player.Pending);
            Assert.Contains(output.LastSubmission, sample => Math.Abs(sample) > .002f);
        }

        var voice = Voice();
        Assert.Equal("Title", player.Current.Name);
        session.Activate("start");
        Hear("Farm");
        var spring = player.Current.Movement;
        await session.SaveAsync(GameSession.QuickSlot);
        walk.Portal("village-lane");
        Hear("Village");
        Assert.Equal(spring.BarStart(3), player.LastChangeFrame);
        walk.Portal("chapel-entrance");
        Tick();
        Assert.Equal("Hearth", player.Pending?.Name);
        walk.Portal("chapel-exit");
        Tick();
        // Back in the square, but by the chapel door instead of the farm gate.
        // The new company supersedes the unheard indoor arrangement.
        Assert.Equal("Village", player.Pending?.Name);
        var doorstep = VillageCompany.Observe(app.Game.State);
        Assert.NotEqual(music.PlayingCompany, doorstep);
        Hear("Village");
        Assert.Equal(doorstep, music.PlayingCompany);
        walk.Portal("farm-lane");
        Assert.True(app.Command("walk bed"));
        Assert.True(app.Command("rest 1"));
        Assert.True(app.Command("walk outside"));
        Hear("Farm / Rain");
        Assert.True(app.Command("minutes 720"));
        Hear("Farm / Rain / Evening");
        Assert.True(app.Command("walk bed"));
        Assert.True(app.Command("rest 19"));
        Assert.True(app.Command("walk outside"));
        Assert.True(app.Command("walk garden"));
        // The sleep commands have their own intent tape. Start a new walking replay at day 21.
        walk = new TinyFarmWalkthrough(app.Game);
        walk.Portal("village-lane");
        Assert.True(TinyFarmFestival.Playing(app.Game.State));
        Hear("Festival");
        Assert.InRange(player.Bar, 17, 18);
        walk.Portal("farm-lane");
        Assert.True(app.Command("walk bed"));
        Assert.True(app.Command("rest 8"));
        Tick();
        await music.Ready;
        Hear("Hearth");
        Assert.Equal("Market Day Reel", player.Current.Movement.Score.Title);
        await session.LoadAsync(GameSession.QuickSlot);
        Tick();
        await music.Ready;
        Hear("Farm");
        Assert.Equal(spring.Score.Title, player.Current.Movement.Score.Title);
        Assert.Equal(voice, Voice());
        Assert.Empty(session.Audio.DrainDiagnostics());
    }

    [Fact]
    public async Task AbandoningAnUnheardSeasonDiscardsBothLoadingAndQueuedChanges()
    {
        using var runtime = new AurelianAudioRuntime(new AudioResourceScope(), new NullAudioOutputBackend());
        var home = new VillageSound(FarmSeason.Spring, Venue.Farm);
        var away = new VillageSound(FarmSeason.Summer, Venue.Village);
        using var conductor = new WillowmereMusic(runtime, home);
        runtime.Update(TimeSpan.FromMilliseconds(40));
        conductor.Visit(away);
        await conductor.Ready;
        conductor.Visit(home);
        Assert.Null(conductor.Player.Pending);
        conductor.Visit(away);
        await conductor.Ready;
        conductor.Visit(away);
        Assert.NotNull(conductor.Player.Pending);
        conductor.Visit(home);
        runtime.Update(TimeSpan.FromSeconds(3));
        Assert.Equal(0, conductor.Player.Changes);
        Assert.Equal("Farm", conductor.Player.Current.Name);
    }
}
