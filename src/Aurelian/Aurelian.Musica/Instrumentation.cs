using System.Collections.Immutable;
using Aurelian.Audio;

namespace Aurelian.Musica;

/// <summary>Part-specific assignments override the default for a tone. Unassigned tones retain synthesis.</summary>
public sealed record InstrumentBinding(MusicTone Tone, string Patch, string? Part = null, float Gain = 1);

internal sealed class Instrumentation(InstrumentBank bank, ImmutableArray<InstrumentBinding> bindings)
{
    public CompiledScore Apply(CompiledScore source)
    {
        var routes = new Dictionary<(MusicTone Tone, string? Part), InstrumentBinding>();
        foreach (var binding in bindings)
        {
            if (binding == null || !Enum.IsDefined(binding.Tone) || binding.Gain is not (> 0 and <= 8)
                || string.IsNullOrWhiteSpace(binding.Patch) || !bank.Contains(binding.Patch)
                || binding.Part != null && !source.Score.Parts.Any(part => part.Name == binding.Part)
                || !routes.TryAdd((binding.Tone, binding.Part), binding))
            {
                throw new MusicDiagnosticException("MUS1500",
                    $"Unknown, invalid or duplicate instrument assignment '{binding?.Patch}'.", binding?.Part);
            }
        }

        var notes = source.Performance.ToBuilder();
        var players = new Dictionary<string, InstrumentBank.Player>(StringComparer.Ordinal);
        // Follow performed attack order, even when placements were authored out of time order.
        foreach (NoteEvent item in source.Events)
        {
            if (item.Action != NoteAction.On)
            {
                continue;
            }
            PerformedNote note = notes[item.NoteId];
            SampleVoice? voice = null;
            if (routes.TryGetValue((note.Tone, note.Part), out var route)
                || routes.TryGetValue((note.Tone, null), out route))
            {
                if (!players.TryGetValue(note.Part, out var player))
                {
                    player = new InstrumentBank.Player(bank);
                    players.Add(note.Part, player);
                }
                try
                {
                    voice = player.Select(route.Patch, note.Pitch.Midi, note.Velocity, route.Gain);
                }
                catch (KeyNotFoundException error)
                {
                    throw new MusicDiagnosticException("MUS1501", error.Message, note.Part, note.Position.Bar);
                }
            }
            notes[item.NoteId] = note with { Instrument = voice };
        }
        return new CompiledScore(source.Score, notes.ToImmutable(), source.Events, source.Plan, this);
    }
}
