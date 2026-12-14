# Hindi verification

[PDF specimens](hindi.pdf) · [Case results for both builds](hindi.csv)

**TerraPDF is unreliable for searchable Hindi invoices.** With the bundled Noto Sans Devanagari, all 19 wide samples had glyphs for the requested text. Nine matched the HarfBuzz glyph sequence, eight also matched its advances and offsets, and five returned the original Unicode in both pypdf and PDFium. Three passed all checks: `कमल`, `राम` and `१२३४५`.

| Source | What both readers recovered | What the emitted glyphs showed |
|---|---|---|
| कमल | कमल | Same glyphs and positioning as the reference. |
| नमस्ते | नमसते | Reference glyphs and positions matched. The conjunct lost its virama in extraction. |
| क्ष | क | The correct ligature displayed, but its PDF text mapping retained only the first consonant. |
| कि | िक | The initial vowel sign came out before the consonant in extracted Unicode. The glyph choice differed despite identical total width. |
| हिन्दी | िहनदी | The glyph sequence and width differed. TerraPDF used 50.10 pt against the reference’s 48.83 pt at 26 pt. |
| विद्यार्थी | िवदाथरी | Glyph choice and logical extraction both differed. |

The 20 pt cell exposed a separate wrapping issue. Release 2.4.3 divided `क्षि` over three baselines. PR #19 kept it on one, but both extractors returned `िक` there. The shaped reference measures **25.25 pt** at 26 pt, so even correctly shaped text would overflow this particular cell. TerraPDF documents its selected Devanagari substitutions and has a PDF character mapping with one representative scalar per glyph. [Font documentation](https://github.com/sahebansari/TerraPDF/blob/v2.4.3/docs/custom-fonts.md) · [PDF writer](https://github.com/sahebansari/TerraPDF/blob/v2.4.3/src/TerraPDF/Drawing/PdfDocument.cs)

## Reproduce the extraction check

The CSV records TerraPDF 2.4.3 (`release`) and [commit 9184cb0](https://github.com/sahebansari/TerraPDF/commit/9184cb0178b6f02b3ef73f2db59f8f06c4286c2d) (`candidate`), tested on Windows x64 and .NET 10. Each input occupies its own page at 26 pt. Both builds used the same registered font bytes and the same built-in Helvetica control. The left column of the specimen is the original selectable PDF text. The reference column shows HarfBuzz-positioned outlines.

Glyph IDs and advances in the CSV are specific to the fixture font. The reference was HarfBuzz 15.0.0 with default features, LTR, and the input language and script. Position matches allow one unit per 1,000 em in each glyph advance and offset. Extraction counts require the original code-point sequence in both readers. Only PDFium line endings were normalized.

Run from the repository root with the .NET 10 SDK or later and Python. The script prints changes from the recorded reader output and the current exact-match counts.

```sh
python -m pip install pypdf==7.3.1 pypdfium2==5.15.2
python tools/pdf-compare/languages/replay.py tools/pdf-compare/languages/hindi.csv tests/TerraPDF.Tests/TestAssets/Fonts/NotoSansDevanagari-Regular.ttf artifacts/languages/hindi
```
