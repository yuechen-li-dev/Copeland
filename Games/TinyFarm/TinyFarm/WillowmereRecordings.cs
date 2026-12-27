using Aurelian.Audio;
using Aurelian.Musica;

namespace TinyFarm;

/// <summary>The same session edits accompany the concert score and the adaptive game arrangement.</summary>
internal static class WillowmereRecordings
{
    private const int Rate = 48000;
    private static readonly Key DMinor = new(PitchClass.D, Mode.NaturalMinor);

    private static AudioClipResource Read(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", "Music", "Willowmere", name + ".wav");
        return PcmWavDecoder.Decode(new AudioAssetId("willowmere." + name), File.ReadAllBytes(path));
    }

    public static Recording For(CompiledScore music) => music.Score.Title switch
    {
        // The return goes to G, A, D after F# minor. Re-cut the first phrase to follow that cadence.
        WillowmereSuite.SpringTitle => new Recording("Harp", Read("Harp"), "Lever harp · OpenAI Sound",
            Key.DMajor, new Meter(6, 8), 99, [
                new(1, 8, Gain: .78f, FadeOutMs: 160),
                new(17, 5, Gain: .84f),
                new(22, 2, SourceFrame: 174545, Gain: .84f),
                new(24, 1, Gain: .7f, FadeOutMs: 450)
            ]),
        WillowmereSuite.SummerTitle => new Recording("Bodhran", Read("Bodhran"), "Bodhrán · OpenAI Sound",
            null, Meter.FourFour, 138, [
                new(1, 8, Gain: 1.25f, FadeInMs: 2),
                new(17, 8, Gain: 1.4f, FadeInMs: 2)
            ]),
        // Pick up the last F and E of the solo for the shorter cadence, then return to the opening D.
        WillowmereSuite.AutumnTitle => new Recording("Viola", Read("Viola"), "Solo viola · OpenAI Sound",
            DMinor, new Meter(3, 4), 86, [
                new(1, 8, Gain: .58f, FadeOutMs: 220),
                new(17, 5, Gain: .67f, FadeOutMs: 150),
                new(22, 2, SourceFrame: 12 * Rate + Rate / 2, Gain: .62f, FadeInMs: 90, FadeOutMs: 160),
                new(24, 1, Gain: .56f, FadeOutMs: 380)
            ]),
        // Five notes. Leave the glass ringing into the sixth bar, then let the celesta finish.
        WillowmereSuite.WinterTitle => new Recording("Glass", Read("Glass"), "Glass harmonica · OpenAI Sound",
            DMinor, Meter.FourFour, 78, [
                new(1, 6, Gain: .86f),
                new(17, 6, Gain: .94f)
            ]),
        _ => throw new ArgumentException("No Willowmere recording for " + music.Score.Title, nameof(music))
    };
}
