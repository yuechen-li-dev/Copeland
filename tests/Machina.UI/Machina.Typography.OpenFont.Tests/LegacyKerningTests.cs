using System.Buffers.Binary;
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
        Typeface typeface = ReadLegacyKerning(
        [
            0, 1,
            0, 20, 1, 1, 6, 0, 0, 5, 9, 0xffec,
        ]);

        Assert.Equal((short)-20, typeface.GetKernDistance(5, 9));
        Assert.Equal((short)0, typeface.GetKernDistance(9, 5));
    }

    [Fact]
    public void HorizontalSubtablesAddAndOnlyMatchingOverridesReplaceTheDistance()
    {
        Typeface typeface = ReadLegacyKerning(
        [
            0, 4,
            0, 20, 1, 1, 6, 0, 0, 5, 9, 0xffec, // -20 for (5, 9)
            0, 26, 1, 2, 12, 1, 0, 5, 9, 0xfff6, 7, 9, 6, // -10 and +6
            0, 20, 9, 1, 6, 0, 0, 7, 9, 4, // Replace (7, 9) with +4
            0, 20, 9, 1, 6, 0, 0, 7, 9, 0, // A matching zero also overrides
        ]);

        Assert.Equal((short)-30, typeface.GetKernDistance(5, 9));
        Assert.Equal((short)0, typeface.GetKernDistance(7, 9));
    }

    [Fact]
    public void UnsupportedSubtablesAreSkippedBeforeLaterHorizontalKerning()
    {
        Typeface typeface = ReadLegacyKerning(
        [
            0, 5,
            0, 28, 0x0201, 2, 14, 20, 26, 5, 1, 26, 9, 1, 0, 0, // Class-based format 2
            0, 20, 0, 1, 6, 0, 0, 5, 9, 300, // Vertical
            0, 20, 5, 1, 6, 0, 0, 5, 9, 200, // Cross-stream
            0, 20, 3, 1, 6, 0, 0, 5, 9, 100, // Minimum spacing
            0, 20, 1, 1, 6, 0, 0, 5, 9, 0xffec,
        ]);

        Assert.Equal((short)-20, typeface.GetKernDistance(5, 9));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OversizedSingleFormatZeroUsesTheDirectoryLength(bool cappedLength)
    {
        const int pairCount = 11000;
        const int subtableBytes = 14 + pairCount * 6;
        var words = new ushort[2 + subtableBytes / 2];
        words[1] = 1;
        words[3] = cappedLength ? ushort.MaxValue : unchecked((ushort)subtableBytes);
        words[4] = 1;
        words[5] = pairCount;
        words[6] = 49152;
        words[7] = 13;
        words[8] = pairCount * 6 - 49152;
        for (int i = 0; i < pairCount; i++)
        {
            int pair = 9 + i * 3;
            words[pair] = 5;
            words[pair + 1] = (ushort)(i + 1);
            words[pair + 2] = 0xffec;
        }

        Typeface typeface = ReadLegacyKerning(words);

        Assert.Equal((short)-20, typeface.GetKernDistance(5, pairCount));
    }

    private static Typeface ReadLegacyKerning(ushort[] words)
    {
        byte[] bytes = new byte[words.Length * sizeof(ushort)];
        for (int i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * sizeof(ushort)), words[i]);
        }

        using var reader = new ByteOrderSwappingBinaryReader(new MemoryStream(bytes));
        var table = new Kern { Header = new TableHeader("kern", 0, 0, (uint)bytes.Length) };
        table.LoadDataFrom(reader);
        return new Typeface { KernTable = table };
    }
}
