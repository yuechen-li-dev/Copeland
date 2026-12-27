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
        if (season == FarmSeason.Summer)
        {
            var hearth = new VillageSound(season, Venue.Hearth).Arrange(movement);
            var written = new MusicArrangement("Indoor", movement, part => part switch
            {
                "Bodhran" or "Drums" or "Droplets" or "Bunting" => 0,
                "Fiddle" or "Flute" => .28f,
                _ => .67f
            });
            var expected = new float[audio.Length];
            new AdaptiveMusic(hearth).Render(audio);
            new AdaptiveMusic(written).Render(expected);
            Assert.True(expected.AsSpan().SequenceEqual(audio));
        }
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
        Assert.Null(player.Pending);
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
