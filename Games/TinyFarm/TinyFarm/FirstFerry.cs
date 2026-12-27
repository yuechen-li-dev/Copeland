using Aurelian.Audio;
using Aurelian.Musica;
using TinyFarm.Core;

namespace TinyFarm;

/// <summary>First Ferry, twelve bars in D. Only the mix changes as the player walks.</summary>
internal sealed class FirstFerry : IDisposable
{
    private static readonly AudioAssetId Strings = new("tinyfarm.ferry.strings");
    private static readonly AudioAssetId Tune = new("tinyfarm.ferry.tune");
    private static readonly AudioAssetId Response = new("tinyfarm.ferry.response");
    private static readonly AudioAssetId Recording = new("tinyfarm.ferry.recording");
    internal CompiledScore Composition { get; } = FirstFerryComposition.Compile();

    private readonly LayeredMusic music;
    private Arrangement current;

    private enum Arrangement { Farm, River, Town }

    public FirstFerry(AudioResourceScope resources, AurelianAudioRuntime mixer, string assets)
    {
        resources.LoadPcmWav(Recording, Path.Combine(assets, "Music", "first-ferry.wav"), loopByDefault: true);
        resources.Add(Composition.PreparePart("Strings", Strings));
        resources.Add(Composition.PreparePart("Tune", Tune));
        resources.Add(Composition.PreparePart("Response", Response));
        float[] gains = Gains(Arrangement.Farm);
        music = mixer.PlayMusicLayers(new("tinyfarm.music"),
        [
            new(Strings, gains[0]),
            new(Tune, gains[1]),
            new(Response, gains[2]),
            new(Recording, gains[3])
        ]) ?? throw new InvalidOperationException("Could not start First Ferry.");
    }

    public void Visit(SceneId scene, bool immediate = false)
    {
        Arrangement next = Arrangement.Farm;
        if (scene == TinyFarmSceneIds.Riverside)
        {
            next = Arrangement.River;
        }
        else if (scene == TinyFarmSceneIds.Town || TinyFarmSceneIds.IsVillageInterior(scene))
        {
            next = Arrangement.Town;
        }
        if (next != current)
        {
            music.SetGains(Gains(next), immediate ? TimeSpan.Zero : TimeSpan.FromSeconds(2));
            current = next;
        }
    }

    private static float[] Gains(Arrangement arrangement) => arrangement switch
    {
        Arrangement.Farm => [1, 1, .85f, 0],
        Arrangement.River => [0, 0, 0, .85f],
        Arrangement.Town => [.64f, 0, 1, .72f],
        _ => throw new ArgumentOutOfRangeException(nameof(arrangement))
    };

    public void Dispose() => music.Dispose();
}
