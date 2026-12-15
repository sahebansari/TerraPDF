using System.Globalization;
using TerraPDF.Core;
using TerraPDF.Helpers;
using TerraPDF.Infra;

namespace TerraPDF.Sample.Samples;

// =============================================================================
//  21. HYDERABAD TRAFFIC NEWSLETTER, IN TELUGU
//  Shows: a two-page newsletter written entirely in Telugu with one embedded
//  font. Conjuncts, vowel signs and spacing are shaped automatically, in body
//  text, table cells and VectorCanvas labels alike.
//
//  The publication is fictional and its congestion ratings are illustrative;
//  they are not measured data.
// =============================================================================
internal static class HyderabadTrafficNewsletterTelugu
{
    private const string Telugu = "NewsTeluguOnly";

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
        // The font has digits and punctuation but no Latin letters, so every
        // string below is Telugu.
        FontFamily.Register(Telugu, Path.Combine(fontDirectory, "NotoSansTelugu-Regular.ttf"));

        Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSize.A4);
                page.Margin(36);
                page.DefaultTextStyle(s => s.FontFamily(Telugu).FontSize(10).FontColor(Ink));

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

        Console.WriteLine($"  [21] Hyderabad traffic newsletter (Telugu) -> {path}");
    }

    private static void Masthead(IContainer container) => container.Column(col =>
    {
        col.Item().Background(Navy).PaddingHorizontal(16).PaddingVertical(12).Row(row =>
        {
            row.ConstantItem(26).Canvas(58, TrafficLight);
            row.RelativeItem().PaddingLeft(14).Column(title =>
            {
                title.Item().Text("హైదరాబాద్ ప్రయాణం").FontSize(26).FontColor(Color.White);
                title.Item().Text("నగర రోడ్లు, వాటిపై చిక్కుకున్న ప్రజల గురించి ఒక వార్తాలేఖ")
                     .FontSize(10).FontColor(Amber);
                title.Item().PaddingTop(3).Text("భాగ్యనగరం ట్రాఫిక్ సమస్యలు")
                     .FontSize(12).FontColor(Color.White);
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
            col.Item().Text("ప్రధాన కథనం").FontSize(9).FontColor(Red);
            col.Item().PaddingTop(2).Text("రోడ్లను మించి పెరిగిన నగరం")
               .FontSize(19).FontColor(Navy);
            col.Item().PaddingTop(5).Text(
                "పశ్చిమాన ఉన్న ఐటీ కారిడార్‌కు రోజూ వెళ్లే ఎవరిని అడిగినా ఒకే మాట చెబుతారు: " +
                "పటంలో దగ్గరగా కనిపించే ప్రయాణం ఒక సాయంత్రాన్నంతా మింగేస్తుంది. హైటెక్ సిటీ, " +
                "గచ్చిబౌలి, ఫైనాన్షియల్ డిస్ట్రిక్ట్ ప్రాంతాలు లక్షలాది మందిని ఒకే సమయంలో " +
                "ఒకే దిశగా రప్పిస్తాయి, ఆ తర్వాత అందరినీ ఒకేసారి ఇంటికి పంపుతాయి.").Justify();
            col.Item().PaddingTop(5).Text(
                "ఫ్లైఓవర్లు, అండర్‌పాస్‌లు, ఔటర్ రింగ్ రోడ్, మెట్రో రైలు సామర్థ్యాన్ని " +
                "పెంచాయి. అయినా సొంత వాహనాల సంఖ్య పెరుగుతూనే ఉంది. ఒక్క బస్సు ఆగిపోయినా, " +
                "ఒక అండర్‌పాస్‌లో నీరు నిలిచినా అనేక ప్రాంతాల్లో ట్రాఫిక్ స్తంభిస్తుంది.")
               .Justify();
        });
        row.ConstantItem(14);
        row.RelativeItem(2).Background(Cream).Padding(12).Column(box =>
        {
            box.Spacing(8);
            box.Item().Text("ఒక్క చూపులో").FontSize(10).FontColor(Navy);
            Fact(box, "3", "మెట్రో మార్గాలు: ఎరుపు, నీలం, ఆకుపచ్చ. మొత్తం సుమారు 69 కి.మీ.");
            Fact(box, "158", "కిలోమీటర్ల ఔటర్ రింగ్ రోడ్ నగరం చుట్టూ ఉంది");
            Fact(box, "2", "రోజువారీ రద్దీ వేళలు: ఉదయం ఒకటి, సాయంత్రం ఒకటి");
        });
    });

    private static void Fact(ColumnDescriptor column, string number, string label) =>
        column.Item().Row(row =>
        {
            row.ConstantItem(44).Text(number).FontSize(20).FontColor(Red);
            row.RelativeItem().AlignMiddle().Text(label).FontSize(9);
        });

    private static void CityMap(IContainer container) => container.Column(col =>
    {
        col.Item().Text("ఇబ్బంది ఎక్కడ ఎక్కువ?").FontSize(10).FontColor(Red);
        col.Item().PaddingTop(4).Background(Cream).Padding(6).Canvas(200, DrawMap);
        col.Item().PaddingTop(3)
           .Text("ఇది రేఖాచిత్రం మాత్రమే, కొలతల ప్రకారం గీసినది కాదు. సంఖ్యలు తర్వాతి పేజీలోని పట్టికతో సరిపోతాయి.")
           .FontSize(8).FontColor(Muted);
    });

    private static void DrawMap(VectorCanvas canvas)
    {
        // Outer Ring Road
        canvas.StrokeEllipse(250, 100, 235, 94, "#B8B2A3", 7)
              .StrokeEllipse(250, 100, 235, 94, Color.White, 1, dashPattern: [6, 5])
              .Text("ఔటర్ రింగ్ రోడ్", 420, 16, Muted, 8, Telugu);

        // Metro corridors
        MetroLine(canvas, Red, (75, 32), (140, 55), (225, 90), (285, 135), (355, 163));
        MetroLine(canvas, Blue, (420, 108), (385, 82), (315, 55), (225, 90), (150, 98), (85, 122));
        MetroLine(canvas, Green, (315, 55), (300, 95), (285, 135));

        // Landmarks
        canvas.Text("మియాపూర్", 52, 22, Muted, 8, Telugu)
              .Text("రాయదుర్గం", 66, 140, Muted, 8, Telugu)
              .Text("సికింద్రాబాద్", 322, 46, Muted, 8, Telugu)
              .Text("నాగోల్", 428, 120, Muted, 8, Telugu)
              .Text("ఎంజీబీఎస్", 262, 154, Muted, 8, Telugu);

        Hotspot(canvas, 1, 112, 110, "హైటెక్ సిటీ", 86, 88);
        Hotspot(canvas, 2, 140, 55, "కూకట్‌పల్లి", 150, 44);
        Hotspot(canvas, 3, 225, 90, "అమీర్‌పేట", 204, 72);
        Hotspot(canvas, 4, 190, 142, "మెహిదీపట్నం", 162, 166);
        Hotspot(canvas, 5, 385, 82, "ఉప్పల్", 397, 74);
        Hotspot(canvas, 6, 355, 163, "ఎల్బీ నగర్", 370, 158);

        // Legend
        Legend(canvas, 8, 170, Red, "ఎరుపు మార్గం");
        Legend(canvas, 8, 182, Blue, "నీలం మార్గం");
        Legend(canvas, 8, 194, Green, "ఆకుపచ్చ మార్గం");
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
        .Text(number.ToString(CultureInfo.InvariantCulture), x - 2.5, y + 3, Color.White, 8.5, Telugu)
        .Text(name, labelX, labelY, Navy, 9, Telugu);

    private static void Legend(VectorCanvas canvas, double x, double y, string color, string label) => canvas
        .Line(x, y - 3, x + 16, y - 3, color, 3.5)
        .Text(label, x + 21, y, Ink, 8, Telugu);

    private static void Causes(IContainer container) => container.Column(col =>
    {
        col.Item().Text("మనం ఎందుకు చిక్కుకుపోతున్నాం?").FontSize(10).FontColor(Red);
        col.Item().PaddingTop(5).Row(row =>
        {
            Card(row, "1", "వాహనాలు ఎక్కువ",
                "రోడ్ల విస్తీర్ణం కంటే ద్విచక్ర వాహనాలు, కార్లు వేగంగా పెరుగుతున్నాయి.", Red);
            row.ConstantItem(8);
            Card(row, "2", "ఒకవైపే ప్రవాహం",
                "ఉద్యోగాలు పశ్చిమాన ఎక్కువ, ఇళ్లు మాత్రం ఇతర ప్రాంతాల్లో.", Amber);
            row.ConstantItem(8);
            Card(row, "3", "వర్షాకాల కష్టాలు",
                "నీరు నిలవడంతో రద్దీ కూడళ్లు నిమిషాల్లో స్తంభిస్తాయి.", Blue);
            row.ConstantItem(8);
            Card(row, "4", "చివరి మైలు",
                "మెట్రో స్టేషన్లకు సరైన అనుసంధానం లేక సొంత వాహనాలే ఆధారం.", Green);
        });
    });

    private static void Card(RowDescriptor row, string number, string title, string body, string color) =>
        row.RelativeItem().Column(card =>
        {
            card.Item().Background(color).Padding(2);
            card.Item().Background(Cream).Padding(8).Column(inner =>
            {
                inner.Item().Text(number).FontSize(18).FontColor(color);
                inner.Item().Text(title).FontSize(10.5).FontColor(Navy);
                inner.Item().PaddingTop(3).Text(body).FontSize(8.5);
            });
        });

    private static void Hotspots(IContainer container) => container.Column(col =>
    {
        col.Item().Text("రద్దీ కేంద్రాలు").FontSize(10).FontColor(Red);
        col.Item().PaddingTop(2).Text("మీ సహనాన్ని పరీక్షించే ఆరు ప్రాంతాలు")
           .FontSize(17).FontColor(Navy);

        (string Place, string Why, string Level, string Color)[] spots =
        [
            ("హైటెక్ సిటీ, మాదాపూర్", "కార్యాలయాలు ముగియగానే వేలాది వాహనాలు ఒకేసారి రోడ్డెక్కుతాయి.", "తీవ్రం", Red),
            ("కూకట్‌పల్లి, జేఎన్టీయూ", "నివాసాలు, దుకాణాలు, హైవే ట్రాఫిక్ అన్నీ ఒకే రహదారిపై.", "తీవ్రం", Red),
            ("అమీర్‌పేట", "మెట్రో మార్పిడి కేంద్రం, కోచింగ్ సంస్థలు, ఇరుకైన వీధులు.", "ఎక్కువ", "#E8751A"),
            ("మెహిదీపట్నం", "పశ్చిమ ద్వారం: బస్సులు, ఆటోలు, కార్లు ఇక్కడే కలుస్తాయి.", "ఎక్కువ", "#E8751A"),
            ("ఉప్పల్", "తూర్పు హైవే నుంచి వచ్చే వాహనాలు నగర ట్రాఫిక్‌లో కలుస్తాయి.", "ఎక్కువ", "#E8751A"),
            ("ఎల్బీ నగర్", "దూరప్రాంత బస్సులు, స్థానిక వాహనాలు ఒకే కూడలిలో.", "మోస్తరు", "#B7860B"),
        ];

        col.Item().PaddingTop(6).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(44);
                c.RelativeColumn(3);
                c.RelativeColumn(6);
                c.ConstantColumn(58);
            });
            table.HeaderRow(row =>
            {
                foreach (string heading in (string[])["సంఖ్య", "ప్రాంతం", "సమస్య", "తీవ్రత"])
                    row.Cell().Background(Navy).Padding(6).Text(heading).FontColor(Color.White);
            });
            for (int i = 0; i < spots.Length; i++)
            {
                var spot = spots[i];
                string fill = i % 2 == 0 ? Cream : Color.White;
                int number = i + 1;
                table.Row(row =>
                {
                    row.Cell().Background(fill).Padding(6)
                       .Text(number.ToString(CultureInfo.InvariantCulture)).FontColor(Red);
                    row.Cell().Background(fill).Padding(6).Text(spot.Place).FontColor(Navy);
                    row.Cell().Background(fill).Padding(6).Text(spot.Why).FontSize(9);
                    row.Cell().Background(spot.Color).Padding(6).AlignCenter()
                       .Text(spot.Level).FontColor(Color.White);
                });
            }
        });
        col.Item().PaddingTop(3)
           .Text("ఈ స్థాయిలు నమూనా కోసం చేసిన సంపాదకీయ అంచనాలు మాత్రమే, కొలిచిన గణాంకాలు కావు.")
           .FontSize(8).FontColor(Muted);
    });

    private static void PullQuote(IContainer container) => container.Background(Navy).Padding(14).Column(col =>
    {
        col.Item().AlignCenter().Text("లక్ష్యం ఎక్కువ వాహనాలను నడపడం కాదు.")
           .FontSize(14).FontColor(Color.White);
        col.Item().PaddingTop(4).AlignCenter().Text("ఎక్కువ మంది ప్రజలను ముందుకు తీసుకెళ్లడం.")
           .FontSize(14).FontColor(Amber);
    });

    private static void WaysForward(IContainer container) => container.Column(col =>
    {
        col.Item().Text("పరిష్కార మార్గాలు").FontSize(10).FontColor(Red);
        col.Item().PaddingTop(6).Column(list =>
        {
            list.Spacing(7);
            Idea(list, "ఫీడర్ బస్సులు", "మెట్రో స్టేషన్లు, కార్యాలయాలు, ఇళ్ల మధ్య తరచుగా నడిచే చిన్న బస్సులు.");
            Idea(list, "వేర్వేరు పని వేళలు", "సంస్థలు ప్రారంభ సమయాలను మారిస్తే రెండు రద్దీ వేళలూ తగ్గుతాయి.");
            Idea(list, "సురక్షిత నడక", "కాలిబాటలు, క్రాసింగ్‌లు ఉంటే దగ్గరి ప్రయాణాలకు వాహనం అవసరం ఉండదు.");
            Idea(list, "తెలివైన సిగ్నళ్లు", "నిర్ణీత సమయం బదులు రద్దీని బట్టి మారే సిగ్నళ్లు.");
            Idea(list, "ముందే కాలువలు", "వర్షాకాలానికి ముందే నీరు నిలిచే చోట్లను శుభ్రం చేయాలి.");
        });
    });

    private static void Idea(ColumnDescriptor list, string title, string body) => list.Item().Row(row =>
    {
        row.ConstantItem(6).Background(Green).Padding(3);
        row.ConstantItem(115).PaddingLeft(8).Text(title).FontColor(Navy);
        row.RelativeItem().Text(body);
    });

    private static void RoadCourtesy(IContainer container) =>
        container.Background(Cream).Border(1, Amber).Padding(12).Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text("ఈ రోజే మీరు చేయగలిగేవి").FontSize(11).FontColor(Navy);
                col.Item().PaddingTop(4).Text("కొంచెం ముందుగా లేదా కొంచెం ఆలస్యంగా బయలుదేరండి.");
                col.Item().Text("కూడళ్లను, పాదచారుల క్రాసింగ్‌లను అడ్డుకోకండి.");
                col.Item().Text("వాహనం పంచుకోండి, లేదా వారానికి ఒకసారి మెట్రో ఎక్కండి.");
                col.Item().Text("అంబులెన్స్‌కు ఎప్పుడూ దారి ఇవ్వండి.");
            });
            row.ConstantItem(12);
            row.ConstantItem(160).Column(col =>
            {
                col.Spacing(5);
                col.Item().Text("హెల్మెట్ ధరించండి").FontSize(14).FontColor(Red);
                col.Item().Text("సీట్ బెల్ట్ పెట్టుకోండి").FontSize(14).FontColor(Navy);
                col.Item().Text("సురక్షితంగా నడపండి").FontSize(14).FontColor(Green);
            });
        });

    private static void Footer(IContainer container) => container.Column(col =>
    {
        col.Item().LineHorizontal(1, Amber);
        col.Item().PaddingTop(4).Row(row =>
        {
            row.RelativeItem().Text("హైదరాబాద్ ప్రయాణం  |  ఇది ఒక కల్పిత నమూనా వార్తాలేఖ")
               .FontSize(8).FontColor(Muted);
            row.AutoItem().Text(text =>
            {
                text.Span("పేజీ ").FontSize(8).FontColor(Muted);
                text.CurrentPageNumber().FontSize(8).FontColor(Muted);
                text.Span(" / ").FontSize(8).FontColor(Muted);
                text.TotalPages().FontSize(8).FontColor(Muted);
            });
        });
    });
}
