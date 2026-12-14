using static TerraPDF.Drawing.TrueType.OpenTypeLayout;

namespace TerraPDF.Drawing.TrueType;

/// <summary>
/// Applies a font's <c>GSUB</c> lookups to a run of glyphs, independent of script:
/// single (type 1), multiple (2), ligature (4), context (5) and chained context (6)
/// substitution, including extension (7) subtables and lookup flags. Alternate (3) and
/// reverse chaining (8) substitution are not implemented and leave glyphs unchanged.
/// </summary>
internal sealed class GlyphSubstitution : LookupTable
{
    private const int SingleType = 1;
    private const int MultipleType = 2;
    private const int LigatureType = 4;
    private const int ContextType = 5;
    private const int ChainedContextType = 6;
    private const int ExtensionType = 7;

    private const int MaxGlyphs = 4096;

    private GlyphSubstitution(byte[] data, int table, GlyphDefinitions definitions)
        : base(data, table, definitions, ContextType, ChainedContextType, ExtensionType)
    {
    }

    /// <summary>Returns a reader for the <c>GSUB</c> table at <paramref name="table"/>, or <c>null</c> if its header is truncated.</summary>
    internal static GlyphSubstitution? TryCreate(byte[] data, int table, GlyphDefinitions definitions)
    {
        try
        {
            return new GlyphSubstitution(data, table, definitions);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    protected override bool ApplySubtable(Run run, in Lookup lookup, int type, int subtable,
        int position, uint mask, out int next)
    {
        next = position + 1;
        return type switch
        {
            SingleType   => ApplySingle(run, subtable, position),
            MultipleType => ApplyMultiple(run, subtable, position, out next),
            LigatureType => ApplyLigature(run, lookup, subtable, position, mask),
            _            => false,
        };
    }

    private bool ApplySingle(Run run, int subtable, int position)
    {
        ShapingGlyph glyph = run.Glyphs[position];
        int format = U16(Data, subtable);
        int index = CoverageIndex(Data, subtable + U16(Data, subtable + 2), glyph.Id);
        if (index < 0) return false;

        int substitute;
        if (format == 1)
            substitute = (glyph.Id + I16(Data, subtable + 4)) & 0xFFFF;
        else if (format == 2 && index < U16(Data, subtable + 4))
            substitute = U16(Data, subtable + 6 + index * 2);
        else
            return false;

        run.Glyphs[position] = glyph with { Id = (ushort)substitute };
        return true;
    }

    private bool ApplyMultiple(Run run, int subtable, int position, out int next)
    {
        next = position + 1;
        ShapingGlyph glyph = run.Glyphs[position];
        if (U16(Data, subtable) != 1) return false;

        int index = CoverageIndex(Data, subtable + U16(Data, subtable + 2), glyph.Id);
        if (index < 0 || index >= U16(Data, subtable + 4)) return false;

        int sequence = subtable + U16(Data, subtable + 6 + index * 2);
        int count = U16(Data, sequence);
        if (run.Glyphs.Count - 1 + count > MaxGlyphs) return false;

        var substitutes = new ShapingGlyph[count];
        for (int i = 0; i < count; i++)
            substitutes[i] = glyph with { Id = (ushort)U16(Data, sequence + 2 + i * 2) };

        run.Glyphs.RemoveAt(position);
        run.Glyphs.InsertRange(position, substitutes);
        next = position + count;
        return true;
    }

    private bool ApplyLigature(Run run, in Lookup lookup, int subtable, int position, uint mask)
    {
        if (U16(Data, subtable) != 1) return false;

        List<ShapingGlyph> glyphs = run.Glyphs;
        int index = CoverageIndex(Data, subtable + U16(Data, subtable + 2), glyphs[position].Id);
        if (index < 0 || index >= U16(Data, subtable + 4)) return false;

        int set = subtable + U16(Data, subtable + 6 + index * 2);
        // The font lists ligatures in order of preference, so the first full match wins.
        for (int l = 0; l < U16(Data, set); l++)
        {
            int ligature = set + U16(Data, set + 2 + l * 2);
            var components = new Sequence(MatchKind.Glyph, ligature + 4, U16(Data, ligature + 2) - 1, 0);
            if (!TryMatchInput(run, lookup, position, mask, components, out List<int>? matched))
                continue;

            int last = matched[^1];
            int cluster = glyphs[position].Cluster;
            for (int i = position; i <= last; i++)
                cluster = Math.Min(cluster, glyphs[i].Cluster);
            // Skipped glyphs between the components stay, and join the same cluster.
            for (int i = position; i <= last; i++)
                glyphs[i] = glyphs[i] with { Cluster = cluster };

            glyphs[position] = glyphs[position] with { Id = (ushort)U16(Data, ligature) };
            for (int i = matched.Count - 1; i > 0; i--)
                glyphs.RemoveAt(matched[i]);
            return true;
        }
        return false;
    }
}
