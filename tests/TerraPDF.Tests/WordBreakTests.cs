using TerraPDF.Core;
using TerraPDF.Drawing;
using TerraPDF.Elements;
using TerraPDF.Helpers;
using Xunit;

namespace TerraPDF.Tests;

/// <summary>
/// Tests wrapping words wider than the available width, including text elements
/// that are too wide to fit on a line by themselves.
/// </summary>
public sealed class WordBreakTests
{
    private const string TeluguFont = "WordBreakTests-NotoSansTelugu";
    private const string DevanagariFont = "WordBreakTests-NotoSansDevanagari";
    private const string LatinFont = "WordBreakTests-Lato";

    static WordBreakTests()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "TestAssets", "Fonts");
        FontFamily.Register(TeluguFont, Path.Combine(path, "NotoSansTelugu-Regular.ttf"));
        FontFamily.Register(DevanagariFont, Path.Combine(path, "NotoSansDevanagari-Regular.ttf"));
        FontFamily.Register(LatinFont, Path.Combine(path, "Lato-Regular.ttf"));
    }

    private static double LineWidth(TextBlock.WrappedLine line) =>
        line.Tokens.Sum(t => FontMetrics.MeasureWidth(
            t.Text, t.Style.Size ?? 12, PdfFonts.Resolve(t.Style.Family),
            t.Style.IsBold ?? false, t.Style.IsItalic ?? false));

    private static string Concatenate(IEnumerable<TextBlock.WrappedLine> lines) =>
        string.Concat(lines.SelectMany(l => l.Tokens).Select(t => t.Text));

    [Fact]
    public void OversizedWordIsBrokenAcrossLines()
    {
        const string word = "Supercalifragilisticexpialidocious";
        const double width = 50;

        var block = new TextBlock(word);
        var (lines, _, _) = block.LayoutLines(width, null, 1);

        Assert.True(lines.Count > 1, "A word wider than the line must span multiple lines.");
        Assert.All(lines, l => Assert.True(LineWidth(l) <= width,
            $"Line \"{Concatenate([l])}\" is {LineWidth(l):F2}pt wide, exceeding {width}pt."));
        Assert.Equal(word, Concatenate(lines));
    }

    [Fact]
    public void FollowingWordPacksAfterLastFragment()
    {
        // The trailing short word must not be forced onto its own line when it
        // fits after the oversized word's final fragment.
        const string text  = "Aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa on";
        const double width = 100;

        var block = new TextBlock(text);
        var (lines, _, _) = block.LayoutLines(width, null, 1);

        Assert.All(lines, l => Assert.True(LineWidth(l) <= width));
        Assert.Contains("on", lines[^1].Tokens[^1].Text);
        Assert.True(lines[^1].Tokens.Count > 1,
            "The short trailing word should share a line with the last fragment.");
    }

    [Fact]
    public void MeasureNeverExceedsAvailableWidth()
    {
        const double width = 60;
        var block = new TextBlock("Donaudampfschifffahrtsgesellschaftskapitän short words");
        var size = block.Measure(width, 800);

        Assert.True(size.Width <= width,
            $"Measured width {size.Width:F2}pt exceeds the available {width}pt.");
    }

    [Fact]
    public void WidthNarrowerThanOneGlyphStillMakesProgress()
    {
        // Each fragment must carry at least one character, so a pathologically
        // narrow line yields one character per line rather than looping forever.
        const string word = "abcdef";

        var block = new TextBlock(word);
        var (lines, _, _) = block.LayoutLines(1, null, 1);

        Assert.Equal(word.Length, lines.Count);
        Assert.Equal(word, Concatenate(lines));
    }

    [Fact]
    public void NormalWrappingKeepsWholeWords()
    {
        var block = new TextBlock("alpha beta gamma delta epsilon");
        var (lines, _, _) = block.LayoutLines(80, null, 1);

        var words = lines.SelectMany(l => l.Tokens)
                         .Where(t => !string.IsNullOrWhiteSpace(t.Text))
                         .Select(t => t.Text);
        Assert.Equal(["alpha", "beta", "gamma", "delta", "epsilon"], words);
    }

    [Fact]
    public void NarrowTableCellEmitsTeluguConjunctAndVowelSignTogether()
    {
        // The original wrapper split the nominal 32.11 pt glyph sequence onto
        // two lines in a 20 pt cell. Compare against the unsplit PDF text run.
        string unsplit = Assert.Single(CellTextOperators(TeluguFont, "క్షి", 400));
        Assert.Equal(unsplit, Assert.Single(CellTextOperators(TeluguFont, "క్షి", 20)));
    }

    [Theory]
    [InlineData("క్షి\nక్షి")]
    [InlineData("క్\u200Dషి\nక")]
    [InlineData("క్\u0301షి\nక")]
    [InlineData("క్\U000E0100షి\nక")]
    [InlineData("క్\u200C\nషి")]
    [InlineData("అ్\nషి")]
    public void TeluguWrapsOnlyBetweenTextElements(string expectedLines)
    {
        Assert.Equal(CellTextOperators(TeluguFont, expectedLines, 400),
            CellTextOperators(TeluguFont, expectedLines.Replace("\n", string.Empty, StringComparison.Ordinal), 1));
    }

    [Fact]
    public void WrappedUnshapedFragmentRetainsItsExactScalarAdvance()
    {
        const double fontSize = 10.5;
        const string cluster = "कां";
        string firstLine = string.Concat(Enumerable.Repeat(cluster, 5));
        var style = new TextStyle().FontFamily(DevanagariFont).FontSize(fontSize);
        var font = PdfFonts.ResolveFont(DevanagariFont, false, false).Custom!;
        double exactWidth = font.MeasureWidth(firstLine, fontSize);
        double clusterWidth = font.MeasureWidth(cluster, fontSize);
        Assert.NotEqual(exactWidth, clusterWidth + clusterWidth + clusterWidth + clusterWidth + clusterWidth);

        var (lines, _, _) = new TextBlock(firstLine + cluster).LayoutLines(exactWidth, style, 1);

        Assert.Equal(2, lines.Count);
        var first = Assert.Single(lines[0].Tokens);
        Assert.Equal(firstLine, first.Text);
        Assert.Equal(exactWidth, first.Width);
    }

    [Fact]
    public void NarrowCellKeepsHindiConjunctWithItsPrebaseVowel()
    {
        string cluster = Assert.Single(CellTextOperators(DevanagariFont, "क्षि", 400));
        Assert.Equal([cluster, cluster], CellTextOperators(DevanagariFont, "क्षिक्षि", 20));
    }

    [Fact]
    public void DevanagariWrapsAtTheAdvanceOfTheShapedConjunct()
    {
        // Three shaped conjuncts are too wide. Two fit together at this width
        // and are emitted as two GSUB glyphs on the first line.
        var font = PdfFonts.ResolveFont(DevanagariFont, false, false).Custom!;
        double width = font.MeasureWidth("क्षक्ष", 26) + 0.01;
        Assert.Equal(CellTextOperators(DevanagariFont, "क्षक्ष\nक्ष", 400),
            CellTextOperators(DevanagariFont, "क्षक्षक्ष", width));
    }

    [Theory]
    [InlineData("e\u0301", 8)]
    [InlineData("s\u0326", 8)]
    [InlineData("\u03B9\u0308\u0301", 6)]
    public void NarrowCellKeepsDecomposedAccentWithItsBase(string text, double width)
    {
        string unsplit = Assert.Single(CellTextOperators(LatinFont, text, 400));
        Assert.Equal(unsplit, Assert.Single(CellTextOperators(LatinFont, text, width)));
    }

    [Fact]
    public void PreservesCombiningMarksAndSupplementaryScalars()
    {
        const string expectedLines = "a\u0301\n\U0001F600\nb";
        Assert.Equal(CellTextOperators(LatinFont, expectedLines, 400),
            CellTextOperators(LatinFont, "a\u0301\U0001F600b", 1));
    }

    private static string[] CellTextOperators(string font, string text, double width)
    {
        byte[] pdf = Document.Create(document => document.Page(page =>
        {
            page.Size(PageSize.A4);
            page.Margin(36);
            page.DefaultTextStyle(s => s.FontFamily(font).FontSize(26));
            page.Content().Table(table =>
            {
                table.ColumnsDefinition(columns => columns.ConstantColumn(width));
                table.Row(row => row.Cell().Text(text));
            });
        })).PublishPdf();

        return PdfTestUtils.InflatedText(pdf).Split('\n')
            .Where(line => line.StartsWith('<') && line.EndsWith(" Tj", StringComparison.Ordinal)).ToArray();
    }
}
