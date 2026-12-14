using BenchmarkDotNet.Attributes;
using TerraPDF.Core;
using TerraPDF.Helpers;

namespace TerraPDF.Benchmarks;

/// <summary>Whole bilingual PDFs with mixed spans and oversized words.</summary>
public class BilingualDocumentBenchmarks : PdfBenchmarkBase
{
    private const string TeluguFamily = "Benchmark Noto Sans Telugu";
    private const string TeluguDescription = "ఈ క్షిశ్రీవిద్యార్థిక్షిశ్రీవిద్యార్థి మొత్తం";

    [GlobalSetup]
    public void Setup()
    {
        string fontPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "NotoSansTelugu-Regular.ttf");
        FontFamily.Register(TeluguFamily, fontPath);
    }

    [Benchmark]
    public long MixedDocument() => Publish(Document.Create(doc => doc.Page(page =>
    {
        page.Size(168, 792);
        page.Margin(24);
        page.Content().Column(column =>
        {
            column.Item().Text("Invoice").Bold();
            for (int i = 0; i < 25; i++)
            {
                column.Item().Text(text =>
                {
                    text.Span("Line item: ");
                    text.Span(TeluguDescription).FontFamily(TeluguFamily).FontSize(18);
                    text.Span(" USD 10.00");
                });
            }
        });
    })));
}
