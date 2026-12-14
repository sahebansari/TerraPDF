using static TerraPDF.Drawing.TrueType.OpenTypeLayout;

namespace TerraPDF.Drawing.TrueType;

/// <summary>
/// One glyph in a run being shaped. <paramref name="Cluster"/> is the source position the
/// glyph came from (merged to the lowest one when glyphs combine). <paramref name="Mask"/>
/// selects which features may start on, or consume, the glyph. The offsets and advance
/// adjustment are filled in by <see cref="GlyphPositioning"/>, in font design units.
/// </summary>
internal readonly record struct ShapingGlyph(ushort Id, int Cluster, uint Mask = uint.MaxValue)
{
    internal int XOffset { get; init; }
    internal int YOffset { get; init; }
    internal int AdvanceAdjust { get; init; }

    /// <summary>For an attached mark, how many glyphs back the glyph it attaches to is; otherwise 0.</summary>
    internal int AttachedBack { get; init; }
}

/// <summary>
/// The machinery <c>GSUB</c> and <c>GPOS</c> share: script and feature selection, the
/// lookup list, extension subtables, lookup flags, and context and chained context rules
/// (all three formats of each).
/// <para>
/// The table is read on demand and never modified, so one instance is safe to share
/// between threads. Malformed data never throws: the run is left as it was.
/// </para>
/// </summary>
internal abstract class LookupTable
{
    // Limits that keep a hostile font from recursing or growing without bound. The
    // budget counts only lookups started by context rules, so a font with many
    // ordinary lookups is never cut short.
    private const int MaxNesting = 6;
    private const int MinNestedLookups = 1024;
    private const int NestedLookupsPerGlyph = 64;

    private readonly int _scriptList;
    private readonly int _featureList;
    private readonly int _lookupList;
    private readonly int _contextType;
    private readonly int _chainedContextType;
    private readonly int _extensionType;

    /// <summary>Reads the header at <paramref name="table"/>; throws <see cref="ArgumentOutOfRangeException"/> if truncated.</summary>
    protected LookupTable(byte[] data, int table, GlyphDefinitions definitions,
        int contextType, int chainedContextType, int extensionType)
    {
        Data                = data;
        Definitions         = definitions;
        _scriptList         = table + U16(data, table + 4);
        _featureList        = table + U16(data, table + 6);
        _lookupList         = table + U16(data, table + 8);
        _contextType        = contextType;
        _chainedContextType = chainedContextType;
        _extensionType      = extensionType;
    }

    protected byte[] Data { get; }

    protected GlyphDefinitions Definitions { get; }

    // --------------------------------------------------------------
    //  Script and feature selection
    // --------------------------------------------------------------

    /// <summary>
    /// Returns the lookup indices, in the order they must be applied, of
    /// <paramref name="feature"/> in the default language system of the first script in
    /// <paramref name="scripts"/> that the font defines. Empty when there is none.
    /// </summary>
    internal int[] GetFeatureLookups(ReadOnlySpan<string> scripts, string feature)
    {
        try
        {
            int script = FindScript(scripts);
            if (script < 0) return [];

            int defaultLangSys = U16(Data, script);
            if (defaultLangSys == 0) return [];

            int langSys = script + defaultLangSys;
            int featureCount = U16(Data, _featureList);
            var lookups = new SortedSet<int>();
            for (int i = 0; i < U16(Data, langSys + 4); i++)
            {
                int index = U16(Data, langSys + 6 + i * 2);
                if (index >= featureCount) continue;

                int record = _featureList + 2 + index * 6;
                if (!TagEquals(Data, record, feature)) continue;

                int table = _featureList + U16(Data, record + 4);
                for (int l = 0; l < U16(Data, table + 2); l++)
                    lookups.Add(U16(Data, table + 4 + l * 2));
            }
            return [.. lookups];
        }
        catch (ArgumentOutOfRangeException)
        {
            return [];
        }
    }

    private int FindScript(ReadOnlySpan<string> scripts)
    {
        int count = U16(Data, _scriptList);
        foreach (string tag in scripts)
        {
            for (int i = 0; i < count; i++)
            {
                int record = _scriptList + 2 + i * 6;
                if (TagEquals(Data, record, tag))
                    return _scriptList + U16(Data, record + 4);
            }
        }
        return -1;
    }

    // --------------------------------------------------------------
    //  Application
    // --------------------------------------------------------------

    /// <summary>
    /// Applies <paramref name="lookups"/> to <paramref name="glyphs"/> in the order given,
    /// each one across the whole run. Only glyphs sharing a bit with
    /// <paramref name="mask"/> can be matched as input.
    /// </summary>
    internal void Apply(List<ShapingGlyph> glyphs, ReadOnlySpan<int> lookups, uint mask = uint.MaxValue)
    {
        if (glyphs.Count == 0 || lookups.Length == 0) return;

        ShapingGlyph[] original = [.. glyphs];
        var run = new Run(glyphs, Math.Max(MinNestedLookups, glyphs.Count * NestedLookupsPerGlyph));
        try
        {
            foreach (int index in lookups)
            {
                if (!TryGetLookup(index, out Lookup lookup)) continue;

                int position = 0;
                while (position < glyphs.Count)
                {
                    ShapingGlyph glyph = glyphs[position];
                    int before = glyphs.Count;
                    // Staying put is only safe when glyphs were removed; otherwise move on.
                    if ((glyph.Mask & mask) != 0 && !IsSkipped(glyph.Id, lookup) &&
                        ApplyAt(run, lookup, position, mask, 0, out int next) &&
                        (next > position || glyphs.Count < before))
                        position = next;
                    else
                        position++;
                }
            }
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or OverflowException)
        {
            glyphs.Clear();
            glyphs.AddRange(original);
        }
    }

    private bool TryGetLookup(int index, out Lookup lookup)
    {
        lookup = default;
        if (index < 0 || index >= U16(Data, _lookupList)) return false;

        int offset = _lookupList + U16(Data, _lookupList + 2 + index * 2);
        int flag = U16(Data, offset + 2);
        int subtables = U16(Data, offset + 4);
        int markSet = (flag & 0x10) != 0 ? U16(Data, offset + 6 + subtables * 2) : -1;
        lookup = new Lookup(offset, U16(Data, offset), flag, subtables, markSet);
        return true;
    }

    protected bool IsSkipped(ushort glyph, in Lookup lookup) =>
        Definitions.IsSkipped(glyph, lookup.Flag, lookup.MarkSet);

    /// <summary>Tries each subtable of <paramref name="lookup"/> at <paramref name="position"/>; the first that matches wins.</summary>
    private bool ApplyAt(Run run, in Lookup lookup, int position, uint mask, int depth, out int next)
    {
        next = position + 1;
        for (int s = 0; s < lookup.SubtableCount; s++)
        {
            int subtable = lookup.Offset + U16(Data, lookup.Offset + 6 + s * 2);
            int type = lookup.Type;
            if (type == _extensionType)
            {
                type = U16(Data, subtable + 2);
                subtable += Offset32(Data, subtable + 4);
            }

            bool applied =
                type == _contextType ? ApplyContext(run, lookup, subtable, position, mask, depth, false, out next)
                : type == _chainedContextType ? ApplyContext(run, lookup, subtable, position, mask, depth, true, out next)
                : ApplySubtable(run, lookup, type, subtable, position, mask, out next);
            if (applied) return true;
            next = position + 1;
        }
        return false;
    }

    /// <summary>
    /// Applies one subtable of a type other than context, chained context or extension.
    /// On success <paramref name="next"/> is the position to carry on from.
    /// </summary>
    protected abstract bool ApplySubtable(Run run, in Lookup lookup, int type, int subtable,
        int position, uint mask, out int next);

    // --------------------------------------------------------------
    //  Context and chained context
    // --------------------------------------------------------------

    private bool ApplyContext(Run run, in Lookup lookup, int subtable, int position, uint mask,
        int depth, bool chained, out int next)
    {
        next = position + 1;
        int format = U16(Data, subtable);
        ushort first = run.Glyphs[position].Id;

        if (format == 3)
            return ApplyCoverageRule(run, lookup, subtable, position, mask, depth, chained, out next);
        if (format is not (1 or 2)) return false;

        int coverageIndex = CoverageIndex(Data, subtable + U16(Data, subtable + 2), first);
        if (coverageIndex < 0) return false;

        // Format 1 matches glyph IDs; format 2 matches classes and selects rules by
        // the class of the first glyph.
        int backtrackClasses = 0, inputClasses = 0, lookaheadClasses = 0;
        int ruleSets;
        int ruleSetIndex;
        if (format == 1)
        {
            ruleSets = subtable + 4;
            ruleSetIndex = coverageIndex;
        }
        else
        {
            if (chained)
            {
                backtrackClasses = subtable + U16(Data, subtable + 4);
                inputClasses     = subtable + U16(Data, subtable + 6);
                lookaheadClasses = subtable + U16(Data, subtable + 8);
                ruleSets = subtable + 10;
            }
            else
            {
                inputClasses = subtable + U16(Data, subtable + 4);
                ruleSets = subtable + 6;
            }
            ruleSetIndex = ClassOf(Data, inputClasses, first);
        }

        if (ruleSetIndex >= U16(Data, ruleSets)) return false;
        int ruleSetOffset = U16(Data, ruleSets + 2 + ruleSetIndex * 2);
        if (ruleSetOffset == 0) return false;

        int ruleSet = subtable + ruleSetOffset;
        MatchKind kind = format == 1 ? MatchKind.Glyph : MatchKind.Class;
        for (int r = 0; r < U16(Data, ruleSet); r++)
        {
            int cursor = ruleSet + U16(Data, ruleSet + 2 + r * 2);
            Sequence backtrack = default, lookahead = default, input;
            int recordCount, records;

            if (chained)
            {
                int count = U16(Data, cursor);
                backtrack = new Sequence(kind, cursor + 2, count, backtrackClasses);
                cursor += 2 + count * 2;

                count = U16(Data, cursor) - 1; // the first glyph is already matched
                input = new Sequence(kind, cursor + 2, count, inputClasses);
                cursor += 2 + count * 2;

                count = U16(Data, cursor);
                lookahead = new Sequence(kind, cursor + 2, count, lookaheadClasses);
                cursor += 2 + count * 2;

                recordCount = U16(Data, cursor);
                records = cursor + 2;
            }
            else
            {
                int count = U16(Data, cursor) - 1;
                recordCount = U16(Data, cursor + 2);
                input = new Sequence(kind, cursor + 4, count, inputClasses);
                records = cursor + 4 + count * 2;
            }

            if (TryMatchRule(run, lookup, position, mask, backtrack, input, lookahead, out List<int>? matched))
            {
                next = ApplyRecords(run, matched, records, recordCount, depth);
                return true;
            }
        }
        return false;
    }

    /// <summary>Format 3: a single rule whose every position is a Coverage table.</summary>
    private bool ApplyCoverageRule(Run run, in Lookup lookup, int subtable, int position, uint mask,
        int depth, bool chained, out int next)
    {
        next = position + 1;
        Sequence backtrack = default, lookahead = default;
        int cursor = subtable + 2;
        int inputCount, inputOffsets, recordCount, records;

        if (chained)
        {
            int count = U16(Data, cursor);
            backtrack = new Sequence(MatchKind.Coverage, cursor + 2, count, subtable);
            cursor += 2 + count * 2;

            inputCount = U16(Data, cursor);
            inputOffsets = cursor + 2;
            cursor += 2 + inputCount * 2;

            count = U16(Data, cursor);
            lookahead = new Sequence(MatchKind.Coverage, cursor + 2, count, subtable);
            cursor += 2 + count * 2;

            recordCount = U16(Data, cursor);
            records = cursor + 2;
        }
        else
        {
            inputCount = U16(Data, cursor);
            recordCount = U16(Data, cursor + 2);
            inputOffsets = cursor + 4;
            records = inputOffsets + inputCount * 2;
        }

        if (inputCount == 0 ||
            CoverageIndex(Data, subtable + U16(Data, inputOffsets), run.Glyphs[position].Id) < 0)
            return false;

        var input = new Sequence(MatchKind.Coverage, inputOffsets + 2, inputCount - 1, subtable);
        if (!TryMatchRule(run, lookup, position, mask, backtrack, input, lookahead, out List<int>? matched))
            return false;

        next = ApplyRecords(run, matched, records, recordCount, depth);
        return true;
    }

    /// <summary>Runs a matched rule's nested lookups and returns the position following the input.</summary>
    private int ApplyRecords(Run run, List<int> matched, int records, int recordCount, int depth)
    {
        int end = matched[^1] + 1;
        if (depth >= MaxNesting) return end;

        for (int r = 0; r < recordCount && run.NestedLookupsLeft > 0; r++)
        {
            int sequenceIndex = U16(Data, records + r * 4);
            if (sequenceIndex >= matched.Count) continue;

            int position = matched[sequenceIndex];
            if (position >= run.Glyphs.Count ||
                !TryGetLookup(U16(Data, records + r * 4 + 2), out Lookup nested))
                continue;

            run.NestedLookupsLeft--;
            int before = run.Glyphs.Count;
            if (!ApplyAt(run, nested, position, uint.MaxValue, depth + 1, out _)) continue;

            int delta = run.Glyphs.Count - before;
            if (delta == 0) continue;

            // Keep the remaining input positions pointing at the same glyphs.
            end = Math.Max(position, end + delta);
            int following = sequenceIndex + 1;
            if (delta > 0)
            {
                for (int i = 0; i < delta; i++)
                    matched.Insert(following + i, position + 1 + i);
                following += delta;
            }
            else
            {
                matched.RemoveRange(following, Math.Min(-delta, matched.Count - following));
            }
            for (int i = following; i < matched.Count; i++)
                matched[i] += delta;
        }
        return end;
    }

    // --------------------------------------------------------------
    //  Matching
    // --------------------------------------------------------------

    private bool TryMatchRule(Run run, in Lookup lookup, int position, uint mask,
        in Sequence backtrack, in Sequence input, in Sequence lookahead,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out List<int>? matched)
    {
        if (!TryMatchInput(run, lookup, position, mask, input, out matched)) return false;

        // Backtrack values are listed from the glyph nearest the input outwards.
        int index = position;
        for (int i = 0; i < backtrack.Count; i++)
        {
            index = Step(run, lookup, index, -1);
            if (index < 0 || !Matches(backtrack, i, run.Glyphs[index].Id)) return false;
        }

        index = matched[^1];
        for (int i = 0; i < lookahead.Count; i++)
        {
            index = Step(run, lookup, index, 1);
            if (index < 0 || !Matches(lookahead, i, run.Glyphs[index].Id)) return false;
        }
        return true;
    }

    /// <summary>Matches <paramref name="rest"/> after the glyph at <paramref name="position"/> and returns every input position.</summary>
    protected bool TryMatchInput(Run run, in Lookup lookup, int position, uint mask, in Sequence rest,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out List<int>? matched)
    {
        matched = null;
        if (rest.Count < 0 || rest.Count >= run.Glyphs.Count - position) return false;

        var positions = new List<int>(rest.Count + 1) { position };
        int index = position;
        for (int i = 0; i < rest.Count; i++)
        {
            index = Step(run, lookup, index, 1);
            if (index < 0 || (run.Glyphs[index].Mask & mask) == 0 || !Matches(rest, i, run.Glyphs[index].Id))
                return false;
            positions.Add(index);
        }
        matched = positions;
        return true;
    }

    /// <summary>Returns the next position in <paramref name="direction"/> that the lookup does not skip, or -1.</summary>
    protected int Step(Run run, in Lookup lookup, int index, int direction)
    {
        for (index += direction; index >= 0 && index < run.Glyphs.Count; index += direction)
        {
            if (!IsSkipped(run.Glyphs[index].Id, lookup)) return index;
        }
        return -1;
    }

    private bool Matches(in Sequence sequence, int i, ushort glyph)
    {
        int value = U16(Data, sequence.Values + i * 2);
        return sequence.Kind switch
        {
            MatchKind.Glyph => glyph == value,
            MatchKind.Class => ClassOf(Data, sequence.Base, glyph) == value,
            _               => CoverageIndex(Data, sequence.Base + value, glyph) >= 0,
        };
    }

    protected enum MatchKind { Glyph, Class, Coverage }

    /// <summary>
    /// A rule's array of 16-bit values. <paramref name="Base"/> is the class definition
    /// table for class matching, or the subtable the coverage offsets are relative to.
    /// </summary>
    protected readonly record struct Sequence(MatchKind Kind, int Values, int Count, int Base);

    protected readonly record struct Lookup(int Offset, int Type, int Flag, int SubtableCount, int MarkSet);

    /// <summary>The state of one <see cref="Apply"/> call.</summary>
    protected sealed class Run(List<ShapingGlyph> glyphs, int nestedLookups)
    {
        internal List<ShapingGlyph> Glyphs { get; } = glyphs;
        internal int NestedLookupsLeft { get; set; } = nestedLookups;
    }
}
