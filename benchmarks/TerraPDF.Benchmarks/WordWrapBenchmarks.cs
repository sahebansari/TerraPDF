using BenchmarkDotNet.Attributes;
using TerraPDF.Elements;
using TerraPDF.Helpers;

namespace TerraPDF.Benchmarks;

/// <summary>Emergency wrapping of oversized words in narrow columns.</summary>
public class WordWrapBenchmarks
{
    private TextBlock _ascii = null!;
    private TextBlock _telugu = null!;
    private TextStyle _teluguStyle = null!;

    [GlobalSetup]
    public void Setup()
    {
        const string family = "Benchmark Noto Sans Telugu";
        string fontPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "NotoSansTelugu-Regular.ttf");
        FontFamily.Register(family, fontPath);
        _teluguStyle = new TextStyle().FontFamily(family).FontSize(26);
        _ascii = new TextBlock("ID " + string.Concat(Enumerable.Repeat("AB123-CD456", 6)) + " qty");
        _telugu = new TextBlock("ఈ " + string.Concat(Enumerable.Repeat("క్షిశ్రీవిద్యార్థి", 6)) + " మొత్తం");
    }

    /// <summary>Wraps a long identifier using the default built-in font.</summary>
    [Benchmark]
    public int Ascii() => _ascii.LayoutLines(60, null, 1).Lines.Count;

    /// <summary>Wraps Telugu conjuncts using an embedded TrueType font.</summary>
    [Benchmark]
    public int Telugu() => _telugu.LayoutLines(60, _teluguStyle, 1).Lines.Count;
}
