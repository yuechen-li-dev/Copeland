using Aurelian.Audio;
using Aurelian.Musica;
using TinyFarm.Core;
using Xunit;
using static TinyFarm.WillowmereNeighbours;

namespace TinyFarm.Core.Tests;

public sealed class WillowmereNeighbourTests
{
    [Fact]
    public void TheSameSceneDistanceOrderAndConversationChooseAtMostTwoVoices()
    {
        var state = TinyFarmVillageLife.Start(TinyFarmVillageLife.Load());
        var player = state.ActorScene(TinyFarmIds.Player);
        const int tile = ScenePosition.UnitsPerTile;
        void Place(Neighbour person, int offset, SceneId? scene = null)
        {
            var point = player.WorldPosition with { XUnits = player.WorldPosition.XUnits + offset };
            state.MutableActorScenes[state.ActorSceneIndex(person.Actor)] =
                new ActorSceneState(person.Actor, scene ?? player.Scene, point);
        }

        foreach (var person in All)
        {
            Place(person, 6 * tile + 1);
        }
        Assert.Equal(default, VillageCompany.Observe(state));
        Place(Ada, 6 * tile);
        Assert.Equal(Earshot.Distant, VillageCompany.Observe(state).First.Range);
        Place(Ada, 3 * tile);
        Assert.Equal(Earshot.Near, VillageCompany.Observe(state).First.Range);
        Place(Ada, TinyFarmSpatialQueries.InteractionRangeUnits);
        Assert.Equal(Earshot.Beside, VillageCompany.Observe(state).First.Range);
        Place(Bram, tile);
        Place(Elias, -tile);
        Place(Sela, 0, TinyFarmSceneIds.Chapel);
        var crowd = VillageSound.Observe(state, false).Company;
        Assert.Same(Bram, crowd.First.Person);
        Assert.Same(Elias, crowd.Second.Person);
        Assert.Equal(crowd, VillageCompany.Observe(state, Sela.Actor));
        Assert.Equal(default, VillageSound.Observe(state, true).Company);
        var talking = VillageCompany.Observe(state, Ada.Actor);
        Assert.Same(Ada, talking.First.Person);
        Assert.Same(Bram, talking.Second.Person);
        Place(Ada, 7 * tile);
        Assert.Equal(crowd, VillageCompany.Observe(state, Ada.Actor));
    }

    [Fact]
    public void SavedFriendshipsSupplyTheirOwnResponses()
    {
        var definitions = TinyFarmVillageLife.Load();
        var state = TinyFarmVillageLife.Start(definitions);
        var player = state.ActorScene(TinyFarmIds.Player);
        // Keep valid resident placements and move the listener to the resident.
        var ada = state.ActorScene(Ada.Actor);
        state.MutableActorScenes[state.ActorSceneIndex(TinyFarmIds.Player)] = ada with { Actor = player.Actor };
        int index = state.MutableActors.IndexOf(state.Actor(player.Actor));
        state.MutableActors[index] = state.Actor(player.Actor) with { Location = state.Actor(Ada.Actor).Location };
        float previous = -1;
        foreach (int points in new[] { 7, 8, 16, 24 })
        {
            state.Slice = state.Slice! with { Friends = [new Friendship(Ada.Actor, points, 1, 0, null, [])] };
            var bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
            var restored = TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
            var guest = VillageCompany.Observe(restored, Ada.Actor).First;
            Assert.Same(Ada, guest.Person);
            Assert.Equal(points, guest.Points);
            Assert.True(guest.Gain(true) > previous);
            Assert.Equal(points >= TinyFarmFriendships.StoryPoints, guest.Gain(true) > 0);
            Assert.Equal(0, (guest with { Range = Earshot.Distant }).Gain(true));
            previous = guest.Gain(true);
        }
    }

    [Fact]
    public void ANewVoiceReplacesAPendingOneOnTheBeatWithoutRestartingTheFair()
    {
        using var bus = new AurelianAudioRuntime(new AudioResourceScope(), new NullAudioOutputBackend());
        var fair = new VillageSound(FarmSeason.Spring, Venue.Festival, Residents: Households.Both);
        using var music = new WillowmereMusic(bus, fair);
        var player = music.Player;
        var movement = player.Current.Movement;
        var ada = new VillageCompany(new MusicalGuest(Ada, Earshot.Beside, 16));
        var nell = new VillageCompany(new MusicalGuest(Nell, Earshot.Near, 8));
        player.Render(new float[256]);
        music.Visit(fair with { Company = ada });
        music.Visit(fair with { Company = nell });
        Assert.Equal(default, music.PlayingCompany);
        player.Render(new float[96000]);
        Assert.Equal(nell, music.PlayingCompany);
        Assert.Same(movement, player.Current.Movement);
        Assert.Equal(movement.BarStart(17) + 48128, player.SourceFrame);
        Assert.Equal(1, player.Changes);
        music.Visit(fair with { Company = ada });
        music.Visit(fair with { Company = nell });
        Assert.Null(player.Pending);
        music.Visit(fair);
        player.Render(new float[96000]);
        Assert.Equal(default, music.PlayingCompany);
        Assert.Equal(18, player.Bar);
    }

    internal static void CheckVoices(PreparedMovement movement, FarmSeason season)
    {
        var square = new VillageSound(season, Venue.Village);
        var heard = new List<float[]>();
        foreach (var person in All)
        {
            foreach (string track in new[] { person.Name, person.Reply })
            {
                var solo = new MusicArrangement(track, movement, name => name == track ? 1 : 0);
                var block = new float[2 * movement.BarStart(3)];
                new AdaptiveMusic(solo).Render(block);
                Assert.Contains(block, sample => Math.Abs(sample) > .005f);
                Assert.DoesNotContain(heard, earlier => block.AsSpan().SequenceEqual(earlier));
                heard.Add(block);
            }

            var companion = person == Ada ? Nell : Ada;
            var guests = new VillageCompany(new MusicalGuest(person, Earshot.Beside, 24),
                new MusicalGuest(companion, Earshot.Beside, 24));
            var fair = square with { Company = guests, Venue = Venue.Festival, Residents = Households.Both };
            var player = new AdaptiveMusic(fair.Arrange(movement), 17);
            var buffer = new float[8192];
            float peak = 0;
            while (player.Bar >= 17)
            {
                player.Render(buffer);
                foreach (float sample in buffer)
                {
                    peak = Math.Max(peak, Math.Abs(sample));
                }
            }
            Assert.InRange(peak, .01f, .9999f);
        }
    }
}
