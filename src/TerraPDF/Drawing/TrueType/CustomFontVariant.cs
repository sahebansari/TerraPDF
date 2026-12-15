using System.Text;

namespace TerraPDF.Drawing.TrueType;

/// <summary>
/// One registered (family, bold, italic) combination — a parsed <see cref="TrueTypeFont"/>
/// plus the derived PDF metadata needed to embed it as a <c>CIDFontType2</c> composite font.
/// Instances are cached and reused by <see cref="CustomFontRegistry"/>, so reference equality
/// is sufficient to deduplicate a font embedded across many pages of the same document.
/// </summary>
internal sealed class CustomFontVariant
{
    internal string FamilyName { get; }
    internal bool Bold { get; }
    internal bool Italic { get; }
    internal TrueTypeFont Font { get; }

    /// <summary>PDF <c>/BaseFont</c> name — the family name with whitespace stripped plus a style suffix.</summary>
    internal string BaseFontName { get; }

    internal CustomFontVariant(string familyName, bool bold, bool italic, TrueTypeFont font)
    {
        FamilyName = familyName;
        Bold       = bold;
        Italic     = italic;
        Font       = font;

        string sanitized = new(familyName.Where(c => !char.IsWhiteSpace(c)).ToArray());
        string suffix = (bold, italic) switch
        {
            (true, true)   => ",BoldItalic",
            (true, false)  => ",Bold",
            (false, true)  => ",Italic",
            _              => string.Empty,
        };
        BaseFontName = sanitized + suffix;
    }

    /// <summary>
    /// Total advance width of <paramref name="text"/> in PDF points at <paramref name="fontSize"/>,
    /// walking Unicode scalar values (surrogate pairs kept intact, Devanagari-reordered via
    /// <see cref="DevanagariReordering.DecodeAndReorder"/> and mapped to glyphs — including
    /// conjunct-ligature substitution — via <see cref="DevanagariConjuncts.MapToGlyphs"/>)
    /// through the font's <c>hmtx</c> table. Codepoints missing from the font measure as
    /// <c>.notdef</c> (glyph 0)'s width.
    /// </summary>
    internal double MeasureWidth(ReadOnlySpan<char> text, double fontSize)
    {
        double total = 0;

        // Fast path: without ि (U+093F) or a virama (U+094D) there is nothing to reorder
        // and no conjunct to form, so each scalar maps straight to its glyph. Same glyphs,
        // same summation order as the general path, without its per-call list allocations.
        if (!RequiresShaping(text))
        {
            for (int i = 0; i < text.Length; i++)
            {
                int cp = NextScalar(text, ref i);
                total += GetScalarAdvance(cp, fontSize);
            }
            return total;
        }

        foreach (PositionedGlyph glyph in ShapeGlyphs(text))
        {
            total += Font.GetAdvanceWidthInEm(glyph.GlyphId) * fontSize / 1000.0;
            if (glyph.AdvanceAdjust != 0)
                total += glyph.AdvanceAdjust * fontSize / Font.UnitsPerEm;
        }
        return total;
    }

    /// <summary>
    /// Shapes text for which <see cref="RequiresShaping"/> is true. Telugu runs go to
    /// <see cref="TeluguShaper"/>; everything else is Devanagari-reordered and
    /// conjunct-substituted as before. Each glyph carries its source codepoint.
    /// </summary>
    internal List<PositionedGlyph> ShapeGlyphs(ReadOnlySpan<char> text)
    {
        TeluguShaper? telugu = Font.Telugu;
        var glyphs = new List<PositionedGlyph>(text.Length);
        if (telugu is null || !HasTelugu(text))
        {
            AddUnpositioned(text, glyphs);
            return glyphs;
        }

        for (int start = 0; start < text.Length;)
        {
            int end = TeluguShaper.RunEnd(text, start, out bool isTelugu);
            ReadOnlySpan<char> run = text[start..end];
            if (isTelugu)
                telugu.Shape(run, glyphs);
            else
                AddUnpositioned(run, glyphs);
            start = end;
        }
        return glyphs;
    }

    private void AddUnpositioned(ReadOnlySpan<char> text, List<PositionedGlyph> glyphs)
    {
        foreach (var (gid, codepoint) in DevanagariConjuncts.MapToGlyphs(DevanagariReordering.DecodeAndReorder(text), Font))
            glyphs.Add(new PositionedGlyph(gid, codepoint));
    }

    // Keep both sums in the same order as measuring the element and fragment
    // independently. A sum of element widths can round differently.
    internal double MeasureUnshapedElement(ReadOnlySpan<char> text, double fontSize, ref double fragmentWidth)
    {
        double elementWidth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            double advance = GetScalarAdvance(NextScalar(text, ref i), fontSize);
            elementWidth += advance;
            fragmentWidth += advance;
        }
        return elementWidth;
    }

    private double GetScalarAdvance(int codepoint, double fontSize) =>
        Font.GetAdvanceWidthInEm(Font.GetGlyphId(codepoint)) * fontSize / 1000.0;

    /// <summary>
    /// True when <paramref name="text"/> needs Devanagari reordering or conjunct
    /// substitution (it holds ि U+093F or a virama U+094D); otherwise each Unicode
    /// scalar maps directly to one glyph.
    /// </summary>
    internal static bool NeedsShaping(ReadOnlySpan<char> text) => text.IndexOfAny('\u093F', '\u094D') >= 0;

    /// <summary>True when this font cannot draw <paramref name="text"/> one glyph per scalar.</summary>
    internal bool RequiresShaping(ReadOnlySpan<char> text) =>
        NeedsShaping(text) || (Font.Telugu is not null && HasTelugu(text));

    internal static bool HasTelugu(ReadOnlySpan<char> text) => text.IndexOfAnyInRange('\u0C00', '\u0C7F') >= 0;

    /// <summary>
    /// Returns the Unicode scalar at <paramref name="i"/>, decoding a surrogate pair the same
    /// way as <see cref="DevanagariReordering.DecodeAndReorder"/> and leaving
    /// <paramref name="i"/> on its last UTF-16 unit.
    /// </summary>
    internal static int NextScalar(ReadOnlySpan<char> text, ref int i)
    {
        if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
        {
            int cp = char.ConvertToUtf32(text[i], text[i + 1]);
            i++;
            return cp;
        }
        return text[i];
    }

    /// <summary>
    /// PDF <c>/Flags</c> value for the <c>FontDescriptor</c>. Always marks the font Nonsymbolic
    /// (bit 6) since embedded text is addressed by Unicode through <c>Identity-H</c>, and adds
    /// Italic (bit 7) when the registration or the font's own <c>post</c> italic angle indicates
    /// a slanted design. Finer classification (serif, fixed-pitch) is not attempted — conforming
    /// readers render from the embedded outlines regardless of these hints.
    /// </summary>
    internal int DescriptorFlags
    {
        get
        {
            int flags = 0x20; // Nonsymbolic
            if (Italic || Font.ItalicAngle != 0) flags |= 0x40; // Italic
            return flags;
        }
    }

    /// <summary>Heuristic <c>/StemV</c> value (no true stem measurement is available without outline analysis).</summary>
    internal int StemV => Bold ? 120 : 80;
}
