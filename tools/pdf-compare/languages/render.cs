#:project ../../../src/TerraPDF/TerraPDF.csproj
#:property TargetFramework=net10.0
using System.Text.Json;
using TerraPDF.Core;
using TerraPDF.Helpers;

// replay.py supplies the font and cases from a single study.
FontFamily.Register("Study", args[0]);
using var input = JsonDocument.Parse(Console.In.ReadToEnd());
var samples = input.RootElement.EnumerateArray().Select(sample =>
    (Text: sample.GetProperty("Text").GetString()!,
     Width: sample.GetProperty("Width").GetDouble())).ToArray();
foreach (string mode in new[] { "embedded", "builtin" })
{
    string family = mode == "embedded" ? "Study" : "Helvetica";
    Document.Create(document =>
    {
        foreach (var sample in samples)
        {
            document.Page(page =>
            {
                page.Size(PageSize.A4);
                page.Margin(36);
                page.DefaultTextStyle(s => s.FontFamily(family).FontSize(26));
                if (sample.Width == 0)
                    page.Content().Text(sample.Text);
                else
                    page.Content().Table(table =>
                    {
                        table.ColumnsDefinition(columns => columns.ConstantColumn(sample.Width));
                        table.Row(row => row.Cell().Text(sample.Text));
                    });
            });
        }
    }).PublishPdf(Path.Combine(args[1], mode + ".pdf"));
}
