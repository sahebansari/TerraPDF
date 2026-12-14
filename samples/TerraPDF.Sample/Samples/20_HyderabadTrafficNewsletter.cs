using TerraPDF.Core;
using TerraPDF.Helpers;
using TerraPDF.Infra;

namespace TerraPDF.Sample.Samples;

// =============================================================================
//  20. HYDERABAD TRAFFIC NEWSLETTER
//  Shows: a two-page magazine-style newsletter with embedded Latin and Telugu
//  fonts, a schematic map drawn with VectorCanvas, numbered cards, a hotspot
//  table and a repeating footer.
//
//  The publication is fictional and its congestion ratings are illustrative;
//  they are not measured data.
// =============================================================================
internal static class HyderabadTrafficNewsletter
{
    private const string Latin = "NewsLato";
    private const string Telugu = "NewsTelugu";

    private const string Navy = "#14213D";
    private const string Amber = "#FCA311";
    private const string Red = "#D62828";
    private const string Green = "#2A9D8F";
    private const string Blue = "#1D6FB8";
    private const string Cream = "#F7F4EC";
    private const string Ink = "#2B2D33";
    private const string Muted = "#6C757D";

    internal static void Generate(string path, string fontDirectory)
    {
        FontFamily.Register(Latin, Path.Combine(fontDirectory, "Lato-Regular.ttf"));
        FontFamily.Register(Latin, Path.Combine(fontDirectory, "Lato-Bold.ttf"), bold: true);
        FontFamily.Register(Telugu, Path.Combine(fontDirectory, "NotoSansTelugu-Regular.ttf"));

        Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSize.A4);
                page.Margin(36);
                page.DefaultTextStyle(s => s.FontFamily(Latin).FontSize(10).FontColor(Ink));

                page.Content().Column(col =>
                {
                    col.Spacing(12);
                    Masthead(col.Item());
                    LeadStory(col.Item());
                    CityMap(col.Item());
                    Causes(col.Item());

                    col.Item().PageBreak();

                    Hotspots(col.Item());
                    PullQuote(col.Item());
                    WaysForward(col.Item());
                    RoadCourtesy(col.Item());
                });
                Footer(page.Footer());
            });
        }).PublishPdf(path);

        Console.WriteLine($"  [20] Hyderabad traffic newsletter -> {path}");
    }

    private static void Masthead(IContainer container) => container.Column(col =>
    {
        col.Item().Background(Navy).PaddingHorizontal(16).PaddingVertical(12).Row(row =>
        {
            row.ConstantItem(26).Canvas(58, TrafficLight);
            row.RelativeItem().PaddingLeft(14).Column(title =>
            {
                title.Item().Text("HYDERABAD ON THE MOVE").Bold().FontSize(23).FontColor(Color.White);
                title.Item().Text("A newsletter about the city's roads and the people stuck on them")
                     .FontSize(9.5).FontColor(Amber);
                title.Item().PaddingTop(3).Text("భాగ్యనగరం ట్రాఫిక్ సమస్యలు")
                     .FontFamily(Telugu).FontSize(13).FontColor(Color.White);
            });
        });
        col.Item().Background(Amber).Padding(2);
    });

    private static void TrafficLight(VectorCanvas canvas) => canvas
        .FillRoundedRect(0, 0, 24, 58, 7, "#0B1326")
        .FillCircle(12, 11, 7, Red)
        .FillCircle(12, 29, 7, Amber)
        .FillCircle(12, 47, 7, Green);

    private static void LeadStory(IContainer container) => container.Row(row =>
    {
        row.RelativeItem(3).Column(col =>
        {
            col.Item().Text("THE BIG STORY").Bold().FontSize(8.5).FontColor(Red);
            col.Item().PaddingTop(2).Text("A city outgrowing its roads")
               .Bold().FontSize(19).FontColor(Navy);
            col.Item().PaddingTop(5).Text(
                "Ask anyone who commutes to the western IT corridor and you will hear the same " +
                "story: a journey that looks short on the map can swallow an evening. HITEC City, " +
                "Gachibowli and the Financial District pull hundreds of thousands of people in the " +
                "same direction at the same time, then send them all home together.").Justify();
            col.Item().PaddingTop(5).Text(
                "Flyovers, underpasses, the Outer Ring Road and the Metro have all added capacity. " +
                "Yet private vehicles keep multiplying, and a single stalled bus or waterlogged " +
                "underpass can still back up traffic across several neighbourhoods.").Justify();
        });
        row.ConstantItem(14);
        row.RelativeItem(2).Background(Cream).Padding(12).Column(box =>
        {
            box.Spacing(6);
            box.Item().Text("AT A GLANCE").Bold().FontSize(8.5).FontColor(Navy);
            Fact(box, "3", "Metro corridors: Red, Blue and Green, about 69 km in all");
            Fact(box, "158", "kilometres of Outer Ring Road circling the city");
            Fact(box, "2", "daily peaks: the morning rush in and the evening rush out");
        });
    });

    private static void Fact(ColumnDescriptor column, string number, string label) =>
        column.Item().Row(row =>
        {
            row.ConstantItem(44).Text(number).Bold().FontSize(20).FontColor(Red);
            row.RelativeItem().AlignMiddle().Text(label).FontSize(9);
        });

    private static void CityMap(IContainer container) => container.Column(col =>
    {
        col.Item().Text("WHERE IT HURTS").Bold().FontSize(8.5).FontColor(Red);
        col.Item().PaddingTop(4).Background(Cream).Padding(6).Canvas(200, DrawMap);
        col.Item().PaddingTop(3)
           .Text("Schematic only, not to scale. Numbers match the hotspot table overleaf.")
           .FontSize(8).FontColor(Muted);
    });

    private static void DrawMap(VectorCanvas canvas)
    {
        // Outer Ring Road
        canvas.StrokeEllipse(250, 100, 235, 94, "#B8B2A3", 7)
              .StrokeEllipse(250, 100, 235, 94, Color.White, 1, dashPattern: [6, 5])
              .Text("Outer Ring Road", 408, 16, Muted, 8, Latin);

        // Metro corridors
        MetroLine(canvas, Red, (75, 32), (140, 55), (225, 90), (285, 135), (355, 163));
        MetroLine(canvas, Blue, (420, 108), (385, 82), (315, 55), (225, 90), (150, 98), (85, 122));
        MetroLine(canvas, Green, (315, 55), (300, 95), (285, 135));

        // Landmarks
        canvas.Text("Miyapur", 60, 24, Muted, 7.5, Latin)
              .Text("Raidurg", 72, 138, Muted, 7.5, Latin)
              .Text("Secunderabad", 322, 48, Muted, 7.5, Latin)
              .Text("Nagole", 428, 118, Muted, 7.5, Latin)
              .Text("MGBS", 266, 152, Muted, 7.5, Latin);

        Hotspot(canvas, 1, 112, 110, "HITEC City", 90, 90);
        Hotspot(canvas, 2, 140, 55, "Kukatpally", 150, 46);
        Hotspot(canvas, 3, 225, 90, "Ameerpet", 205, 76);
        Hotspot(canvas, 4, 190, 142, "Mehdipatnam", 162, 162);
        Hotspot(canvas, 5, 385, 82, "Uppal", 397, 76);
        Hotspot(canvas, 6, 355, 163, "LB Nagar", 368, 159);

        // Legend
        Legend(canvas, 8, 172, Red, "Red Line");
        Legend(canvas, 8, 183, Blue, "Blue Line");
        Legend(canvas, 8, 194, Green, "Green Line");
    }

    private static void MetroLine(VectorCanvas canvas, string color, params (double X, double Y)[] stops)
    {
        for (int i = 1; i < stops.Length; i++)
            canvas.Line(stops[i - 1].X, stops[i - 1].Y, stops[i].X, stops[i].Y, color, 3.5);
        foreach (var (x, y) in stops)
            canvas.FillCircle(x, y, 3.5, Color.White).StrokeCircle(x, y, 3.5, color, 1.5);
    }

    private static void Hotspot(VectorCanvas canvas, int number, double x, double y,
        string name, double labelX, double labelY) => canvas
        .FillCircle(x, y, 13, Red, opacity: 0.22)
        .FillCircle(x, y, 7.5, Red)
        .Text(number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            x - 2.5, y + 3, Color.White, 8.5, Latin, bold: true)
        .Text(name, labelX, labelY, Navy, 8.5, Latin, bold: true);

    private static void Legend(VectorCanvas canvas, double x, double y, string color, string label) => canvas
        .Line(x, y - 3, x + 16, y - 3, color, 3.5)
        .Text(label, x + 21, y, Ink, 8, Latin);

    private static void Causes(IContainer container) => container.Column(col =>
    {
        col.Item().Text("WHY WE ARE STUCK").Bold().FontSize(8.5).FontColor(Red);
        col.Item().PaddingTop(5).Row(row =>
        {
            Card(row, "1", "Too many vehicles",
                "Two-wheelers and cars are being added faster than road space can be.", Red);
            row.ConstantItem(8);
            Card(row, "2", "One-way tides",
                "Jobs cluster in the west while many homes are elsewhere.", Amber);
            row.ConstantItem(8);
            Card(row, "3", "Monsoon choke",
                "Waterlogging turns busy junctions into car parks within minutes.", Blue);
            row.ConstantItem(8);
            Card(row, "4", "The last mile",
                "Weak links to Metro stations push riders back into private vehicles.", Green);
        });
    });

    private static void Card(RowDescriptor row, string number, string title, string body, string color) =>
        row.RelativeItem().Column(card =>
        {
            card.Item().Background(color).Padding(2);
            card.Item().Background(Cream).Padding(8).Column(inner =>
            {
                inner.Item().Text(number).Bold().FontSize(18).FontColor(color);
                inner.Item().Text(title).Bold().FontSize(10).FontColor(Navy);
                inner.Item().PaddingTop(3).Text(body).FontSize(8.5);
            });
        });

    private static void Hotspots(IContainer container) => container.Column(col =>
    {
        col.Item().Text("HOTSPOT WATCH").Bold().FontSize(8.5).FontColor(Red);
        col.Item().PaddingTop(2).Text("Six places that test your patience")
           .Bold().FontSize(17).FontColor(Navy);

        (string Place, string Why, string Level, string Color)[] spots =
        [
            ("HITEC City and Madhapur", "Office hours release thousands of vehicles at once.", "Severe", Red),
            ("Kukatpally and JNTU", "Dense housing, shopping and highway traffic share one spine.", "Severe", Red),
            ("Ameerpet", "Metro interchange, coaching centres and narrow side streets.", "Heavy", "#E8751A"),
            ("Mehdipatnam", "A gateway to the west where buses, autos and cars converge.", "Heavy", "#E8751A"),
            ("Uppal", "City traffic meets vehicles arriving from the eastern highway.", "Heavy", "#E8751A"),
            ("LB Nagar", "Long-distance buses and local traffic cross the same junction.", "Busy", "#B7860B"),
        ];

        col.Item().PaddingTop(6).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(28);
                c.RelativeColumn(3);
                c.RelativeColumn(6);
                c.ConstantColumn(58);
            });
            table.HeaderRow(row =>
            {
                foreach (string heading in (string[])["#", "Where", "What goes wrong", "Peak"])
                    row.Cell().Background(Navy).Padding(6).Text(heading).Bold().FontColor(Color.White);
            });
            for (int i = 0; i < spots.Length; i++)
            {
                var spot = spots[i];
                string fill = i % 2 == 0 ? Cream : Color.White;
                int number = i + 1;
                table.Row(row =>
                {
                    row.Cell().Background(fill).Padding(6)
                       .Text(number.ToString(System.Globalization.CultureInfo.InvariantCulture))
                       .Bold().FontColor(Red);
                    row.Cell().Background(fill).Padding(6).Text(spot.Place).Bold();
                    row.Cell().Background(fill).Padding(6).Text(spot.Why);
                    row.Cell().Background(spot.Color).Padding(6).AlignCenter()
                       .Text(spot.Level).Bold().FontColor(Color.White);
                });
            }
        });
        col.Item().PaddingTop(3)
           .Text("Ratings are an editorial illustration for this sample, not measured data.")
           .FontSize(8).FontColor(Muted);
    });

    private static void PullQuote(IContainer container) => container.Background(Navy).Padding(14).Column(col =>
    {
        col.Item().AlignCenter().Text("The goal is not to move more vehicles. It is to move more people.")
           .Bold().FontSize(13).FontColor(Color.White);
        col.Item().PaddingTop(4).AlignCenter().Text("వాహనాలు కాదు, ప్రజలు ముందుకు సాగాలి.")
           .FontFamily(Telugu).FontSize(13).FontColor(Amber);
    });

    private static void WaysForward(IContainer container) => container.Column(col =>
    {
        col.Item().Text("WAYS FORWARD").Bold().FontSize(8.5).FontColor(Red);
        col.Item().PaddingTop(6).Column(list =>
        {
            list.Spacing(7);
            Idea(list, "Feeder buses", "Frequent, predictable shuttles between Metro stations, offices and homes.");
            Idea(list, "Staggered hours", "Employers spreading start times would flatten both daily peaks.");
            Idea(list, "Safer walking", "Continuous footpaths and crossings make short trips possible without a vehicle.");
            Idea(list, "Smarter signals", "Signal timing that responds to live queues instead of a fixed clock.");
            Idea(list, "Drains first", "Clearing known waterlogging points before the monsoon arrives.");
        });
    });

    private static void Idea(ColumnDescriptor list, string title, string body) => list.Item().Row(row =>
    {
        row.ConstantItem(6).Background(Green).Padding(3);
        row.ConstantItem(105).PaddingLeft(8).Text(title).Bold().FontColor(Navy);
        row.RelativeItem().Text(body);
    });

    private static void RoadCourtesy(IContainer container) =>
        container.Background(Cream).Border(1, Amber).Padding(12).Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text("WHAT YOU CAN DO TODAY").Bold().FontColor(Navy);
                col.Item().PaddingTop(4).Text("Leave a little earlier, or a little later.");
                col.Item().Text("Keep junction boxes and pedestrian crossings clear.");
                col.Item().Text("Share a ride, or take the Metro for one trip a week.");
                col.Item().Text("Give way to ambulances, every time.");
            });
            row.ConstantItem(12);
            row.ConstantItem(160).Column(col =>
            {
                col.Spacing(5);
                col.Item().Text("హెల్మెట్ ధరించండి").FontFamily(Telugu).FontSize(14).FontColor(Red);
                col.Item().Text("సీట్ బెల్ట్ పెట్టుకోండి").FontFamily(Telugu).FontSize(14).FontColor(Navy);
                col.Item().Text("సురక్షితంగా నడపండి").FontFamily(Telugu).FontSize(14).FontColor(Green);
                col.Item().Text("Wear a helmet. Buckle up. Drive safely.").FontSize(8).FontColor(Muted);
            });
        });

    private static void Footer(IContainer container) => container.Column(col =>
    {
        col.Item().LineHorizontal(1, Amber);
        col.Item().PaddingTop(4).Row(row =>
        {
            row.RelativeItem().Text("Hyderabad on the Move  |  A fictional sample newsletter")
               .FontSize(8).FontColor(Muted);
            row.AutoItem().Text(text =>
            {
                text.Span("Page ").FontSize(8).FontColor(Muted);
                text.CurrentPageNumber().FontSize(8).FontColor(Muted);
                text.Span(" of ").FontSize(8).FontColor(Muted);
                text.TotalPages().FontSize(8).FontColor(Muted);
            });
        });
    });
}
