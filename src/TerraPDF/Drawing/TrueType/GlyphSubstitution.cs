using static TerraPDF.Drawing.TrueType.OpenTypeLayout;

namespace TerraPDF.Drawing.TrueType;

/// <summary>
/// One glyph in a run being shaped. <paramref name="Cluster"/> is the source position the
/// glyph came from (merged to the lowest one when glyphs combine). <paramref name="Mask"/>
/// selects which features may start on, or consume, the glyph.
/// </summary>
internal readonly record struct ShapingGlyph(ushort Id, int Cluster, uint Mask = uint.MaxValue);

/// <summary>
/// Applies a font's <c>GSUB</c> lookups to a run of glyphs, independent of script:
/// single (type 1), multiple (2), ligature (4), context (5) and chained context (6)
/// substitution, including extension (7) subtables and lookup flags. Alternate (3) and
/// reverse chaining (8) substitution are not implemented and leave glyphs unchanged.
/// <para>
/// The table is read on demand and never modified, so one instance is safe to share
/// between threads. Malformed data never throws: the run is left as it was.
/// </para>
/// </summary>
internal sealed class GlyphSubstitution
{
    private const int SingleType = 1;
    private const int MultipleType = 2;
    private const int LigatureType = 4;
    private const int ContextType = 5;
    private const int ChainedContextType = 6;
    private const int ExtensionType = 7;

    // Limits that keep a hostile font from recursing or growing without bound. The
    // budget counts only lookups started by context rules, so a font with many
    // ordinary lookups is never cut short.
    private const int MaxNesting = 6;
    private const int MaxGlyphs = 4096;
    private const int MinNestedLookups = 1024;
    private const int NestedLookupsPerGlyph = 64;

    private readonly byte[] _data;
    private readonly int _scriptList;
    private readonly int _featureList;
    private readonly int _lookupList;
    private readonly GlyphDefinitions _definitions;

    private GlyphSubstitution(byte[] data, int table, GlyphDefinitions definitions)
    {
        _data        = data;
        _scriptList  = table + U16(data, table + 4);
        _featureList = table + U16(data, table + 6);
        _lookupList  = table + U16(data, table + 8);
        _definitions = definitions;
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

            int defaultLangSys = U16(_data, script);
            if (defaultLangSys == 0) return [];

            int langSys = script + defaultLangSys;
            int featureCount = U16(_data, _featureList);
            var lookups = new SortedSet<int>();
            for (int i = 0; i < U16(_data, langSys + 4); i++)
            {
                int index = U16(_data, langSys + 6 + i * 2);
                if (index >= featureCount) continue;

                int record = _featureList + 2 + index * 6;
                if (!TagEquals(_data, record, feature)) continue;

                int table = _featureList + U16(_data, record + 4);
                for (int l = 0; l < U16(_data, table + 2); l++)
                    lookups.Add(U16(_data, table + 4 + l * 2));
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
        int count = U16(_data, _scriptList);
        foreach (string tag in scripts)
        {
            for (int i = 0; i < count; i++)
            {
                int record = _scriptList + 2 + i * 6;
                if (TagEquals(_data, record, tag))
                    return _scriptList + U16(_data, record + 4);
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
        if (index < 0 || index >= U16(_data, _lookupList)) return false;

        int offset = _lookupList + U16(_data, _lookupList + 2 + index * 2);
        int flag = U16(_data, offset + 2);
        int subtables = U16(_data, offset + 4);
        int markSet = (flag & 0x10) != 0 ? U16(_data, offset + 6 + subtables * 2) : -1;
        lookup = new Lookup(offset, U16(_data, offset), flag, subtables, markSet);
        return true;
    }

    private bool IsSkipped(ushort glyph, in Lookup lookup) =>
        _definitions.IsSkipped(glyph, lookup.Flag, lookup.MarkSet);

    /// <summary>Tries each subtable of <paramref name="lookup"/> at <paramref name="position"/>; the first that matches wins.</summary>
    private bool ApplyAt(Run run, in Lookup lookup, int position, uint mask, int depth, out int next)
    {
        next = position + 1;
        for (int s = 0; s < lookup.SubtableCount; s++)
        {
            int subtable = lookup.Offset + U16(_data, lookup.Offset + 6 + s * 2);
            int type = lookup.Type;
            if (type == ExtensionType)
            {
                type = U16(_data, subtable + 2);
                subtable += Offset32(_data, subtable + 4);
            }

            bool applied = type switch
            {
                SingleType         => ApplySingle(run, subtable, position),
                MultipleType       => ApplyMultiple(run, subtable, position, out next),
                LigatureType       => ApplyLigature(run, lookup, subtable, position, mask),
                ContextType        => ApplyContext(run, lookup, subtable, position, mask, depth, false, out next),
                ChainedContextType => ApplyContext(run, lookup, subtable, position, mask, depth, true, out next),
                _                  => false,
            };
            if (applied) return true;
            next = position + 1;
        }
        return false;
    }

    private bool ApplySingle(Run run, int subtable, int position)
    {
        ShapingGlyph glyph = run.Glyphs[position];
        int format = U16(_data, subtable);
        int index = CoverageIndex(_data, subtable + U16(_data, subtable + 2), glyph.Id);
        if (index < 0) return false;

        int substitute;
        if (format == 1)
            substitute = (glyph.Id + I16(_data, subtable + 4)) & 0xFFFF;
        else if (format == 2 && index < U16(_data, subtable + 4))
            substitute = U16(_data, subtable + 6 + index * 2);
        else
            return false;

        run.Glyphs[position] = glyph with { Id = (ushort)substitute };
        return true;
    }

    private bool ApplyMultiple(Run run, int subtable, int position, out int next)
    {
        next = position + 1;
        ShapingGlyph glyph = run.Glyphs[position];
        if (U16(_data, subtable) != 1) return false;

        int index = CoverageIndex(_data, subtable + U16(_data, subtable + 2), glyph.Id);
        if (index < 0 || index >= U16(_data, subtable + 4)) return false;

        int sequence = subtable + U16(_data, subtable + 6 + index * 2);
        int count = U16(_data, sequence);
        if (run.Glyphs.Count - 1 + count > MaxGlyphs) return false;

        var substitutes = new ShapingGlyph[count];
        for (int i = 0; i < count; i++)
            substitutes[i] = glyph with { Id = (ushort)U16(_data, sequence + 2 + i * 2) };

        run.Glyphs.RemoveAt(position);
        run.Glyphs.InsertRange(position, substitutes);
        next = position + count;
        return true;
    }

    private bool ApplyLigature(Run run, in Lookup lookup, int subtable, int position, uint mask)
    {
        if (U16(_data, subtable) != 1) return false;

        List<ShapingGlyph> glyphs = run.Glyphs;
        int index = CoverageIndex(_data, subtable + U16(_data, subtable + 2), glyphs[position].Id);
        if (index < 0 || index >= U16(_data, subtable + 4)) return false;

        int set = subtable + U16(_data, subtable + 6 + index * 2);
        // The font lists ligatures in order of preference, so the first full match wins.
        for (int l = 0; l < U16(_data, set); l++)
        {
            int ligature = set + U16(_data, set + 2 + l * 2);
            var components = new Sequence(MatchKind.Glyph, ligature + 4, U16(_data, ligature + 2) - 1, 0);
            if (!TryMatchInput(run, lookup, position, mask, components, out List<int>? matched))
                continue;

            int last = matched[^1];
            int cluster = glyphs[position].Cluster;
            for (int i = position; i <= last; i++)
                cluster = Math.Min(cluster, glyphs[i].Cluster);
            // Skipped glyphs between the components stay, and join the same cluster.
            for (int i = position; i <= last; i++)
                glyphs[i] = glyphs[i] with { Cluster = cluster };

            glyphs[position] = glyphs[position] with { Id = (ushort)U16(_data, ligature) };
            for (int i = matched.Count - 1; i > 0; i--)
                glyphs.RemoveAt(matched[i]);
            return true;
        }
        return false;
    }

    // --------------------------------------------------------------
    //  Context and chained context
    // --------------------------------------------------------------

    private bool ApplyContext(Run run, in Lookup lookup, int subtable, int position, uint mask,
        int depth, bool chained, out int next)
    {
        next = position + 1;
        int format = U16(_data, subtable);
        ushort first = run.Glyphs[position].Id;

        if (format == 3)
            return ApplyCoverageRule(run, lookup, subtable, position, mask, depth, chained, out next);
        if (format is not (1 or 2)) return false;

        int coverageIndex = CoverageIndex(_data, subtable + U16(_data, subtable + 2), first);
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
                backtrackClasses = subtable + U16(_data, subtable + 4);
                inputClasses     = subtable + U16(_data, subtable + 6);
                lookaheadClasses = subtable + U16(_data, subtable + 8);
                ruleSets = subtable + 10;
            }
            else
            {
                inputClasses = subtable + U16(_data, subtable + 4);
                ruleSets = subtable + 6;
            }
            ruleSetIndex = ClassOf(_data, inputClasses, first);
        }

        if (ruleSetIndex >= U16(_data, ruleSets)) return false;
        int ruleSetOffset = U16(_data, ruleSets + 2 + ruleSetIndex * 2);
        if (ruleSetOffset == 0) return false;

        int ruleSet = subtable + ruleSetOffset;
        MatchKind kind = format == 1 ? MatchKind.Glyph : MatchKind.Class;
        for (int r = 0; r < U16(_data, ruleSet); r++)
        {
            int cursor = ruleSet + U16(_data, ruleSet + 2 + r * 2);
            Sequence backtrack = default, lookahead = default, input;
            int recordCount, records;

            if (chained)
            {
                int count = U16(_data, cursor);
                backtrack = new Sequence(kind, cursor + 2, count, backtrackClasses);
                cursor += 2 + count * 2;

                count = U16(_data, cursor) - 1; // the first glyph is already matched
                input = new Sequence(kind, cursor + 2, count, inputClasses);
                cursor += 2 + count * 2;

                count = U16(_data, cursor);
                lookahead = new Sequence(kind, cursor + 2, count, lookaheadClasses);
                cursor += 2 + count * 2;

                recordCount = U16(_data, cursor);
                records = cursor + 2;
            }
            else
            {
                int count = U16(_data, cursor) - 1;
                recordCount = U16(_data, cursor + 2);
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
            int count = U16(_data, cursor);
            backtrack = new Sequence(MatchKind.Coverage, cursor + 2, count, subtable);
            cursor += 2 + count * 2;

            inputCount = U16(_data, cursor);
            inputOffsets = cursor + 2;
            cursor += 2 + inputCount * 2;

            count = U16(_data, cursor);
            lookahead = new Sequence(MatchKind.Coverage, cursor + 2, count, subtable);
            cursor += 2 + count * 2;

            recordCount = U16(_data, cursor);
            records = cursor + 2;
        }
        else
        {
            inputCount = U16(_data, cursor);
            recordCount = U16(_data, cursor + 2);
            inputOffsets = cursor + 4;
            records = inputOffsets + inputCount * 2;
        }

        if (inputCount == 0 ||
            CoverageIndex(_data, subtable + U16(_data, inputOffsets), run.Glyphs[position].Id) < 0)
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
            int sequenceIndex = U16(_data, records + r * 4);
            if (sequenceIndex >= matched.Count) continue;

            int position = matched[sequenceIndex];
            if (position >= run.Glyphs.Count ||
                !TryGetLookup(U16(_data, records + r * 4 + 2), out Lookup nested))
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
    private bool TryMatchInput(Run run, in Lookup lookup, int position, uint mask, in Sequence rest,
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
    private int Step(Run run, in Lookup lookup, int index, int direction)
    {
        for (index += direction; index >= 0 && index < run.Glyphs.Count; index += direction)
        {
            if (!IsSkipped(run.Glyphs[index].Id, lookup)) return index;
        }
        return -1;
    }

    private bool Matches(in Sequence sequence, int i, ushort glyph)
    {
        int value = U16(_data, sequence.Values + i * 2);
        return sequence.Kind switch
        {
            MatchKind.Glyph => glyph == value,
            MatchKind.Class => ClassOf(_data, sequence.Base, glyph) == value,
            _               => CoverageIndex(_data, sequence.Base + value, glyph) >= 0,
        };
    }

    private enum MatchKind { Glyph, Class, Coverage }

    /// <summary>
    /// A rule's array of 16-bit values. <paramref name="Base"/> is the class definition
    /// table for class matching, or the subtable the coverage offsets are relative to.
    /// </summary>
    private readonly record struct Sequence(MatchKind Kind, int Values, int Count, int Base);

    private readonly record struct Lookup(int Offset, int Type, int Flag, int SubtableCount, int MarkSet);

    /// <summary>The state of one <see cref="Apply"/> call.</summary>
    private sealed class Run(List<ShapingGlyph> glyphs, int nestedLookups)
    {
        internal List<ShapingGlyph> Glyphs { get; } = glyphs;
        internal int NestedLookupsLeft { get; set; } = nestedLookups;
    }
}
