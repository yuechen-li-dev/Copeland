using Typography.OpenFont;
using Typography.OpenFont.Tables;

namespace Machina.Fonts.Generation.Typography;

internal sealed class TypographyGlyphPairAdjustmentEvaluator
{
    private readonly Typeface typeface;
    private readonly GPOS.LookupTable[] pairLookups;
    private readonly bool useLegacyKerning;

    public TypographyGlyphPairAdjustmentEvaluator(Typeface typeface, TypographyFontFaceSource source)
    {
        this.typeface = typeface;
        IReadOnlyList<GPOS.LookupTable> activeLookups =
            typeface.GPOSTable?.GetKerningLookups(source.ScriptTagValue, source.LanguageTagValue) ?? [];
        useLegacyKerning = activeLookups.Count == 0;
        pairLookups = activeLookups.Where(lookup => lookup.HasPairPositioning).ToArray();
    }

    public GlyphPairAdjustment? Evaluate(GlyphKey left, GlyphKey right)
    {
        if (left.Face != right.Face
            || left.EmSize != right.EmSize
            || left.Weight != right.Weight
            || left.Slant != right.Slant)
        {
            return null;
        }

        ushort leftGlyphIndex = typeface.GetGlyphIndex(left.Codepoint);
        ushort rightGlyphIndex = typeface.GetGlyphIndex(right.Codepoint);
        if (leftGlyphIndex == 0 || rightGlyphIndex == 0)
        {
            return null;
        }

        double scale = left.EmSize / typeface.UnitsPerEm;
        if (!double.IsFinite(scale) || scale <= 0d)
        {
            return null;
        }

        if (useLegacyKerning)
        {
            short distance = typeface.GetKernDistance(leftGlyphIndex, rightGlyphIndex);
            return CreateAdjustment(scale, distance, 0);
        }

        if (pairLookups.Length == 0)
        {
            return null;
        }

        PairProbeGlyphPositions probe = new(leftGlyphIndex, rightGlyphIndex);
        foreach (GPOS.LookupTable lookup in pairLookups)
        {
            lookup.DoGlyphPosition(probe, 0, probe.Count);
        }
        return CreateAdjustment(scale, probe.XAdvance0, probe.YAdvance0);
    }

    private static GlyphPairAdjustment? CreateAdjustment(double scale, short advanceX, short advanceY)
    {
        double scaledAdvanceX = advanceX * scale;
        double scaledAdvanceY = advanceY * scale;

        if (scaledAdvanceX == 0d && scaledAdvanceY == 0d)
        {
            return null;
        }

        return new GlyphPairAdjustment(scaledAdvanceX, scaledAdvanceY);
    }

    private sealed class PairProbeGlyphPositions : IGlyphPositions
    {
        private readonly ushort[] glyphIndices;

        public PairProbeGlyphPositions(ushort leftGlyphIndex, ushort rightGlyphIndex)
        {
            glyphIndices = [leftGlyphIndex, rightGlyphIndex];
        }

        public int Count => glyphIndices.Length;

        public short XAdvance0 { get; private set; }

        public short YAdvance0 { get; private set; }

        public void AppendGlyphAdvance(int index, short dx, short dy)
        {
            if (index == 0)
            {
                XAdvance0 += dx;
                YAdvance0 += dy;
            }
        }

        public void AppendGlyphOffset(int index, short dx, short dy)
        {
        }

        public ushort GetGlyph(int index, out short advanceWidth)
        {
            advanceWidth = index == 0 ? XAdvance0 : (short)0;
            return glyphIndices[index];
        }

        public ushort GetGlyph(
            int index,
            out ushort inputOffset,
            out short offsetX,
            out short offsetY,
            out short advanceWidth)
        {
            inputOffset = checked((ushort)index);
            offsetX = 0;
            offsetY = 0;
            advanceWidth = index == 0 ? XAdvance0 : (short)0;
            return glyphIndices[index];
        }

        public GlyphClassKind GetGlyphClassKind(int index)
        {
            return GlyphClassKind.Base;
        }

        public void GetOffset(int index, out short offsetX, out short offsetY)
        {
            offsetX = 0;
            offsetY = 0;
        }
    }
}
