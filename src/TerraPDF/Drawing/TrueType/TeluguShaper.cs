namespace TerraPDF.Drawing.TrueType;

/// <summary>
/// A glyph ready to draw: the source codepoint it stands for, how far it sits from the
/// pen position and how its advance differs from the font's own, in font design units.
/// </summary>
internal readonly record struct PositionedGlyph(
    ushort GlyphId, int Codepoint, int XOffset = 0, int YOffset = 0, int AdvanceAdjust = 0);

/// <summary>
/// Turns Telugu text into glyphs: splits it into syllables, puts each syllable into
/// visual order and applies the font's <c>tel2</c> substitution features in the order
/// the OpenType Indic shaping model defines, one syllable at a time. The positioning
/// features then run across the whole run, since spacing can depend on the neighbouring
/// syllable.
/// <para>
/// Fonts that only support the older <c>telu</c> script tag are not shaped.
/// </para>
/// </summary>
internal sealed class TeluguShaper
{
    private const char Virama = '్';
    private const char Ra = 'ర';
    private const char Zwnj = '‌';
    private const char Zwj = '‍';

    // Feature masks: which glyphs of a syllable a basic feature may act on.
    private const uint Any = 1;
    private const uint Reph = 2;
    private const uint BeforeBase = 4;
    private const uint AfterBase = 8;

    private static readonly (string Feature, uint Mask)[] BasicFeatures =
    [
        ("locl", Any), ("ccmp", Any), ("nukt", Any), ("akhn", Any), ("rphf", Reph), ("rkrf", Any),
        ("pref", AfterBase), ("blwf", AfterBase), ("abvf", AfterBase), ("half", BeforeBase),
        ("pstf", AfterBase), ("vatu", Any), ("cjct", Any),
    ];

    private static readonly string[] PresentationFeatures = ["pres", "abvs", "blws", "psts", "haln", "calt", "clig"];

    private static readonly string[] PositioningFeatures = ["abvm", "blwm", "dist", "kern", "mark", "mkmk"];

    private readonly TrueTypeFont _font;
    private readonly GlyphPositioning? _positioning;
    private readonly int[] _positioningLookups;
    private readonly GlyphSubstitution _substitutions;
    private readonly (int[] Lookups, uint Mask)[] _stages;

    private TeluguShaper(TrueTypeFont font, GlyphSubstitution substitutions, (int[], uint)[] stages,
        GlyphPositioning? positioning)
    {
        _font          = font;
        _substitutions = substitutions;
        _stages        = stages;
        _positioning   = positioning;

        // Positioning features act together, in the font's lookup order.
        var lookups = new SortedSet<int>();
        foreach (string feature in PositioningFeatures)
            lookups.UnionWith(positioning?.GetFeatureLookups(["tel2"], feature) ?? []);
        _positioningLookups = [.. lookups];
    }

    /// <summary>Returns a shaper for <paramref name="font"/>, or <c>null</c> if it has no <c>tel2</c> features.</summary>
    internal static TeluguShaper? TryCreate(TrueTypeFont font, GlyphSubstitution? substitutions,
        GlyphPositioning? positioning)
    {
        if (substitutions is null) return null;

        var stages = new List<(int[], uint)>();
        foreach (var (feature, mask) in BasicFeatures)
        {
            int[] lookups = substitutions.GetFeatureLookups(["tel2"], feature);
            if (lookups.Length > 0) stages.Add((lookups, mask));
        }

        // Presentation features act together, in the font's lookup order.
        var presentation = new SortedSet<int>();
        foreach (string feature in PresentationFeatures)
            presentation.UnionWith(substitutions.GetFeatureLookups(["tel2"], feature));
        if (presentation.Count > 0) stages.Add(([.. presentation], Any));

        return stages.Count == 0 ? null : new TeluguShaper(font, substitutions, [.. stages], positioning);
    }

    /// <summary>
    /// Returns where the run starting at <paramref name="start"/> ends. A Telugu run
    /// (<paramref name="isTelugu"/>) starts with a Telugu character and takes the joiners
    /// that follow; any other run extends to the next Telugu character.
    /// </summary>
    internal static int RunEnd(ReadOnlySpan<char> text, int start, out bool isTelugu)
    {
        isTelugu = IsInBlock(text[start]);
        int end = start + 1;
        while (end < text.Length &&
               (isTelugu ? IsInBlock(text[end]) || text[end] is Zwnj or Zwj : !IsInBlock(text[end])))
            end++;
        return end;

        static bool IsInBlock(char c) => c is >= '\u0C00' and <= '\u0C7F';
    }

    /// <summary>
    /// Shapes <paramref name="text"/>, a Telugu run as <see cref="RunEnd"/> defines it,
    /// and appends each glyph with the source character it came from and its position.
    /// </summary>
    internal void Shape(ReadOnlySpan<char> text, List<PositionedGlyph> output)
    {
        var run = new List<ShapingGlyph>(text.Length);
        for (int start = 0; start < text.Length;)
        {
            int length = SyllableLength(text[start..]);
            ShapeSyllable(text.Slice(start, length), start, run);
            start += length;
        }

        _positioning?.Position(run, _positioningLookups, _font.GetAdvanceWidth);

        foreach (ShapingGlyph glyph in run)
        {
            // The two parts of the ai sign keep their own characters.
            char source = text[glyph.Cluster];
            if (source == '\u0C48' && glyph.Id == _font.GetGlyphId(0x0C46)) source = '\u0C46';
            else if (source == '\u0C48' && glyph.Id == _font.GetGlyphId(0x0C56)) source = '\u0C56';
            output.Add(new PositionedGlyph(glyph.Id, source, glyph.XOffset, glyph.YOffset, glyph.AdvanceAdjust));
        }
    }

    // --------------------------------------------------------------
    //  Syllables
    // --------------------------------------------------------------

    private static bool IsConsonant(char c) =>
        c is >= 'క' and <= 'హ' and not '఩' or >= 'ౘ' and <= 'ౚ';

    private static bool IsIndependentVowel(char c) => c is >= 'అ' and <= 'ఔ' or 'ౠ' or 'ౡ';

    private static bool IsVowelSign(char c) =>
        c is >= 'ా' and <= 'ౄ' or >= 'ె' and <= 'ై' or >= 'ొ' and <= 'ౌ'
          or 'ౕ' or 'ౖ' or 'ౢ' or 'ౣ';

    /// <summary>Vocalic r signs stay after the subscript consonants; every other vowel sign precedes them.</summary>
    private static bool FollowsSubscripts(char c) => c is 'ృ' or 'ౄ';

    private static bool IsModifier(char c) => c is >= 'ఀ' and <= 'ఄ';

    private static bool IsNukta(char c) => c == '఼';

    /// <summary>
    /// Length of the syllable at the start of <paramref name="text"/>: a consonant cluster
    /// or independent vowel with its signs. Any other character stands alone.
    /// </summary>
    private static int SyllableLength(ReadOnlySpan<char> text)
    {
        int i = 1;
        if (IsConsonant(text[0]))
        {
            if (i < text.Length && IsNukta(text[i])) i++;
            while (i < text.Length && text[i] == Virama)
            {
                i++;
                // ZWNJ keeps the virama visible and ends the syllable.
                if (i < text.Length && text[i] == Zwnj) return i + 1;
                if (i < text.Length && text[i] == Zwj) i++;
                if (i >= text.Length || !IsConsonant(text[i])) break;
                i++;
                if (i < text.Length && IsNukta(text[i])) i++;
            }
            while (i < text.Length && IsVowelSign(text[i])) i++;
        }
        else if (!IsIndependentVowel(text[0]))
        {
            return 1;
        }
        while (i < text.Length && IsModifier(text[i])) i++;
        return i;
    }

    // --------------------------------------------------------------
    //  Shaping
    // --------------------------------------------------------------

    private void ShapeSyllable(ReadOnlySpan<char> syllable, int start, List<ShapingGlyph> run)
    {
        var glyphs = new List<ShapingGlyph>(syllable.Length + 1);
        Reorder(syllable, glyphs);

        foreach (var (lookups, mask) in _stages)
            _substitutions.Apply(glyphs, lookups, mask);

        foreach (ShapingGlyph glyph in glyphs)
            run.Add(glyph with { Cluster = start + glyph.Cluster, Mask = uint.MaxValue });
    }

    /// <summary>
    /// Appends the syllable's glyphs in visual order: base consonant, vowel signs,
    /// subscript consonants, vocalic r, modifiers, then an explicit reph.
    /// </summary>
    private void Reorder(ReadOnlySpan<char> syllable, List<ShapingGlyph> glyphs)
    {
        // Ra + virama + ZWJ before a consonant requests a reph; the consonant after it is the base.
        bool hasReph = syllable.Length > 3 && syllable[0] == Ra && syllable[1] == Virama &&
            syllable[2] == Zwj && IsConsonant(syllable[3]);
        int first = hasReph ? 3 : 0;

        int cluster = first + 1; // end of the base consonant (or vowel) and its nukta
        if (cluster < syllable.Length && IsNukta(syllable[cluster])) cluster++;

        int signs = syllable.Length;
        for (int i = cluster; i < syllable.Length; i++)
        {
            if (IsVowelSign(syllable[i]) || IsModifier(syllable[i])) { signs = i; break; }
        }

        for (int i = first; i < cluster; i++)
            Add(syllable[i], i, Any | BeforeBase);

        for (int i = signs; i < syllable.Length; i++)
        {
            char c = syllable[i];
            if (!IsVowelSign(c) || FollowsSubscripts(c)) continue;

            // The ai sign is two marks, which the font places separately.
            if (c == 'ై' && _font.GetGlyphId(0x0C46) != 0 && _font.GetGlyphId(0x0C56) != 0)
            {
                Add('ె', i, Any);
                Add('ౖ', i, Any);
            }
            else
            {
                Add(c, i, Any);
            }
        }

        for (int i = cluster; i < signs; i++)
        {
            // Joiners have done their work in SyllableLength; they draw nothing.
            if (syllable[i] is not (Zwj or Zwnj))
                Add(syllable[i], i, Any | AfterBase);
        }

        for (int i = signs; i < syllable.Length; i++)
        {
            if (FollowsSubscripts(syllable[i])) Add(syllable[i], i, Any);
        }
        for (int i = signs; i < syllable.Length; i++)
        {
            if (!IsVowelSign(syllable[i])) Add(syllable[i], i, Any);
        }

        if (hasReph)
        {
            Add(syllable[0], 0, Any | Reph);
            Add(syllable[1], 1, Any | Reph);
        }

        // A joiner on its own has nothing to draw either.
        void Add(char c, int index, uint mask)
        {
            if (c is not (Zwj or Zwnj))
                glyphs.Add(new ShapingGlyph(_font.GetGlyphId(c), index, mask));
        }
    }
}
