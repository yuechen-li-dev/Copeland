using System.Numerics;

namespace Aurelian.Musica;

/// <summary>Exact, nonnegative quarter-note units. The default value is zero beats.</summary>
public readonly record struct Duration : IComparable<Duration>
{
    private readonly long denominatorMinusOne;

    public Duration(long numerator, long denominator = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);
        long divisor = (long)BigInteger.GreatestCommonDivisor(numerator, denominator);
        Numerator = numerator / divisor;
        denominatorMinusOne = denominator / divisor - 1;
    }

    public long Numerator { get; }
    public long Denominator => denominatorMinusOne + 1;

    public static Duration Whole => new(4);
    public static Duration Half => new(2);
    public static Duration Quarter => new(1);
    public static Duration Eighth => new(1, 2);
    public static Duration Sixteenth => new(1, 4);
    public Duration Dotted() => this * 3 / 2;
    public Duration Triplet() => this * 2 / 3;
    public double ToBeats() => (double)Numerator / Denominator;

    public static implicit operator Duration(int beats) => new(beats);

    public static Duration operator +(Duration a, Duration b)
    {
        long gcd = (long)BigInteger.GreatestCommonDivisor(a.Denominator, b.Denominator);
        checked
        {
            return new Duration(a.Numerator * (b.Denominator / gcd) + b.Numerator * (a.Denominator / gcd),
                a.Denominator * (b.Denominator / gcd));
        }
    }

    public static Duration operator *(Duration duration, int factor) =>
        new(checked(duration.Numerator * factor), duration.Denominator);

    public static Duration operator *(Duration a, Duration b)
    {
        long left = (long)BigInteger.GreatestCommonDivisor(a.Numerator, b.Denominator);
        long right = (long)BigInteger.GreatestCommonDivisor(b.Numerator, a.Denominator);
        checked
        {
            return new Duration((a.Numerator / left) * (b.Numerator / right),
                (a.Denominator / right) * (b.Denominator / left));
        }
    }

    public static Duration operator -(Duration a, Duration b)
    {
        long gcd = (long)BigInteger.GreatestCommonDivisor(a.Denominator, b.Denominator);
        checked
        {
            return new Duration(a.Numerator * (b.Denominator / gcd) - b.Numerator * (a.Denominator / gcd),
                a.Denominator * (b.Denominator / gcd));
        }
    }

    public static Duration operator /(Duration duration, int divisor) =>
        new(duration.Numerator, checked(duration.Denominator * divisor));

    public int CompareTo(Duration other) =>
        ((Int128)Numerator * other.Denominator).CompareTo((Int128)other.Numerator * Denominator);

    public static bool operator <(Duration a, Duration b) => a.CompareTo(b) < 0;
    public static bool operator >(Duration a, Duration b) => a.CompareTo(b) > 0;
    public static bool operator <=(Duration a, Duration b) => a.CompareTo(b) <= 0;
    public static bool operator >=(Duration a, Duration b) => a.CompareTo(b) >= 0;

    public override string ToString() => Denominator == 1 ? Numerator.ToString() : $"{Numerator}/{Denominator}";
}

public readonly record struct Meter(int Count, int Unit)
{
    public static Meter ThreeFour => new(3, 4);
    public static Meter FourFour => new(4, 4);
    public Duration BarLength => new(4L * Count, Unit);
    internal bool IsValid => Count is >= 1 and <= 255 && Unit is 1 or 2 or 4 or 8 or 16 or 32 or 64;
    public override string ToString() => $"{Count}/{Unit}";
}

/// <summary>Bars start at one, offsets at zero. Offsets use quarter-note units in every meter.</summary>
public readonly record struct Position(int Bar, Duration Offset)
{
    public Duration FromStart(Meter meter) => meter.BarLength * (Bar - 1) + Offset;
}
