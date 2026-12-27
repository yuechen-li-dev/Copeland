using Aurelian.Audio;
using TinyFarm.Core;

namespace TinyFarm;

/// <summary>Capture the game's Music bus without opening a device or advancing a save.</summary>
internal static class FirstFerryPreview
{
    public static void Write(string output)
    {
        Directory.CreateDirectory(output);
        using var resources = new AudioResourceScope();
        var backend = new NullAudioOutputBackend();
        using var mixer = new AurelianAudioRuntime(resources, backend);
        using var score = new FirstFerry(resources, mixer, Path.Combine(AppContext.BaseDirectory, "Assets"));
        File.WriteAllBytes(Path.Combine(output, "First-Ferry.mid"), score.Composition.ToMidi());
        File.WriteAllText(Path.Combine(output, "First-Ferry.mir.json"), score.Composition.Inspect());

        Capture("Farm", [TinyFarmSceneIds.Farm], 24);
        Capture("Riverside", [TinyFarmSceneIds.Riverside], 24);
        Capture("First-Ferry",
        [
            TinyFarmSceneIds.Farm, TinyFarmSceneIds.Riverside,
            TinyFarmSceneIds.Town, TinyFarmSceneIds.Town,
            TinyFarmSceneIds.Farm, TinyFarmSceneIds.Farm
        ], 8);

        void Capture(string name, SceneId[] scenes, int seconds)
        {
            MusicPreview.WriteWave(output, name, seconds * scenes.Length * 48_000, Blocks());

            IEnumerable<float[]> Blocks()
            {
                for (int index = 0; index < scenes.Length; index++)
                {
                    score.Visit(scenes[index], immediate: index == 0);
                    mixer.Update(TimeSpan.FromSeconds(seconds));
                    yield return backend.LastSubmission;
                }
            }
        }
    }
}
