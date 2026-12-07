using Typography.OpenFont.Tables;
using Xunit;

namespace Machina.Typography.OpenFont.Tests;

public sealed class FontMappingTests
{
    [Fact]
    public void IndexedCmapAppliesDeltaAndPreservesMissingGlyphs()
    {
        // One indexed segment, one direct segment, and the format 4 terminator.
        var cmap = new CharMapFormat4(
            [0x41, 0x61, 0xffff],
            [0x43, 0x61, 0xffff],
            [0xfffd, 1, 1],
            [6, 0, 0],
            [20, 0, 2]);

        Assert.Equal((ushort)17, cmap.GetGlyphIndex('A'));
        Assert.Equal((ushort)0, cmap.GetGlyphIndex('B'));
        Assert.Equal(ushort.MaxValue, cmap.GetGlyphIndex('C'));
        Assert.Equal((ushort)98, cmap.GetGlyphIndex('a'));
        Assert.Equal((ushort)0, cmap.GetGlyphIndex('D'));
    }

    [Fact]
    public void FormatOneGlyphClassesUseIndicesRelativeToTheFirstGlyph()
    {
        var classes = new ClassDefTable { Format = 1, startGlyph = 120, classValueArray = [0, 2, 3] };

        Assert.Equal(-1, classes.GetClassValue(119));
        Assert.Equal(0, classes.GetClassValue(120));
        Assert.Equal(2, classes.GetClassValue(121));
        Assert.Equal(3, classes.GetClassValue(122));
        Assert.Equal(-1, classes.GetClassValue(123));
    }

    [Fact]
    public void FormatTwoGlyphClassesResolveBothRangeEndpointsAndGaps()
    {
        var classes = new ClassDefTable { Format = 2, records = [new(8, 10, 1), new(120, 124, 2)] };

        Assert.Equal(-1, classes.GetClassValue(7));
        Assert.Equal(1, classes.GetClassValue(8));
        Assert.Equal(1, classes.GetClassValue(10));
        Assert.Equal(-1, classes.GetClassValue(119));
        Assert.Equal(2, classes.GetClassValue(120));
        Assert.Equal(2, classes.GetClassValue(124));
        Assert.Equal(-1, classes.GetClassValue(125));
    }
}
