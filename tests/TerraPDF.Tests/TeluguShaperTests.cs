using TerraPDF.Core;
using TerraPDF.Drawing;
using TerraPDF.Helpers;
using Xunit;

namespace TerraPDF.Tests;

/// <summary>
/// Tests for Telugu shaping on the real Noto Sans Telugu font. Expected results are
/// stated as relationships between shaped strings where possible, so they describe the
/// syllable rules rather than one font's glyph numbering.
/// </summary>
public sealed class TeluguShaperTests
{
    private const string Family = "TeluguShaperTests-NotoSansTelugu";

    static TeluguShaperTests() => FontFamily.Register(Family,
        Path.Combine(AppContext.BaseDirectory, "TestAssets", "Fonts", "NotoSansTelugu-Regular.ttf"));

    private static Drawing.TrueType.CustomFontVariant Font =>
        PdfFonts.ResolveFont(Family, false, false).Custom!;

    private static int[] Shape(string text) => [.. Font.ShapeGlyphs(text).Select(g => (int)g.GlyphId)];

    private static int Nominal(char c) => Font.Font.GetGlyphId(c);

    [Fact]
    public void ConjunctWithVowelSignMatchesHarfBuzz()
    {
        // HarfBuzz shapes క్షి to glyph 210 (reported in GitHub issue #17).
        Assert.Equal([210], Shape("క్షి"));
    }

    [Fact]
    public void SecondConsonantBecomesASubscript()
    {
        int[] glyphs = Shape("క్క");

        Assert.Equal(2, glyphs.Length);
        Assert.Equal(Nominal('క'), glyphs[0]);
        Assert.NotEqual(Nominal('క'), glyphs[1]);
    }

    [Theory]
    [InlineData("క్కి", "కి", "క్క")]
    [InlineData("క్కే", "కే", "క్క")]
    [InlineData("స్త్రీ", "సీ", "స్త్ర")]
    public void VowelSignJoinsTheBaseBeforeTheSubscripts(string syllable, string baseWithSign, string cluster)
    {
        // The base takes the sign's form; the subscripts are those of the bare cluster.
        Assert.Equal([.. Shape(baseWithSign), .. Shape(cluster)[1..]], Shape(syllable));
    }

    [Fact]
    public void VocalicRStaysAfterTheSubscript()
    {
        int[] glyphs = Shape("క్కృ");

        Assert.Equal(3, glyphs.Length);
        Assert.Equal(Shape("క్క"), glyphs[..2]);
    }

    [Fact]
    public void AiSignCombinesWithItsConsonant()
    {
        int glyph = Assert.Single(Shape("కై"));

        Assert.NotEqual(Assert.Single(Shape("కె")), glyph);
    }

    [Fact]
    public void ZeroWidthNonJoinerKeepsTheViramaForm()
    {
        Assert.Equal([.. Shape("క్"), .. Shape("ష")], Shape("క్‌ష"));
        Assert.NotEqual(Shape("క్ష"), Shape("క్‌ష"));
    }

    [Fact]
    public void ExplicitRephMovesAfterTheBase()
    {
        int[] glyphs = Shape("ర్‍క");

        Assert.Equal(2, glyphs.Length);
        Assert.Equal(Nominal('క'), glyphs[0]);
    }

    [Fact]
    public void OtherScriptsAroundTeluguKeepTheirOwnGlyphs()
    {
        Assert.Equal([Nominal('1'), Nominal(' '), 210, Nominal(' '), Nominal('2')], Shape("1 క్షి 2"));
    }

    [Theory]
    [InlineData("్")]
    [InlineData("ి")]
    [InlineData("‍")]
    [InlineData("‌‌")]
    [InlineData("క్‍")]
    [InlineData("అ్ం")]
    [InlineData("఩౿😀")]
    public void IncompleteOrUnusualSequencesAreAccepted(string text)
    {
        Assert.True(Font.MeasureWidth(text, 12) >= 0);
    }

    [Fact]
    public void WordWidthIsTheSumOfItsSyllableWidths()
    {
        string[] parts = ["న", "మ", "స్కా", "రం"];
        double syllables = parts.Sum(s => Font.MeasureWidth(s, 12));

        Assert.Equal(syllables, Font.MeasureWidth("నమస్కారం", 12), 6);
    }

    [Fact]
    public void DrawnPdfUsesTheShapedGlyph()
    {
        byte[] pdf = Document.Create(document => document.Page(page =>
        {
            page.DefaultTextStyle(style => style.FontFamily(Family));
            page.Content().Text("క్షి");
        })).PublishPdf();

        Assert.Contains("<00D2> Tj", PdfTestUtils.InflatedText(pdf), StringComparison.Ordinal);
    }
}
