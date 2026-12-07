using Machina.Fonts.Generation;
using Machina.Fonts.Generation.Typography;
using Typography.OpenFont;
using Xunit;

namespace Machina.Fonts.Tests.Generation.Typography;

public sealed class TypographyGlyphPairAdjustmentSourceTests
{
    private static readonly GlyphOutlineLoadOptions NormalizedOptions = new(32, 0, GlyphHintingMode.None, normalizeToEm: true);

    [Fact]
    public void FixtureFont_ExistsAndHasLicense()
    {
        Assert.True(File.Exists(TypographyKerningFixtureFont.FontPath));
        Assert.True(File.Exists(TypographyKerningFixtureFont.LicensePath));
    }

    [Fact]
    public async Task TypographyGlyphOutlineSource_AdvanceAndBearing_AreStableForFixtureGlyphs()
    {
        TypographyGlyphOutlineSource source = TypographyFixtureFont.CreateSource();

        GlyphOutlineLoadResult upperA = await source.LoadGlyphOutlineAsync(
            TypographyFixtureFont.Face,
            'A',
            NormalizedOptions);
        GlyphOutlineLoadResult lowerA = await source.LoadGlyphOutlineAsync(
            TypographyFixtureFont.Face,
            'a',
            NormalizedOptions);

        Assert.True(upperA.Success);
        Assert.True(lowerA.Success);
        Assert.NotNull(upperA.Metrics);
        Assert.NotNull(lowerA.Metrics);
        AssertClose(19.584, upperA.Metrics.Advance);
        AssertClose(0.48, upperA.Metrics.BearingX);
        AssertClose(22.4, upperA.Metrics.BearingY);
        AssertClose(19.584, lowerA.Metrics.Advance);
        AssertClose(1.504, lowerA.Metrics.BearingX);
        AssertClose(16.32, lowerA.Metrics.BearingY);
    }

    [Fact]
    public async Task TypographyPairAdjustmentSource_ReturnsExpectedAdjustmentForKnownPair()
    {
        TypographyGlyphOutlineSource source = TypographyKerningFixtureFont.CreateSource();
        GlyphKey left = GlyphKey.FromChar(TypographyKerningFixtureFont.Face, 'A', 32);
        GlyphKey right = GlyphKey.FromChar(TypographyKerningFixtureFont.Face, 'V', 32);

        GlyphPairAdjustment? adjustment = await source.GetPairAdjustmentAsync(left, right);

        Assert.NotNull(adjustment);
        Assert.True(adjustment!.AdvanceX < 0d);
        Assert.InRange(adjustment.AdvanceX, -3d, -2d);
        Assert.Equal(0d, adjustment.AdvanceY);
    }

    [Fact]
    public async Task TypographyPairAdjustmentSource_ReturnsNoAdjustmentForSpaceMonoKnownPair()
    {
        TypographyGlyphOutlineSource source = TypographyFixtureFont.CreateSource();
        GlyphKey left = GlyphKey.FromChar(TypographyFixtureFont.Face, 'A', 32);
        GlyphKey right = GlyphKey.FromChar(TypographyFixtureFont.Face, 'V', 32);

        GlyphPairAdjustment? adjustment = await source.GetPairAdjustmentAsync(left, right);

        Assert.Null(adjustment);
    }

    [Fact]
    public async Task PairAdjustmentUsesOnlyTheDefaultLatinKernFeature()
    {
        using var fixture = new TypographyKerningSelectionFixture();
        var face = new FontFaceId("kerning-selection");
        var source = new TypographyGlyphOutlineSource(new Dictionary<FontFaceId, TypographyFontFaceSource>
        {
            [face] = new(face, fixture.FontPath),
        });

        GlyphPairAdjustment? adjustment = await source.GetPairAdjustmentAsync(
            GlyphKey.FromChar(face, 'A', 1000), GlyphKey.FromChar(face, 'V', 1000));

        Assert.NotNull(adjustment);
        Assert.Equal(-70d, adjustment.AdvanceX);
    }

    [Theory]
    [InlineData("latn", "TRK ", 'A', -90d)]
    [InlineData("latn", "ENG ", 'A', -70d)]
    [InlineData("latn", "DEU ", 'A', -15d)]
    [InlineData("cyrl", null, 'A', -15d)]
    [InlineData("grek", null, 'A', -20d)]
    [InlineData("latn", "DEU ", 'W', -50d)]
    [InlineData("latn", "TRK ", 'W', null)]
    public async Task PairAdjustmentResolvesScriptLanguageAndLegacyFallback(
        string script, string? language, char left, double? expectedAdvance)
    {
        using var fixture = new TypographyKerningSelectionFixture();
        var face = new FontFaceId("kerning-selection");
        var source = new TypographyGlyphOutlineSource(new Dictionary<FontFaceId, TypographyFontFaceSource>
        {
            [face] = new(face, fixture.FontPath, script, language),
        });

        GlyphPairAdjustment? adjustment = await source.GetPairAdjustmentAsync(
            GlyphKey.FromChar(face, left, 1000), GlyphKey.FromChar(face, 'V', 1000));

        Assert.Equal(expectedAdvance, adjustment?.AdvanceX);
    }

    [Fact]
    public void ActiveLookupsAreDeduplicatedAndFollowTheFontsLookupOrder()
    {
        using var fixture = new TypographyKerningSelectionFixture();
        using FileStream stream = File.OpenRead(fixture.FontPath);
        var positioning = new OpenFontReader().Read(stream).GPOSTable;

        var lookups = positioning.GetKerningLookups(0x6c61746e); // latn

        Assert.Collection(lookups,
            first => Assert.Same(positioning.LookupList[1], first),
            second => Assert.Same(positioning.LookupList[2], second));
    }

    private static void AssertClose(double expected, double actual)
    {
        Assert.InRange(actual, expected - 0.0001, expected + 0.0001);
    }
}
