using System.IO.Compression;
using TerraPDF.Core;
using TerraPDF.Drawing;
using TerraPDF.Helpers;
using Xunit;

namespace TerraPDF.Tests;

/// <summary>
/// Indexed and grayscale PNGs that pack several pixels into one byte (bit depths
/// 1, 2 and 4), as written by barcode generators and PNG optimisers.
/// </summary>
public sealed class PngBitDepthTests
{
    private const int Grayscale = 0;
    private const int Indexed = 3;
    private const int Height = 6; // more than five rows, so every row filter is used

    // Sample values that differ between neighbours and between rows.
    private static int Sample(int x, int y, int bitDepth) => (x * 5 + y * 3 + x * y) % (1 << bitDepth);

    private static byte[] MakePalette(int bitDepth)
    {
        var palette = new byte[(1 << bitDepth) * 3];
        for (int i = 0; i < 1 << bitDepth; i++)
        {
            palette[i * 3]     = (byte)(255 - i * 7);
            palette[i * 3 + 1] = (byte)(i * 11);
            palette[i * 3 + 2] = (byte)(40 + i * 3);
        }
        return palette;
    }

    /// <summary>Builds a PNG whose rows cycle through the five row filters.</summary>
    private static byte[] MakePng(int width, int colorType, int bitDepth)
    {
        using var ms = new MemoryStream();
        void WriteBE(int v) => ms.Write([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
        void Chunk(string type, byte[] data)
        {
            WriteBE(data.Length);
            ms.Write(System.Text.Encoding.ASCII.GetBytes(type));
            ms.Write(data);
            WriteBE(0); // CRC - not verified by PngDecoder
        }

        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk("IHDR", [0, 0, 0, (byte)width, 0, 0, 0, Height, (byte)bitDepth, (byte)colorType, 0, 0, 0]);
        if (colorType == Indexed) Chunk("PLTE", MakePalette(bitDepth));

        int rowBytes = (width * bitDepth + 7) / 8;
        var previous = new byte[rowBytes];
        using var scanlines = new MemoryStream();
        for (int y = 0; y < Height; y++)
        {
            var row = new byte[rowBytes];
            for (int x = 0; x < width; x++)
                row[x * bitDepth / 8] |= (byte)(Sample(x, y, bitDepth) << (8 - bitDepth - x * bitDepth % 8));

            int filter = y % 5;
            scanlines.WriteByte((byte)filter);
            for (int i = 0; i < rowBytes; i++)
            {
                int left = i > 0 ? row[i - 1] : 0, above = previous[i], upperLeft = i > 0 ? previous[i - 1] : 0;
                int predicted = filter switch
                {
                    1 => left,
                    2 => above,
                    3 => (left + above) / 2,
                    4 => Paeth(left, above, upperLeft),
                    _ => 0,
                };
                scanlines.WriteByte((byte)(row[i] - predicted));
            }
            previous = row;
        }

        using var idat = new MemoryStream();
        using (var z = new ZLibStream(idat, CompressionLevel.Fastest, leaveOpen: true))
            z.Write(scanlines.ToArray());
        Chunk("IDAT", idat.ToArray());
        Chunk("IEND", []);
        return ms.ToArray();
    }

    private static int Paeth(int a, int b, int c)
    {
        int pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    // Widths on both sides of a byte boundary for every bit depth.
    public static TheoryData<int, int> DepthsAndWidths()
    {
        var data = new TheoryData<int, int>();
        foreach (int depth in new[] { 1, 2, 4, 8 })
            foreach (int width in new[] { 1, 3, 7, 8, 9, 13, 16, 33 })
                data.Add(depth, width);
        return data;
    }

    [Theory]
    [MemberData(nameof(DepthsAndWidths))]
    public void IndexedPngDecodesToPaletteColours(int bitDepth, int width)
    {
        byte[] rgb = PngDecoder.Decode(MakePng(width, Indexed, bitDepth),
            out int w, out int h, out byte[]? alpha);

        byte[] palette = MakePalette(bitDepth);
        var expected = new List<byte>();
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < width; x++)
                expected.AddRange(palette.AsSpan(Sample(x, y, bitDepth) * 3, 3).ToArray());

        Assert.Equal((width, Height), (w, h));
        Assert.Null(alpha);
        Assert.Equal(expected, rgb);
    }

    [Theory]
    [MemberData(nameof(DepthsAndWidths))]
    public void GrayscalePngIsScaledToTheFullRange(int bitDepth, int width)
    {
        byte[] rgb = PngDecoder.Decode(MakePng(width, Grayscale, bitDepth),
            out _, out _, out byte[]? alpha);

        var expected = new List<byte>();
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < width; x++)
            {
                byte gray = (byte)(Sample(x, y, bitDepth) * 255 / ((1 << bitDepth) - 1));
                expected.AddRange([gray, gray, gray]);
            }

        Assert.Null(alpha);
        Assert.Equal(expected, rgb);
    }

    [Theory]
    [InlineData(Indexed, 1)]
    [InlineData(Indexed, 2)]
    [InlineData(Indexed, 4)]
    [InlineData(Grayscale, 1)]
    [InlineData(Grayscale, 8)]
    public void PngIsEmbeddedAtItsOwnBitDepth(int colorType, int bitDepth)
    {
        byte[] pdf = Document.Create(c => c.Page(p => p.Content().Image(MakePng(13, colorType, bitDepth), 90)))
            .PublishPdf();

        string raw = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.Contains(colorType == Grayscale ? "/ColorSpace /DeviceGray" : "/Indexed /DeviceRGB", raw);
        Assert.Contains($"/Predictor 15 /Colors 1 /BitsPerComponent {bitDepth} /Columns 13", raw);
    }

    [Fact]
    public void OneBitPngCanBePlacedInADocument()
    {
        byte[] pdf = Document.Create(c => c.Page(p =>
        {
            p.Size(PageSize.A4);
            p.Content().Image(MakePng(33, Indexed, 1), 90);
        })).PublishPdf();

        Assert.Contains("/Width 33 /Height 6", System.Text.Encoding.Latin1.GetString(pdf));
    }

    [Theory]
    [InlineData(2, 16)] // RGB, 16 bits per channel
    [InlineData(6, 16)] // RGBA, 16 bits per channel
    [InlineData(0, 16)] // grayscale, 16 bits
    [InlineData(2, 1)]  // not a valid PNG combination
    public void UnsupportedBitDepthsAreStillRejected(int colorType, int bitDepth)
    {
        var ex = Assert.Throws<NotSupportedException>(() =>
            PngDecoder.Decode(MakePng(4, colorType, bitDepth), out _, out _, out _));

        Assert.Contains($"bit depth {bitDepth}", ex.Message);
    }
}
