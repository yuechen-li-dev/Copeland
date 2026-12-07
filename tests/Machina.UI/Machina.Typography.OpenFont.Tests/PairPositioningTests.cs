using System.Buffers.Binary;
using Typography.OpenFont;
using Typography.OpenFont.Tables;
using Xunit;

namespace Machina.Typography.OpenFont.Tests;

public sealed class PairPositioningTests
{
    [Theory]
    [InlineData(120, 220, -30, false)]
    [InlineData(120, 221, -20, false)]
    [InlineData(121, 220, -10, false)]
    [InlineData(121, 221, -5, false)]
    [InlineData(122, 221, 0, false)]
    [InlineData(120, 220, -30, true)]
    public void ClassBasedPairsUseExplicitClassesAndDefaultClassZero(int left, int right, int advance, bool extension)
    {
        // The two covered left glyphs are 120 and 121. Only 120 and 220
        // are explicitly assigned class 1. The unlisted glyphs use class 0.
        ushort[] words =
        [
            2, 24, 4, 0, 32, 40, 2, 2,
            0xfffb, 0xfff6, 0xffec, 0xffe2,
            1, 2, 120, 121,
            1, 120, 1, 1,
            1, 220, 1, 1,
        ];
        byte[] prefix = extension ? [0, 1, 0, 2, 0, 0, 0, 8] : [];
        byte[] bytes = new byte[prefix.Length + words.Length * sizeof(ushort)];
        prefix.CopyTo(bytes, 0);
        for (int i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(prefix.Length + i * sizeof(ushort)), words[i]);
        }

        using var reader = new ByteOrderSwappingBinaryReader(new MemoryStream(bytes));
        var lookup = new GPOS.LookupTable(0, 0)
        {
            SubTables = [GPOS.LookupTable.ReadSubTable(extension ? 9 : 2, reader, 0)],
        };
        var positions = new PairPositions((ushort)left, (ushort)right);
        lookup.DoGlyphPosition(positions, 0, positions.Count);

        Assert.True(lookup.HasPairPositioning);
        Assert.Equal(advance, positions.LeftAdvance);
    }

    private sealed class PairPositions(ushort left, ushort right) : IGlyphPositions
    {
        public int Count => 2;
        public int LeftAdvance { get; private set; }

        public void AppendGlyphAdvance(int index, short dx, short dy)
        {
            if (index == 0)
            {
                LeftAdvance += dx;
            }
        }

        public GlyphClassKind GetGlyphClassKind(int index) => GlyphClassKind.Base;

        public ushort GetGlyph(int index, out short advanceWidth)
        {
            advanceWidth = 0;
            return index == 0 ? left : right;
        }

        public ushort GetGlyph(int index, out ushort inputOffset, out short offsetX, out short offsetY, out short advanceWidth)
        {
            inputOffset = (ushort)index;
            GetOffset(index, out offsetX, out offsetY);
            return GetGlyph(index, out advanceWidth);
        }

        public void AppendGlyphOffset(int index, short offsetX, short offsetY)
        {
        }

        public void GetOffset(int index, out short offsetX, out short offsetY)
        {
            offsetX = 0;
            offsetY = 0;
        }
    }
}
