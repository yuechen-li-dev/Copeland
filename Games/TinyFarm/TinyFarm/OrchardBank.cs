using Aurelian.Audio;
using Aurelian.Musica;

namespace TinyFarm;

internal static class OrchardBank
{
    public static InstrumentBank Load() => InstrumentBank.Load(
        Path.Combine(AppContext.BaseDirectory, "Assets", "Music", "Orchard", "Orchard.json"));

    public static CompiledScore Arrange(CompiledScore take, InstrumentBank bank, bool cedar = false)
    {
        // Match the reference levels while leaving each player's M4 dynamics intact.
        string lower = cedar ? "Cedar" : "Steel";
        if (take.Score.Title == FebruaryRooks.Title)
        {
            return take.WithInstruments(bank,
                new InstrumentBinding(MusicTone.SteelString, "Steel", Gain: .8f),
                new InstrumentBinding(MusicTone.SteelString, lower, "Reed", cedar ? 1.16f : 1.12f),
                new InstrumentBinding(MusicTone.SteelString, "Steel", "Lattice", 1.21f),
                new InstrumentBinding(MusicTone.Bass, "FingerBass", Gain: .94f));
        }

        return take.WithInstruments(bank,
            new InstrumentBinding(MusicTone.SteelString, "Steel", Gain: .91f),
            new InstrumentBinding(MusicTone.SteelString, lower, "I - West bank", cedar ? 1.17f : 1.12f));
    }
}
