namespace TerraPDF.Drawing.TrueType;

/// <summary>
/// Turns Telugu text into glyphs: splits it into syllables, puts each syllable into
/// visual order and applies the font's <c>tel2</c> substitution features in the order
/// the OpenType Indic shaping model defines. Every syllable is shaped on its own, so a
/// run's width is the sum of its syllables' widths.
/// <para>
/// Glyph positioning (<c>GPOS</c>) is not applied. Fonts that only support the older
/// <c>telu</c> script tag are not shaped.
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

    private readonly TrueTypeFont _font;
    private readonly GlyphSubstitution _substitutions;
    private readonly (int[] Lookups, uint Mask)[] _stages;

    private TeluguShaper(TrueTypeFont font, GlyphSubstitution substitutions, (int[], uint)[] stages)
    {
        _font          = font;
        _substitutions = substitutions;
        _stages        = stages;
    }

    /// <summary>Returns a shaper for <paramref name="font"/>, or <c>null</c> if it has no <c>tel2</c> features.</summary>
    internal static TeluguShaper? TryCreate(TrueTypeFont font, GlyphSubstitution? substitutions)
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

        return stages.Count == 0 ? null : new TeluguShaper(font, substitutions, [.. stages]);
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
    /// and appends each glyph with the source character it came from.
    /// </summary>
    internal void Shape(ReadOnlySpan<char> text, List<(ushort GlyphId, int Codepoint)> output)
    {
        for (int start = 0; start < text.Length;)
        {
            int length = SyllableLength(text[start..]);
            ShapeSyllable(text.Slice(start, length), output);
            start += length;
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

    private void ShapeSyllable(ReadOnlySpan<char> syllable, List<(ushort, int)> output)
    {
        var glyphs = new List<ShapingGlyph>(syllable.Length + 1);
        Reorder(syllable, glyphs);

        foreach (var (lookups, mask) in _stages)
            _substitutions.Apply(glyphs, lookups, mask);

        foreach (ShapingGlyph glyph in glyphs)
        {
            // The two parts of the ai sign keep their own characters.
            char source = syllable[glyph.Cluster];
            if (source == '\u0C48' && glyph.Id == _font.GetGlyphId(0x0C46)) source = '\u0C46';
            else if (source == '\u0C48' && glyph.Id == _font.GetGlyphId(0x0C56)) source = '\u0C56';
            output.Add((glyph.Id, source));
        }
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
