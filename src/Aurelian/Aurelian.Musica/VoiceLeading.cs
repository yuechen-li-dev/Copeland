using System.Collections.Immutable;

namespace Aurelian.Musica;

public sealed record Voicing(int Low, int High, int Voices = 3, int MaxGap = 12)
{
    /// <summary>Pin individual changes by zero-based index. The same musical constraints apply.</summary>
    public ImmutableSortedDictionary<int, ImmutableArray<int>>? Fixed { get; init; }

    public Voicing Pin(int change, params int[] pitches)
    {
        var pins = Fixed ?? ImmutableSortedDictionary<int, ImmutableArray<int>>.Empty;
        return this with { Fixed = pins.SetItem(change, [.. pitches]) };
    }
}

public sealed record VoicedChord(int Slot, ImmutableArray<int> Pitches);

/// <summary>Shortest path through ordered, complete chord voicings. Equal costs keep the first, lowest candidate.</summary>
public static class VoiceLeading
{
    public static ImmutableArray<VoicedChord> Plan(ImmutableArray<HarmonicSlot> harmony, Voicing range, string? part = null)
    {
        if (harmony.IsDefaultOrEmpty || range.Low < 0 || range.High > 127 || range.Low >= range.High
            || range.Voices is < 3 or > 4 || range.MaxGap is < 1 or > 12
            || range.Fixed?.Keys.Any(index => index < 0 || index >= harmony.Length) == true)
        {
            throw new MusicDiagnosticException("MUS1302", "Invalid register, voice count, spacing or pin index.", part);
        }

        var path = new List<Node[]>();
        Node[] previous = [];
        foreach (var slot in harmony)
        {
            var layer = new List<Node>();
            foreach (var pitches in Candidates(slot, range))
            {
                int best = -1;
                long cost = previous.Length == 0 ? 0 : long.MaxValue;
                for (int i = 0; i < previous.Length; i++)
                {
                    long proposed = previous[i].Cost + Motion(previous[i].Pitches, pitches);
                    if (proposed < cost)
                    {
                        cost = proposed;
                        best = i;
                    }
                }
                int center = Math.Abs(pitches[0] + pitches[^1] - range.Low - range.High);
                layer.Add(new Node(pitches, cost + center, best));
            }
            if (layer.Count == 0)
            {
                throw new MusicDiagnosticException("MUS1303",
                    $"No complete voicing for change {slot.Index} in {range.Low}..{range.High}. Check inversion, pin and spacing.",
                    part, slot.Position.Bar);
            }
            previous = layer.ToArray();
            path.Add(previous);
        }

        int winner = 0;
        for (int i = 1; i < previous.Length; i++)
        {
            if (previous[i].Cost < previous[winner].Cost)
            {
                winner = i;
            }
        }
        var result = new VoicedChord[harmony.Length];
        for (int index = result.Length - 1; index >= 0; index--)
        {
            Node node = path[index][winner];
            result[index] = new VoicedChord(index, node.Pitches);
            winner = node.Parent;
        }
        return [.. result];
    }

    private sealed record Node(ImmutableArray<int> Pitches, long Cost, int Parent);

    private static int Motion(ImmutableArray<int> from, ImmutableArray<int> to)
    {
        int cost = 0;
        for (int i = 0; i < from.Length; i++)
        {
            int movement = Math.Abs(to[i] - from[i]);
            // Prefer common tones and distribute motion instead of leaping in one voice.
            if (movement > 0)
            {
                cost += 4 + movement * movement;
            }
            for (int j = 0; j < i; j++)
            {
                int interval = (to[i] - to[j]) % 12;
                if (movement > 0 && interval is 0 or 7 && (from[i] - from[j]) % 12 == interval
                    && Math.Sign(to[j] - from[j]) == Math.Sign(to[i] - from[i]))
                {
                    cost += 18;
                }
            }
        }
        return cost;
    }

    private static List<ImmutableArray<int>> Candidates(HarmonicSlot slot, Voicing range)
    {
        var candidates = new List<ImmutableArray<int>>();
        int[] pitches = new int[range.Voices];
        ImmutableArray<int> pin = default;
        bool pinned = range.Fixed?.TryGetValue(slot.Index, out pin) == true;
        if (pinned && (pin.IsDefault || pin.Length != pitches.Length))
        {
            return candidates;
        }
        Search(0, range.Low, range.High, 0);
        return candidates;

        void Search(int voice, int low, int high, int used)
        {
            for (int pitch = low; pitch <= high; pitch++)
            {
                if (pinned && pin[voice] != pitch)
                {
                    continue;
                }
                int member = slot.PitchClasses.IndexOf(pitch % 12);
                if (member < 0 || voice == 0 && slot.Symbol.Inversion is int bass && member != bass)
                {
                    continue;
                }
                int mask = used | (1 << member);
                pitches[voice] = pitch;
                if (voice + 1 < pitches.Length)
                {
                    Search(voice + 1, pitch + 1, Math.Min(range.High, pitch + range.MaxGap), mask);
                }
                else if (mask == (1 << slot.PitchClasses.Length) - 1)
                {
                    candidates.Add([.. pitches]);
                }
            }
        }
    }
}
