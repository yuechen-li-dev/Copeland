namespace Copeland.TS.Mir;

public static class MirIntegerArithmetic
{
    public static MirExpression? LowerExactTruncation(MirNumericConversionExpression conversion)
    {
        if (conversion.Kind != MirNumericConversionKind.IntTruncate)
        {
            return null;
        }
        if (conversion.Operand is MirNumericConversionExpression { Kind: MirNumericConversionKind.IntToFloat } widen)
        {
            return widen.Operand;
        }
        if (conversion.Operand is MirBinaryExpression
            {
                Operator: "/",
                Left: MirNumericConversionExpression { Kind: MirNumericConversionKind.IntToFloat } numerator,
                Right: MirLiteralExpression { Value: double divisor },
            }
            && divisor >= 1.0 && divisor <= int.MaxValue && divisor == Math.Truncate(divisor)
            && int.IsPow2((int)divisor))
        {
            // Scaling a signed 32-bit integer by a positive power of two is exact in binary64.
            return new MirBinaryExpression("/", numerator.Operand, new MirLiteralExpression((int)divisor, conversion.Type), conversion.Type);
        }
        return null;
    }

    public static bool HasSafeConstantDivisor(MirBinaryExpression binary)
        // Leave zero and the signed minimum / -1 case to the runtime policy.
        => binary.Right is MirLiteralExpression { Value: int and not 0 and not -1 };
}
