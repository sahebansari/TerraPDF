using System.Numerics;
using static TerraPDF.Drawing.TrueType.OpenTypeLayout;

namespace TerraPDF.Drawing.TrueType;

/// <summary>
/// Applies a font's <c>GPOS</c> lookups to a run of left-to-right glyphs: single
/// (type 1) and pair (2) adjustment, mark-to-base (4) and mark-to-mark (6) attachment,
/// and context (7) and chained context (8) positioning, including extension (9)
/// subtables. Cursive (3) and mark-to-ligature (5) attachment, vertical advances and
/// device tables are not implemented.
/// </summary>
internal sealed class GlyphPositioning : LookupTable
{
    private const int SingleType = 1;
    private const int PairType = 2;
    private const int MarkToBaseType = 4;
    private const int MarkToMarkType = 6;
    private const int ContextType = 7;
    private const int ChainedContextType = 8;
    private const int ExtensionType = 9;

    // ValueRecord format bits.
    private const int XPlacement = 0x0001;
    private const int YPlacement = 0x0002;
    private const int XAdvance = 0x0004;

    private GlyphPositioning(byte[] data, int table, GlyphDefinitions definitions)
        : base(data, table, definitions, ContextType, ChainedContextType, ExtensionType)
    {
    }

    /// <summary>Returns a reader for the <c>GPOS</c> table at <paramref name="table"/>, or <c>null</c> if its header is truncated.</summary>
    internal static GlyphPositioning? TryCreate(byte[] data, int table, GlyphDefinitions definitions)
    {
        try
        {
            return new GlyphPositioning(data, table, definitions);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>
    /// Applies <paramref name="lookups"/> and then places attached marks. On return each
    /// glyph's offsets are relative to the pen position its predecessors' advances give.
    /// <paramref name="advance"/> returns a glyph's own advance in font design units.
    /// </summary>
    internal void Position(List<ShapingGlyph> glyphs, ReadOnlySpan<int> lookups, Func<ushort, int> advance)
    {
        Apply(glyphs, lookups);

        // A mark's anchor offset is relative to its base glyph's origin. Bases come
        // first, so one pass also resolves marks attached to other marks.
        for (int i = 0; i < glyphs.Count; i++)
        {
            ShapingGlyph mark = glyphs[i];
            int target = i - mark.AttachedBack;
            if (mark.AttachedBack == 0 || target < 0) continue;

            int x = mark.XOffset + glyphs[target].XOffset;
            for (int j = target; j < i; j++)
                x -= advance(glyphs[j].Id) + glyphs[j].AdvanceAdjust;

            glyphs[i] = mark with { XOffset = x, YOffset = mark.YOffset + glyphs[target].YOffset };
        }
    }

    protected override bool ApplySubtable(Run run, in Lookup lookup, int type, int subtable,
        int position, uint mask, out int next)
    {
        next = position + 1;
        return type switch
        {
            SingleType     => ApplySingle(run, subtable, position),
            PairType       => ApplyPair(run, lookup, subtable, position, mask, out next),
            MarkToBaseType => ApplyAttachment(run, lookup, subtable, position, toMark: false),
            MarkToMarkType => ApplyAttachment(run, lookup, subtable, position, toMark: true),
            _              => false,
        };
    }

    // --------------------------------------------------------------
    //  Single and pair adjustment
    // --------------------------------------------------------------

    private static int ValueSize(int format) => 2 * BitOperations.PopCount((uint)format);

    private void Adjust(Run run, int position, int record, int format)
    {
        int x = 0, y = 0, advance = 0;
        if ((format & XPlacement) != 0) { x = I16(Data, record); record += 2; }
        if ((format & YPlacement) != 0) { y = I16(Data, record); record += 2; }
        if ((format & XAdvance) != 0) advance = I16(Data, record);

        ShapingGlyph glyph = run.Glyphs[position];
        run.Glyphs[position] = glyph with
        {
            XOffset       = glyph.XOffset + x,
            YOffset       = glyph.YOffset + y,
            AdvanceAdjust = glyph.AdvanceAdjust + advance,
        };
    }

    private bool ApplySingle(Run run, int subtable, int position)
    {
        int format = U16(Data, subtable);
        int index = CoverageIndex(Data, subtable + U16(Data, subtable + 2), run.Glyphs[position].Id);
        if (index < 0) return false;

        int valueFormat = U16(Data, subtable + 4);
        if (format == 1)
            Adjust(run, position, subtable + 6, valueFormat);
        else if (format == 2 && index < U16(Data, subtable + 6))
            Adjust(run, position, subtable + 8 + index * ValueSize(valueFormat), valueFormat);
        else
            return false;
        return true;
    }

    private bool ApplyPair(Run run, in Lookup lookup, int subtable, int position, uint mask, out int next)
    {
        next = position + 1;
        int format = U16(Data, subtable);
        ushort first = run.Glyphs[position].Id;
        int index = CoverageIndex(Data, subtable + U16(Data, subtable + 2), first);
        if (index < 0) return false;

        int secondPosition = Step(run, lookup, position, 1);
        if (secondPosition < 0 || (run.Glyphs[secondPosition].Mask & mask) == 0) return false;
        ushort second = run.Glyphs[secondPosition].Id;

        int format1 = U16(Data, subtable + 4);
        int format2 = U16(Data, subtable + 6);
        int size = ValueSize(format1) + ValueSize(format2);
        int record;

        if (format == 1)
        {
            if (index >= U16(Data, subtable + 8)) return false;
            record = FindPair(subtable + U16(Data, subtable + 10 + index * 2), second, 2 + size);
            if (record < 0) return false;
        }
        else if (format == 2)
        {
            int class1 = ClassOf(Data, subtable + U16(Data, subtable + 8), first);
            int class2 = ClassOf(Data, subtable + U16(Data, subtable + 10), second);
            int class1Count = U16(Data, subtable + 12);
            int class2Count = U16(Data, subtable + 14);
            if (class1 >= class1Count || class2 >= class2Count) return false;
            record = checked(subtable + 16 + (class1 * class2Count + class2) * size);
        }
        else
        {
            return false;
        }

        Adjust(run, position, record, format1);
        Adjust(run, secondPosition, record + ValueSize(format1), format2);
        // A second glyph that was adjusted does not start a pair of its own.
        next = format2 != 0 ? secondPosition + 1 : secondPosition;
        return true;
    }

    /// <summary>Returns where the values for <paramref name="second"/> start in a pair set, or -1.</summary>
    private int FindPair(int pairSet, ushort second, int recordSize)
    {
        int low = 0;
        int high = U16(Data, pairSet) - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            int record = pairSet + 2 + middle * recordSize;
            int glyph = U16(Data, record);
            if (second < glyph) high = middle - 1;
            else if (second > glyph) low = middle + 1;
            else return record + 2;
        }
        return -1;
    }

    // --------------------------------------------------------------
    //  Mark attachment
    // --------------------------------------------------------------

    private bool ApplyAttachment(Run run, in Lookup lookup, int subtable, int position, bool toMark)
    {
        if (U16(Data, subtable) != 1) return false;

        ShapingGlyph mark = run.Glyphs[position];
        int markIndex = CoverageIndex(Data, subtable + U16(Data, subtable + 2), mark.Id);
        if (markIndex < 0) return false;

        // A base is the nearest earlier glyph that is not itself a mark; a mark to
        // attach to is the nearest earlier glyph the lookup does not skip.
        int target;
        if (toMark)
        {
            target = Step(run, lookup, position, -1);
            if (target >= 0 && !Definitions.IsMark(run.Glyphs[target].Id)) return false;
        }
        else
        {
            target = position - 1;
            while (target >= 0 && Definitions.IsMark(run.Glyphs[target].Id)) target--;
        }
        if (target < 0) return false;

        int targetIndex = CoverageIndex(Data, subtable + U16(Data, subtable + 4), run.Glyphs[target].Id);
        if (targetIndex < 0) return false;

        int classCount = U16(Data, subtable + 6);
        int markArray = subtable + U16(Data, subtable + 8);
        int targetArray = subtable + U16(Data, subtable + 10);
        if (markIndex >= U16(Data, markArray) || targetIndex >= U16(Data, targetArray)) return false;

        int markRecord = markArray + 2 + markIndex * 4;
        int markClass = U16(Data, markRecord);
        if (markClass >= classCount) return false;

        int targetAnchor = U16(Data, targetArray + 2 + (targetIndex * classCount + markClass) * 2);
        if (targetAnchor == 0) return false;

        // Every anchor format starts with its format number, then x and y.
        int from = markArray + U16(Data, markRecord + 2);
        int to = targetArray + targetAnchor;
        run.Glyphs[position] = mark with
        {
            XOffset      = I16(Data, to + 2) - I16(Data, from + 2),
            YOffset      = I16(Data, to + 4) - I16(Data, from + 4),
            AttachedBack = position - target,
        };
        return true;
    }
}
