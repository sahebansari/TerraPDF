using System.Globalization;
using System.Text.RegularExpressions;
using TerraPDF.Core;
using TerraPDF.Helpers;
using TerraPDF.Infra;
using Xunit;

namespace TerraPDF.Tests;

/// <summary>Regression tests for GitHub issues #9 (chained alignment) and #10 (table default style).</summary>
public sealed partial class AlignmentAndTableStyleRegressionTests
{
    [GeneratedRegex(@"([\d.\-]+) ([\d.\-]+) Td\s*\(([^)]*)\)", RegexOptions.None)]
    private static partial Regex TextPlacement();

    private static (double X, double Y) Locate(string pdf, string text)
    {
        foreach (Match m in TextPlacement().Matches(pdf))
        {
            if (m.Groups[3].Value.Contains(text, StringComparison.Ordinal))
                return (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                        double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
        }
        throw new InvalidOperationException($"'{text}' not found in content stream.");
    }

    private static string Render(Action<IContainer> content) =>
        PdfTestUtils.InflatedText(Document.Create(doc =>
            doc.Page(p =>
            {
                p.Size(PageSize.A4);
                p.Margin(0);
                content(p.Content());
            })).PublishPdf());

    private static void Cell(IContainer c, Func<IContainer, IContainer> align) =>
        c.Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.RelativeColumn(); cd.RelativeColumn(); });
            t.Row(r =>
            {
                r.Cell().Column(col =>
                {
                    for (int i = 0; i < 20; i++) col.Item().Text("Filler");
                });
                align(r.Cell()).Text("Marker");
            });
        });

    [Fact]
    public void RightThenMiddleAppliesBothAxes()
    {
        string both  = Render(c => Cell(c, x => x.AlignRight().AlignMiddle()));
        string right = Render(c => Cell(c, x => x.AlignRight()));
        string mid   = Render(c => Cell(c, x => x.AlignMiddle()));

        var b = Locate(both, "Marker");
        Assert.Equal(Locate(right, "Marker").X, b.X, 3);
        Assert.Equal(Locate(mid, "Marker").Y, b.Y, 3);
    }

    [Fact]
    public void MiddleThenRightAppliesBothAxes()
    {
        string both  = Render(c => Cell(c, x => x.AlignMiddle().AlignRight()));
        string right = Render(c => Cell(c, x => x.AlignRight()));
        string mid   = Render(c => Cell(c, x => x.AlignMiddle()));

        var b = Locate(both, "Marker");
        Assert.Equal(Locate(right, "Marker").X, b.X, 3);
        Assert.Equal(Locate(mid, "Marker").Y, b.Y, 3);
    }

    [Fact]
    public void TableAfterDefaultTextStyleDoesNotOverlapFollowingContent()
    {
        byte[] bytes = Document.Create(doc =>
            doc.Page(p =>
            {
                p.Size(PageSize.A4);
                p.Margin(40);
                p.DefaultTextStyle(s => s.FontSize(9));
                p.Content().Column(col =>
                {
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(cd => cd.RelativeColumn());
                        for (int i = 1; i <= 6; i++) { int n = i; t.Row(r => r.Cell().Text($"Row{n}")); }
                    });
                    col.Item().Text("AfterTable");
                });
            })).PublishPdf();
        string pdf = PdfTestUtils.InflatedText(bytes);

        // Rows must be drawn with the same 9pt heights that were measured, so the last
        // row sits about one 9pt line above the following paragraph, not overlapping it.
        double gap = Locate(pdf, "Row6").Y - Locate(pdf, "AfterTable").Y;
        Assert.InRange(gap, 8, 13);
    }
}
