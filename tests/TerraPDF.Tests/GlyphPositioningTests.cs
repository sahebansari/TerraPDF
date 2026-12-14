using TerraPDF.Drawing.TrueType;
using Xunit;
using static TerraPDF.Tests.GlyphSubstitutionTests;

namespace TerraPDF.Tests;

/// <summary>Tests for <see cref="GlyphPositioning"/> on small hand-built <c>GPOS</c> tables.</summary>
public sealed class GlyphPositioningTests
{
    private const int Advance = 500;

    // Value formats.
    private const int XPlacementAndAdvance = 0x0005;
    private const int XAdvanceOnly = 0x0004;

    [Fact]
    public void SingleAdjustmentAddsPlacementAndAdvance()
    {
        var glyphs = Position(Lookup(1, 0, Node(1, Coverage(10), XPlacementAndAdvance, 30, -40)), 10, 11);

        Assert.Equal((30, -40), (glyphs[0].XOffset, glyphs[0].AdvanceAdjust));
        Assert.Equal((0, 0), (glyphs[1].XOffset, glyphs[1].AdvanceAdjust));
    }

    [Fact]
    public void SingleAdjustmentListUsesTheCoverageIndex()
    {
        var glyphs = Position(Lookup(1, 0, Node(2, Coverage(10, 11), XAdvanceOnly, 2, 7, 9)), 11, 10);

        Assert.Equal([9, 7], glyphs.Select(g => g.AdvanceAdjust));
    }

    [Fact]
    public void PairAdjustmentByGlyph()
    {
        byte[] pairs = Words(2, 2, -10, 3, -20);
        var lookup = Lookup(2, 0, Node(1, Coverage(1), XAdvanceOnly, 0, 1, pairs));

        Assert.Equal([-20, 0], Position(lookup, 1, 3).Select(g => g.AdvanceAdjust));
        Assert.Equal([0, 0], Position(lookup, 1, 4).Select(g => g.AdvanceAdjust));
    }

    [Fact]
    public void PairAdjustmentByClass()
    {
        // Classes 0..1 on each side; only (1, 1) adjusts.
        var lookup = Lookup(2, 0, Node(2, Coverage(1), XAdvanceOnly, 0,
            ClassDef((1, 1)), ClassDef((3, 1)), 2, 2, 0, 0, 0, -25));

        Assert.Equal([-25, 0], Position(lookup, 1, 3).Select(g => g.AdvanceAdjust));
        Assert.Equal([0, 0], Position(lookup, 1, 4).Select(g => g.AdvanceAdjust));
    }

    [Fact]
    public void MarkAttachesToTheBaseBehindOtherMarks()
    {
        var glyphs = Position(Attachment(4, mark: 100, target: 1), Gdef(marks: [100, 101]), 1, 101, 100);

        // Anchor difference (300 - 10, 700 - 20), less the advances between base and mark.
        Assert.Equal((290 - 2 * Advance, 680), (glyphs[2].XOffset, glyphs[2].YOffset));
    }

    [Fact]
    public void MarkAttachesToAnotherMarkThatIsAlreadyPlaced()
    {
        var gpos = Gpos(Gdef(marks: [100, 101]),
            Attachment(4, mark: 101, target: 1), Attachment(6, mark: 100, target: 101));
        List<ShapingGlyph> glyphs = Run(1, 101, 100);

        gpos.Position(glyphs, [0, 1], _ => Advance);

        Assert.Equal((glyphs[1].XOffset + 290 - Advance, 2 * 680), (glyphs[2].XOffset, glyphs[2].YOffset));
    }

    [Fact]
    public void ContextRuleRunsItsNestedPositioning()
    {
        var context = Lookup(8, 0, Node(3, 0, 1, Coverage(1), 1, Coverage(2), 1, 0, 1));
        var nested = Lookup(1, 0, Node(1, Coverage(1), XAdvanceOnly, 15));
        var gpos = Gpos(GlyphDefinitions.Empty, context, nested);

        List<ShapingGlyph> followed = Run(1, 2);
        gpos.Position(followed, [0], _ => Advance);
        List<ShapingGlyph> alone = Run(1, 3);
        gpos.Position(alone, [0], _ => Advance);

        Assert.Equal(15, followed[0].AdvanceAdjust);
        Assert.Equal(0, alone[0].AdvanceAdjust);
    }

    [Fact]
    public void ExtensionSubtableIsFollowed()
    {
        byte[] wrapped = Node(1, Coverage(10), XAdvanceOnly, 8);
        byte[] extension = [.. Words(1, 1, 0, 8), .. wrapped];

        Assert.Equal(8, Position(Lookup(9, 0, extension), 10)[0].AdvanceAdjust);
    }

    [Fact]
    public void CorruptTablesNeverThrow()
    {
        byte[] table = LayoutBytes(
            Attachment(4, mark: 100, target: 1),
            Lookup(2, 0, Node(1, Coverage(1), XAdvanceOnly, 0, 1, Words(1, 3, -20))),
            Lookup(1, 0, Node(2, Coverage(3), XPlacementAndAdvance, 1, 7, 9)));
        var random = new Random(1);

        for (int attempt = 0; attempt < 5000; attempt++)
        {
            byte[] corrupt = attempt % 2 == 0
                ? table[..random.Next(10, table.Length)]
                : (byte[])table.Clone();
            for (int i = 0; i < 3; i++)
                corrupt[random.Next(corrupt.Length)] = (byte)random.Next(256);

            GlyphPositioning.TryCreate(corrupt, 0, Gdef(marks: [100]))?
                .Position(Run(1, 100, 1, 3), [0, 1, 2], _ => Advance);
        }
    }

    // ---------------------------------------------------------------
    //  Builders
    // ---------------------------------------------------------------

    /// <summary>One mark class: the mark's anchor is (10, 20), the target's (300, 700).</summary>
    private static byte[] Attachment(int type, int mark, int target)
    {
        byte[] markAnchor = Words(1, 10, 20);
        byte[] targetAnchor = Words(1, 300, 700);
        byte[] markArray = Node(1, 0, markAnchor);
        byte[] targetArray = Node(1, targetAnchor);
        return Lookup(type, 0, Node(1, Coverage(mark), Coverage(target), 1, markArray, targetArray));
    }

    private static List<ShapingGlyph> Run(params int[] ids) =>
        [.. ids.Select((id, i) => new ShapingGlyph((ushort)id, i))];

    private static GlyphPositioning Gpos(GlyphDefinitions definitions, params byte[][] lookups) =>
        GlyphPositioning.TryCreate(LayoutBytes(lookups), 0, definitions)!;

    private static List<ShapingGlyph> Position(byte[] lookup, params int[] ids) =>
        Position(lookup, GlyphDefinitions.Empty, ids);

    private static List<ShapingGlyph> Position(byte[] lookup, GlyphDefinitions definitions, params int[] ids)
    {
        List<ShapingGlyph> glyphs = Run(ids);
        Gpos(definitions, lookup).Position(glyphs, [0], _ => Advance);
        return glyphs;
    }
}
