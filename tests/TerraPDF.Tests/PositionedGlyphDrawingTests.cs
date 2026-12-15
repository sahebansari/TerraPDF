using System.Text;
using TerraPDF.Drawing;
using TerraPDF.Drawing.TrueType;
using TerraPDF.Helpers;
using Xunit;

namespace TerraPDF.Tests;

/// <summary>
/// Tests the operators written for positioned glyphs, using made-up offsets: the Noto
/// Telugu test font never moves a glyph vertically.
/// </summary>
public sealed class PositionedGlyphDrawingTests
{
    private const string Family = "PositionedGlyphDrawingTests-NotoSansTelugu";

    [Fact]
    public void OffsetsAndAdvancesBecomeTjAdjustmentsAndTextRise()
    {
        FontFamily.Register(Family,
            Path.Combine(AppContext.BaseDirectory, "TestAssets", "Fonts", "NotoSansTelugu-Regular.ttf"));
        CustomFontVariant font = PdfFonts.ResolveFont(Family, false, false).Custom!;
        Assert.Equal(1000, font.Font.UnitsPerEm);

        var page = new PdfPage(200, 200);
        page.BeginTextObject();
        page.ShowTextAtCustomFont("క", 10, 10, 20, PdfColor.FromHex(Color.Black), font);
        page.ShowPositionedGlyphs(
        [
            new PositionedGlyph(1, 'a', AdvanceAdjust: 30),
            new PositionedGlyph(2, 'b', XOffset: -100, YOffset: 250),
            new PositionedGlyph(3, 'c'),
        ], font);
        page.EndTextObject();

        using var content = new MemoryStream();
        page.WriteContentStream(content);
        string operators = Encoding.Latin1.GetString(content.ToArray());

        // Before glyph 2 the array closes and the baseline rises 250/1000 of 20pt. The
        // 70 is 100 left for its offset less 30 right for glyph 1's wider advance.
        // Glyph 3 then undoes the offset and returns to the baseline.
        Assert.Contains("[<0001>] TJ\n5.00 Ts\n[70.00<0002>] TJ\n0.00 Ts\n[-100.00<0003>] TJ\n",
            operators, StringComparison.Ordinal);
    }
}
