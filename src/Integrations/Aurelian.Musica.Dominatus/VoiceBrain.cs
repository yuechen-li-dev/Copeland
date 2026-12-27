using Dominatus.Core.Nodes;
using Dominatus.OptFlow;

namespace Aurelian.Musica.Counterpoint;

internal enum Choice { First, Second, Third, Fourth, Fifth, Sixth, Seventh, Eighth }

internal sealed partial class VoiceBrain : DominatusAgent<Observation, Choice>
{
    [DominatusState("Musica.Voice.Listen", Root = true)]
    private IEnumerator<AiStep> Listen()
    {
        yield return Decide(
            Option(Choice.First, obs => obs.Utility(0)),
            Option(Choice.Second, obs => obs.Utility(1)),
            Option(Choice.Third, obs => obs.Utility(2)),
            Option(Choice.Fourth, obs => obs.Utility(3)),
            Option(Choice.Fifth, obs => obs.Utility(4)),
            Option(Choice.Sixth, obs => obs.Utility(5)),
            Option(Choice.Seventh, obs => obs.Utility(6)),
            Option(Choice.Eighth, obs => obs.Utility(7)));
    }
}

internal sealed record Observation(int[] Options, HarmonicSlot Chord, int Target,
    int? Previous, int LastMove, int? Partner, int? PreviousPartner)
{
    public float Utility(int index)
    {
        if (index >= Options.Length)
        {
            return 0;
        }

        int pitch = Options[index];
        int move = pitch - (Previous ?? pitch);
        int distance = Math.Abs(move);
        int score = 160 - 6 * Math.Abs(Target - pitch);
        if (Previous.HasValue)
        {
            score += distance switch
            {
                0 => -23,
                1 or 2 => 16,
                3 or 4 => 5,
                _ => -5 * (distance - 4) - 9 * Math.Max(0, distance - 7)
            };
            if (Math.Abs(LastMove) >= 5 && Math.Sign(move) == -Math.Sign(LastMove) && distance <= 3)
            {
                score += 13;
            }
            if (!Chord.PitchClasses.Contains(pitch % 12))
            {
                // Prefer a passing note continuing the line over a little turn back.
                score += Math.Sign(move) == Math.Sign(LastMove) ? 10 : 3;
            }
        }

        if (Partner is int other)
        {
            int interval = Math.Abs(pitch - other) % 12;
            score += interval switch
            {
                3 or 4 or 8 or 9 => 14,
                7 => 5,
                5 => 2,
                0 => -11,
                1 or 11 => -38,
                _ => -14
            };
            if (PreviousPartner is int prior && Previous is int own && prior != other && move != 0)
            {
                if (Math.Sign(move) != Math.Sign(other - prior))
                {
                    score += 18;
                }
                else if (interval is 0 or 7 && Math.Abs(own - prior) % 12 == interval)
                {
                    score -= 55;
                }
            }
        }
        return Math.Clamp(score, 1, 255) / 255f;
    }
}
