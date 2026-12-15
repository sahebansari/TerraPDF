using System.Text;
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

    [Theory]
    [InlineData("నమస్కారం")]
    [InlineData("ఆంధ్రప్రదేశ్")]
    [InlineData("విద్యార్థి")]
    [InlineData("స్త్రీలక్ష్మి")]
    [InlineData("క్కృష్ణౌ")]
    public void DrawnPenMovementMatchesTheMeasuredWidth(string word)
    {
        // Sum what the PDF does to the pen: glyph advances, less the TJ adjustments.
        string pdf = Draw(word);
        string shown = pdf[pdf.IndexOf(">> BDC\n", StringComparison.Ordinal)..pdf.IndexOf("EMC\n", StringComparison.Ordinal)];
        double width = 0;
        foreach (System.Text.RegularExpressions.Match operators in
                 System.Text.RegularExpressions.Regex.Matches(shown, @"^(\[.*\] TJ|<[0-9A-F]*> Tj)$",
                     System.Text.RegularExpressions.RegexOptions.Multiline))
        {
            foreach (System.Text.RegularExpressions.Match part in
                     System.Text.RegularExpressions.Regex.Matches(operators.Value, @"<([0-9A-F]*)>|-?\d+(\.\d+)?"))
            {
                if (part.Value[0] != '<')
                {
                    width -= double.Parse(part.Value, System.Globalization.CultureInfo.InvariantCulture);
                    continue;
                }
                foreach (string code in part.Groups[1].Value.Chunk(4).Select(c => new string(c)))
                    width += Font.Font.GetAdvanceWidthInEm(Convert.ToUInt16(code, 16));
            }
        }

        // Each TJ number is rounded to two decimals.
        Assert.Equal(Font.MeasureWidth(word, 1000), width, 0.2);
    }

    [Fact]
    public void PositioningMovesGlyphsInTheTeluguFont()
    {
        string[] words = ["నమస్కారం", "ఆంధ్రప్రదేశ్", "విద్యార్థి", "స్త్రీలక్ష్మి", "క్కృష్ణౌ"];

        Assert.Contains(words.SelectMany(w => Font.ShapeGlyphs(w)),
            g => g.XOffset != 0 || g.YOffset != 0 || g.AdvanceAdjust != 0);
    }

    [Fact]
    public void DrawnPdfUsesTheShapedGlyph()
    {
        Assert.Contains("<00D2> Tj", Draw("క్షి"), StringComparison.Ordinal);
    }

    [Fact]
    public void ShapedTextCarriesItsSourceAsActualText()
    {
        Assert.Contains("/Span << /ActualText <FEFF0C150C4D0C370C3F> >> BDC\n<00D2> Tj\nEMC\n",
            Draw("క్షి"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("క్షి", "క్షి")]
    [InlineData("abc-క్షి-def", "క్షి")]
    [InlineData("క్\u200Cష,స్త్రీ", "క్\u200Cష|స్త్రీ")]
    [InlineData("abc", "")]
    public void ActualTextCoversExactlyTheTeluguRuns(string text, string runs)
    {
        string pdf = Draw(text);
        var spans = System.Text.RegularExpressions.Regex.Matches(pdf, "/ActualText <FEFF([0-9A-F]*)>");

        Assert.Equal(runs, string.Join('|', spans.Select(match => Encoding.BigEndianUnicode.GetString(
            Convert.FromHexString(match.Groups[1].Value)))));
        Assert.Equal(spans.Count, System.Text.RegularExpressions.Regex.Count(pdf, "\nEMC\n"));
    }

    private static string Draw(string text) => PdfTestUtils.InflatedText(
        Document.Create(document => document.Page(page =>
        {
            page.DefaultTextStyle(style => style.FontFamily(Family));
            page.Content().Text(text);
        })).PublishPdf());
}
