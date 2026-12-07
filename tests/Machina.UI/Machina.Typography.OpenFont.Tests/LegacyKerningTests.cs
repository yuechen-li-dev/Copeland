using Typography.OpenFont;
using Typography.OpenFont.Tables;
using Xunit;

namespace Machina.Typography.OpenFont.Tests;

public sealed class LegacyKerningTests
{
    [Fact]
    public void SpaceMonoWithoutLegacyTableReturnsZeroForConsecutiveSpaces()
    {
        using FileStream stream = File.OpenRead(Path.Combine(
            AppContext.BaseDirectory, "Fixtures", "Fonts", "SpaceMono-Regular.ttf"));
        Typeface typeface = new OpenFontReader().Read(stream);

        Assert.Null(typeface.KernTable);
        ushort space = typeface.GetGlyphIndex(' ');
        Assert.Equal((ushort)586, space);
        Assert.Equal((short)0, typeface.GetKernDistance(space, space));
    }

    [Fact]
    public void TableWithNoSupportedSubtablesReturnsZero()
    {
        var typeface = new Typeface { KernTable = new Kern() };

        Assert.Equal((short)0, typeface.GetKernDistance(5, 9));
    }

    [Fact]
    public void FormatZeroTableReturnsTheSignedDistanceForTheOrderedPair()
    {
        byte[] bytes =
        [
            0, 0, 0, 1,                         // Version 0, one subtable
            0, 0, 0, 20, 0, 1,                  // Version 0, 20 bytes, horizontal format 0
            0, 1, 0, 6, 0, 0, 0, 0,             // Pair count and search fields
            0, 5, 0, 9, 0xff, 0xec,              // Pair (5, 9), adjustment -20
        ];
        using var reader = new ByteOrderSwappingBinaryReader(new MemoryStream(bytes));
        var table = new Kern { Header = new TableHeader("kern", 0, 0, (uint)bytes.Length) };
        table.LoadDataFrom(reader);
        var typeface = new Typeface { KernTable = table };

        Assert.Equal((short)-20, typeface.GetKernDistance(5, 9));
        Assert.Equal((short)0, typeface.GetKernDistance(9, 5));
    }
}
