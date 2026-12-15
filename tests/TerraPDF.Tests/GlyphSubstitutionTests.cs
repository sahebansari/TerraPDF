using TerraPDF.Drawing.TrueType;
using Xunit;

namespace TerraPDF.Tests;

/// <summary>
/// Tests for <see cref="GlyphSubstitution"/>. Most use small hand-built <c>GSUB</c>
/// tables so each subtable format and lookup flag is exercised on its own; the last
/// ones run the engine on the real Noto Sans Telugu font.
/// </summary>
public sealed class GlyphSubstitutionTests
{
    private const int IgnoreMarks = 0x0008;
    private const int UseMarkFilteringSet = 0x0010;

    // ---------------------------------------------------------------
    //  Single, multiple and ligature substitution
    // ---------------------------------------------------------------

    [Fact]
    public void SingleSubstitutionByDeltaChangesOnlyCoveredGlyphs()
    {
        var gsub = Gsub(Lookup(1, 0, Node(1, Coverage(10, 12), 5)));

        Assert.Equal([15, 11, 17], Shape(gsub, 10, 11, 12));
    }

    [Fact]
    public void SingleSubstitutionByListUsesTheCoverageIndex()
    {
        var gsub = Gsub(Lookup(1, 0, Node(2, Coverage(10, 12), 2, 90, 92)));

        Assert.Equal([92, 11, 90], Shape(gsub, 12, 11, 10));
    }

    [Fact]
    public void MultipleSubstitutionExpandsAndDeletes()
    {
        var gsub = Gsub(Lookup(2, 0, Node(1, Coverage(10, 11), 2, Node(3, 1, 2, 3), Node(0))));

        Assert.Equal([1, 2, 3, 12], Shape(gsub, 10, 11, 12));
    }

    [Fact]
    public void LigaturePrefersTheFirstListedMatch()
    {
        byte[] set = Node(2, Ligature(50, 2, 3), Ligature(40, 2));
        var gsub = Gsub(Lookup(4, 0, Node(1, Coverage(1), 1, set)));

        Assert.Equal([50], Shape(gsub, 1, 2, 3));
        Assert.Equal([40, 4], Shape(gsub, 1, 2, 4));
    }

    [Fact]
    public void LigatureSkipsIgnoredMarksAndKeepsThem()
    {
        var gsub = Gsub(LigatureLookup(IgnoreMarks, 50, 1, 2), Gdef(marks: [100]));
        List<ShapingGlyph> glyphs = Run(1, 100, 2);

        Apply(gsub, glyphs);

        Assert.Equal([50, 100], glyphs.Select(g => (int)g.Id));
        Assert.All(glyphs, g => Assert.Equal(0, g.Cluster));
    }

    [Fact]
    public void LigatureDoesNotSkipMarksWithoutTheFlag()
    {
        var gsub = Gsub(LigatureLookup(0, 50, 1, 2), Gdef(marks: [100]));

        Assert.Equal([1, 100, 2], Shape(gsub, 1, 100, 2));
    }

    [Fact]
    public void MarkFilteringSetSkipsOnlyMarksOutsideTheSet()
    {
        var gsub = Gsub(Lookup(4, UseMarkFilteringSet, LigatureSubtable(50, 1, 2), markSet: 0),
            Gdef(marks: [100, 101], markSet: [101]));

        Assert.Equal([50, 100], Shape(gsub, 1, 100, 2));
        Assert.Equal([1, 101, 2], Shape(gsub, 1, 101, 2));
    }

    [Fact]
    public void MarkAttachmentTypeSkipsMarksOfOtherClasses()
    {
        const int AttachClass2 = 2 << 8;
        var gsub = Gsub(LigatureLookup(AttachClass2, 50, 1, 2), Gdef(marks: [100, 101], attachClass2: 101));

        Assert.Equal([50, 100], Shape(gsub, 1, 100, 2));
        Assert.Equal([1, 101, 2], Shape(gsub, 1, 101, 2));
    }

    [Fact]
    public void MaskLimitsWhichGlyphsCanBeInput()
    {
        var gsub = Gsub(LigatureLookup(0, 50, 1, 2));
        List<ShapingGlyph> glyphs = [new(1, 0, 1), new(2, 1, 2), new(1, 2, 1), new(2, 3, 1)];

        gsub.Apply(glyphs, [0], mask: 1);

        Assert.Equal([1, 2, 50], glyphs.Select(g => (int)g.Id));
    }

    [Fact]
    public void ExtensionSubtableIsFollowed()
    {
        byte[] wrapped = Node(1, Coverage(10), 5);
        byte[] extension = [.. Words(1, 1, 0, 8), .. wrapped];
        var gsub = Gsub(Lookup(7, 0, extension));

        Assert.Equal([15], Shape(gsub, 10));
    }

    // ---------------------------------------------------------------
    //  Context and chained context
    // ---------------------------------------------------------------

    // Lookup 1 adds 100 to glyphs 1..3; each context rule below calls it.
    private static byte[] AddHundred => Lookup(1, 0, Node(1, Coverage(1, 2, 3), 100));

    [Fact]
    public void ContextFormat1MatchesGlyphs()
    {
        byte[] rule = Node(2, 1, 2, 1, 1); // input [1, 2]; apply lookup 1 at index 1
        var gsub = Gsub(Lookup(5, 0, Node(1, Coverage(1), 1, Node(1, rule))), AddHundred);

        Assert.Equal([1, 102, 1, 3], ShapeFirst(gsub, 1, 2, 1, 3));
    }

    [Fact]
    public void ContextFormat2MatchesClasses()
    {
        byte[] classes = ClassDef((1, 1), (2, 2), (3, 2));
        byte[] rule = Node(2, 1, 2, 1, 1); // classes [1, 2]
        var gsub = Gsub(Lookup(5, 0, Node(2, Coverage(1), classes, 2, 0, Node(1, rule))), AddHundred);

        Assert.Equal([1, 103], ShapeFirst(gsub, 1, 3));
        Assert.Equal([1, 4], ShapeFirst(gsub, 1, 4));
    }

    [Fact]
    public void ContextFormat3MatchesCoverages()
    {
        var gsub = Gsub(Lookup(5, 0, Node(3, 2, 1, Coverage(1), Coverage(2, 3), 0, 1)), AddHundred);

        Assert.Equal([101, 3], ShapeFirst(gsub, 1, 3));
    }

    [Fact]
    public void ChainFormat1ReadsBacktrackNearestFirst()
    {
        byte[] rule = Node(2, 8, 7, /* input */ 1, /* lookahead */ 1, 9, 1, 0, 1);
        var gsub = Gsub(Lookup(6, 0, Node(1, Coverage(1), 1, Node(1, rule))), AddHundred);

        Assert.Equal([7, 8, 101, 9], ShapeFirst(gsub, 7, 8, 1, 9));
        Assert.Equal([8, 7, 1, 9], ShapeFirst(gsub, 8, 7, 1, 9));
        Assert.Equal([7, 8, 1], ShapeFirst(gsub, 7, 8, 1));
    }

    [Fact]
    public void ChainFormat2MatchesClasses()
    {
        byte[] backtrack = ClassDef((7, 1));
        byte[] input = ClassDef((1, 1));
        byte[] lookahead = ClassDef((9, 1));
        byte[] rule = Node(1, 1, 1, 1, 1, 1, 0, 1);
        var gsub = Gsub(
            Lookup(6, 0, Node(2, Coverage(1), backtrack, input, lookahead, 2, 0, Node(1, rule))),
            AddHundred);

        Assert.Equal([7, 101, 9], ShapeFirst(gsub, 7, 1, 9));
        Assert.Equal([8, 1, 9], ShapeFirst(gsub, 8, 1, 9));
    }

    [Fact]
    public void ChainFormat3MatchesCoveragesAndSkipsMarks()
    {
        byte[] subtable = Node(3, 1, Coverage(7), 1, Coverage(1), 1, Coverage(9), 1, 0, 1);
        var gsub = Gsub([Lookup(6, IgnoreMarks, subtable), AddHundred], Gdef(marks: [100]));

        Assert.Equal([7, 100, 101, 100, 9], ShapeFirst(gsub, 7, 100, 1, 100, 9));
    }

    [Fact]
    public void LaterRecordsFollowGlyphsMovedByEarlierOnes()
    {
        // Input [1, 2, 3]: merge 1+2 into 50, then add 100 to the glyph now at index 1.
        byte[] rule = Node(3, 2, 2, 3, 0, 1, 1, 2);
        var gsub = Gsub(
            Lookup(5, 0, Node(1, Coverage(1), 1, Node(1, rule))),
            LigatureLookup(0, 50, 1, 2),
            AddHundred);

        Assert.Equal([50, 103], ShapeFirst(gsub, 1, 2, 3));
    }

    [Fact]
    public void SelfReferencingContextTerminates()
    {
        byte[] rule = Node(1, 1, 0, 0); // applies its own lookup again
        var gsub = Gsub(Lookup(5, 0, Node(1, Coverage(1), 1, Node(1, rule))));

        Assert.Equal([1], Shape(gsub, 1));
    }

    [Fact]
    public void RepeatedExpansionStaysBounded()
    {
        var gsub = Gsub(Lookup(2, 0, Node(1, Coverage(1), 1, Node(2, 1, 1))));
        List<ShapingGlyph> glyphs = Run(1);

        gsub.Apply(glyphs, Enumerable.Repeat(0, 100).ToArray());

        Assert.InRange(glyphs.Count, 1, 4096);
    }

    // ---------------------------------------------------------------
    //  Feature selection and malformed data
    // ---------------------------------------------------------------

    [Fact]
    public void GetFeatureLookupsUsesTheFirstScriptPresent()
    {
        var gsub = Gsub(AddHundred);

        Assert.Equal([0], gsub.GetFeatureLookups(["zzzz", "test"], "feat"));
        Assert.Empty(gsub.GetFeatureLookups(["zzzz"], "feat"));
        Assert.Empty(gsub.GetFeatureLookups(["test"], "none"));
    }

    [Fact]
    public void ManyOrdinaryLookupsAreAllApplied()
    {
        var gsub = Gsub(
            Lookup(1, 0, Node(1, Coverage(10), 5)),
            Lookup(1, 0, Node(1, Coverage(20), 5)));
        List<ShapingGlyph> glyphs = Run(20);

        gsub.Apply(glyphs, [.. Enumerable.Repeat(0, 5000), 1]);

        Assert.Equal(25, Assert.Single(glyphs).Id);
    }

    [Fact]
    public void CorruptTablesNeverThrow()
    {
        byte[] rule = Node(1, 7, 2, 2, 1, 9, 2, 0, 1, 1, 2);
        byte[] table = LayoutBytes(
            Lookup(6, 0, Node(1, Coverage(1), 1, Node(1, rule))),
            AddHundred,
            LigatureLookup(IgnoreMarks, 50, 1, 2));
        var random = new Random(1);

        for (int attempt = 0; attempt < 5000; attempt++)
        {
            byte[] corrupt = attempt % 2 == 0
                ? table[..random.Next(10, table.Length)]
                : (byte[])table.Clone();
            for (int i = 0; i < 3; i++)
                corrupt[random.Next(corrupt.Length)] = (byte)random.Next(256);

            var gsub = GlyphSubstitution.TryCreate(corrupt, 0, GlyphDefinitions.Empty);
            if (gsub is null) continue;
            List<ShapingGlyph> glyphs = Run(7, 1, 2, 9, 1, 2);
            gsub.Apply(glyphs, [0, 1, 2]);
            _ = gsub.GetFeatureLookups(["test"], "feat");
        }
    }

    // ---------------------------------------------------------------
    //  Real font
    // ---------------------------------------------------------------

    private static readonly TrueTypeFont Telugu = TrueTypeFont.Parse(File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "TestAssets", "Fonts", "NotoSansTelugu-Regular.ttf")));

    [Fact]
    public void TeluguSyllableShapesToTheGlyphHarfBuzzProduces()
    {
        // క్షి becomes glyph 210 in HarfBuzz (reported in GitHub issue #17).
        GlyphSubstitution gsub = Telugu.Substitutions!;
        List<ShapingGlyph> glyphs = TeluguRun("క్షి");

        foreach (string feature in new[] { "akhn", "abvs" })
            gsub.Apply(glyphs, gsub.GetFeatureLookups(["tel2"], feature));

        Assert.Equal([210], glyphs.Select(g => (int)g.Id));
    }

    [Fact]
    public void TeluguViramaAndConsonantFormABelowBaseGlyph()
    {
        GlyphSubstitution gsub = Telugu.Substitutions!;
        List<ShapingGlyph> glyphs = TeluguRun("్క");

        gsub.Apply(glyphs, gsub.GetFeatureLookups(["tel2"], "blwf"));

        ShapingGlyph below = Assert.Single(glyphs);
        Assert.NotEqual(Telugu.GetGlyphId(0x0C15), below.Id);
    }

    [Fact]
    public void EveryTeluguConsonantPairLosesItsVisibleVirama()
    {
        GlyphSubstitution gsub = Telugu.Substitutions!;
        ushort virama = Telugu.GetGlyphId(0x0C4D);
        string[] features = ["akhn", "blwf", "abvs", "blws", "psts"];
        int[][] lookups = [.. features.Select(f => gsub.GetFeatureLookups(["tel2"], f))];
        char[] consonants = [.. Enumerable.Range(0x0C15, 37).Where(c => c != 0x0C29).Select(c => (char)c)];
        var unshaped = new List<string>();

        foreach (char first in consonants)
        {
            foreach (char second in consonants)
            {
                string pair = $"{first}్{second}";
                List<ShapingGlyph> glyphs = TeluguRun(pair);
                foreach (int[] feature in lookups)
                    gsub.Apply(glyphs, feature);
                if (glyphs.Any(g => g.Id == virama))
                    unshaped.Add(pair);
            }
        }

        Assert.Empty(unshaped);
    }

    private static List<ShapingGlyph> TeluguRun(string text) =>
        [.. text.Select((c, i) => new ShapingGlyph(Telugu.GetGlyphId(c), i))];

    // ---------------------------------------------------------------
    //  Table builders
    // ---------------------------------------------------------------

    private static List<ShapingGlyph> Run(params int[] ids) =>
        [.. ids.Select((id, i) => new ShapingGlyph((ushort)id, i))];

    private static void Apply(GlyphSubstitution gsub, List<ShapingGlyph> glyphs) =>
        gsub.Apply(glyphs, gsub.GetFeatureLookups(["test"], "feat"));

    /// <summary>Applies every lookup in the table, in order.</summary>
    private static int[] Shape(GlyphSubstitution gsub, params int[] ids)
    {
        List<ShapingGlyph> glyphs = Run(ids);
        Apply(gsub, glyphs);
        return [.. glyphs.Select(g => (int)g.Id)];
    }

    /// <summary>Applies lookup 0 only; the others are reached through its rules.</summary>
    private static int[] ShapeFirst(GlyphSubstitution gsub, params int[] ids)
    {
        List<ShapingGlyph> glyphs = Run(ids);
        gsub.Apply(glyphs, [0]);
        return [.. glyphs.Select(g => (int)g.Id)];
    }

    internal static byte[] Words(params int[] words) =>
        [.. words.SelectMany(w => new[] { (byte)(w >> 8), (byte)w })];

    /// <summary>
    /// Builds a table from 16-bit fields. An <see cref="int"/> is written as is; a byte
    /// array is a child table, written after the fields and referenced by its offset.
    /// </summary>
    internal static byte[] Node(params object[] fields)
    {
        var head = new List<int>();
        var children = new List<byte>();
        int headLength = fields.Length * 2;
        foreach (object field in fields)
        {
            if (field is byte[] child)
            {
                head.Add(headLength + children.Count);
                children.AddRange(child);
            }
            else
            {
                head.Add((int)field);
            }
        }
        return [.. Words([.. head]), .. children];
    }

    internal static byte[] Coverage(params int[] glyphs) =>
        Node([1, glyphs.Length, .. glyphs.Cast<object>()]);

    internal static byte[] ClassDef(params (int Glyph, int Class)[] entries) =>
        Words([2, entries.Length, .. entries.SelectMany(e => new[] { e.Glyph, e.Glyph, e.Class })]);

    private static byte[] Ligature(int output, params int[] rest) =>
        Words([output, rest.Length + 1, .. rest]);

    private static byte[] LigatureSubtable(int output, int first, params int[] rest) =>
        Node(1, Coverage(first), 1, Node(1, Ligature(output, rest)));

    private static byte[] LigatureLookup(int flag, int output, int first, params int[] rest) =>
        Lookup(4, flag, LigatureSubtable(output, first, rest));

    internal static byte[] Lookup(int type, int flag, byte[] subtable, int? markSet = null) =>
        markSet is null ? Node(type, flag, 1, subtable) : Node(type, flag, 1, subtable, markSet.Value);

    private static object[] Tag(string tag) => [(tag[0] << 8) | tag[1], (tag[2] << 8) | tag[3]];

    /// <summary>A table with script "test", whose only feature "feat" lists every lookup.</summary>
    internal static byte[] LayoutBytes(params byte[][] lookups)
    {
        byte[] langSys = Words(0, 0xFFFF, 1, 0);
        byte[] scripts = Node([1, .. Tag("test"), Node(langSys, 0)]);
        byte[] feature = Words([0, lookups.Length, .. Enumerable.Range(0, lookups.Length)]);
        byte[] features = Node([1, .. Tag("feat"), feature]);
        byte[] lookupList = Node([lookups.Length, .. lookups]);
        return Node(1, 0, scripts, features, lookupList);
    }

    private static GlyphSubstitution Gsub(params byte[][] lookups) =>
        Gsub(lookups, GlyphDefinitions.Empty);

    private static GlyphSubstitution Gsub(byte[] lookup, GlyphDefinitions definitions) =>
        Gsub([lookup], definitions);

    private static GlyphSubstitution Gsub(byte[][] lookups, GlyphDefinitions definitions) =>
        GlyphSubstitution.TryCreate(LayoutBytes(lookups), 0, definitions)!;

    /// <summary>A version 1.2 <c>GDEF</c> classifying <paramref name="marks"/> as mark glyphs.</summary>
    internal static GlyphDefinitions Gdef(int[] marks, int[]? markSet = null, int attachClass2 = 0)
    {
        byte[] classes = ClassDef([.. marks.Select(m => (m, 3))]);
        byte[] attachClasses = ClassDef([.. marks.Select(m => (m, m == attachClass2 ? 2 : 1))]);
        byte[] sets = [.. Words(1, 1, 0, 8), .. Coverage(markSet ?? [])];
        byte[] table = Node(1, 2, classes, 0, 0, attachClasses, sets);
        return GlyphDefinitions.Create(table, 0);
    }
}
