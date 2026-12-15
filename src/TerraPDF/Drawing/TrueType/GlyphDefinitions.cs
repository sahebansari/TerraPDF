namespace TerraPDF.Drawing.TrueType;

/// <summary>
/// The parts of a font's <c>GDEF</c> table that decide which glyphs a lookup skips:
/// glyph classes, mark attachment classes and mark filtering sets. A font without the
/// table classifies no glyphs, so nothing is skipped.
/// </summary>
internal sealed class GlyphDefinitions
{
    private const int IgnoreBaseGlyphs = 0x0002;
    private const int IgnoreLigatures = 0x0004;
    private const int IgnoreMarks = 0x0008;
    private const int UseMarkFilteringSet = 0x0010;

    private const int BaseClass = 1;
    private const int LigatureClass = 2;
    private const int MarkClass = 3;

    private readonly byte[] _data;
    private readonly int _glyphClasses;      // 0 when absent
    private readonly int _markAttachClasses; // 0 when absent
    private readonly int _markSets;          // 0 when absent

    private GlyphDefinitions(byte[] data, int glyphClasses, int markAttachClasses, int markSets)
    {
        _data              = data;
        _glyphClasses      = glyphClasses;
        _markAttachClasses = markAttachClasses;
        _markSets          = markSets;
    }

    internal static GlyphDefinitions Empty { get; } = new([], 0, 0, 0);

    /// <summary>Reads the <c>GDEF</c> header at <paramref name="table"/>; a truncated header yields <see cref="Empty"/>.</summary>
    internal static GlyphDefinitions Create(byte[] data, int table)
    {
        try
        {
            int At(int field)
            {
                int offset = OpenTypeLayout.U16(data, table + field);
                return offset == 0 ? 0 : table + offset;
            }

            bool hasMarkSets = OpenTypeLayout.U16(data, table + 2) >= 2; // minor version
            return new GlyphDefinitions(data, At(4), At(10), hasMarkSets ? At(12) : 0);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Empty;
        }
    }

    /// <summary>
    /// True when a lookup with <paramref name="lookupFlag"/> (and, if it uses one,
    /// <paramref name="markFilteringSet"/>) passes over <paramref name="glyph"/>.
    /// </summary>
    internal bool IsSkipped(ushort glyph, int lookupFlag, int markFilteringSet)
    {
        if (lookupFlag == 0 || _glyphClasses == 0) return false;

        switch (OpenTypeLayout.ClassOf(_data, _glyphClasses, glyph))
        {
            case BaseClass:
                return (lookupFlag & IgnoreBaseGlyphs) != 0;
            case LigatureClass:
                return (lookupFlag & IgnoreLigatures) != 0;
            case MarkClass:
                if ((lookupFlag & IgnoreMarks) != 0) return true;
                if ((lookupFlag & UseMarkFilteringSet) != 0) return !IsInMarkSet(glyph, markFilteringSet);
                int attachType = lookupFlag >> 8;
                return attachType != 0 &&
                    (_markAttachClasses == 0 || OpenTypeLayout.ClassOf(_data, _markAttachClasses, glyph) != attachType);
            default:
                return false;
        }
    }

    /// <summary>True when <c>GDEF</c> classifies <paramref name="glyph"/> as a mark.</summary>
    internal bool IsMark(ushort glyph) =>
        _glyphClasses != 0 && OpenTypeLayout.ClassOf(_data, _glyphClasses, glyph) == MarkClass;

    private bool IsInMarkSet(ushort glyph, int set)
    {
        if (_markSets == 0 || set < 0 || set >= OpenTypeLayout.U16(_data, _markSets + 2)) return false;
        int coverage = _markSets + OpenTypeLayout.Offset32(_data, _markSets + 4 + set * 4);
        return OpenTypeLayout.CoverageIndex(_data, coverage, glyph) >= 0;
    }
}
