# EU language verification

[PDF specimens](eu.pdf) · [Case results for both builds](eu.csv)

All 72 ordinary samples (three per official language) came back exactly in both extractors with embedded Lato. There were zero missing glyphs. Built-in Helvetica recovered **40 of 72** exactly, replacing many unsupported characters with question marks. Examples include `Łódź` → `?ód?`, `Iași` → `Ia?i`, and Bulgarian `Фактура` → `???????`. [Official EU language list](https://european-union.europa.eu/principles-countries-history/languages_en) · [TerraPDF’s built-in encoding](https://github.com/sahebansari/TerraPDF/blob/v2.4.3/docs/unicode-and-encoding.md)

| Language | Tested inputs | Embedded Lato exact extraction | Built-in Helvetica exact extraction |
|---|---|---:|---:|
| Bulgarian | Фактура, стойност, Дължима сума | 3/3 | 0/3 |
| Croatian | Račun, Đurđevac, Iznos računa | 3/3 | 0/3 |
| Czech | Příjemce, částka, Číslo faktury | 3/3 | 0/3 |
| Danish | Faktura, Ærøskøbing, Beløb i alt | 3/3 | 3/3 |
| Dutch | Factuur, IJsselmeer, Totaalbedrag | 3/3 | 3/3 |
| English | Invoice, office, Total amount | 3/3 | 3/3 |
| Estonian | Arve, Müügiarve, Võlgnevus | 3/3 | 3/3 |
| Finnish | Lasku, Eräpäivä, Maksettava määrä | 3/3 | 3/3 |
| French | Échéance, cœur, Montant dû | 3/3 | 3/3 |
| German | Rechnung, Straße, Fälliger Betrag | 3/3 | 3/3 |
| Greek | Τιμολόγιο, Μαΐου, Συνολικό ποσό | 3/3 | 0/3 |
| Hungarian | Számla, Gyűjtő, Fizetendő összeg | 3/3 | 1/3 |
| Irish | Sonrasc, Íocaíocht, Méid iomlán | 3/3 | 3/3 |
| Italian | Fattura, città, Quantità totale | 3/3 | 3/3 |
| Latvian | Rēķins, Ķekava, Maksājuma summa | 3/3 | 0/3 |
| Lithuanian | Sąskaita, grąžinimas, Mokėtina suma | 3/3 | 0/3 |
| Maltese | Ħlas, Żejtun, Ammont dovut | 3/3 | 1/3 |
| Polish | Łódź, Płatność, Kwota należna | 3/3 | 0/3 |
| Portuguese | Fatura, cobrança, Montante líquido | 3/3 | 3/3 |
| Romanian | Factură, Iași, Sumă de plată | 3/3 | 0/3 |
| Slovak | Faktúra, Ľubomír, Celková čiastka | 3/3 | 1/3 |
| Slovenian | Račun, plačilo, Skupni znesek | 3/3 | 1/3 |
| Spanish | Factura, Peña, Importe líquido | 3/3 | 3/3 |
| Swedish | Faktura, Örebro, Belopp att betala | 3/3 | 3/3 |

**Typography.** Of the 72 ordinary EU samples, 65 matched the default HarfBuzz glyph sequence. Only three also matched its positioning within the per-glyph tolerance. As a control, disabling kerning and the standard/contextual ligature features in HarfBuzz made all 72 glyph sequences agree, with total widths within 0.15 pt at 26 pt. For example, `office` measured 65.35 pt in TerraPDF and 63.44 pt with default HarfBuzz features. The observed differences chiefly affect spacing, ligatures and where text can wrap.

**Combining marks.** Five additional decomposed strings in French, German, Greek, Polish and Romanian all returned the original Unicode code-point sequence with embedded Lato. All five produced different glyph sequences than HarfBuzz. In tight cells, the release split the mark from its base in accented French `é`, Romanian `ș`, and Greek `ΐ`. PR #19 preserved each group on one baseline.

**French invoice amounts.** For `1 234,56 €`, both readers recovered the narrow no-break space U+202F in a wide cell, but the no-break space U+00A0 before the euro sign came back as ordinary space U+0020. In a 135 pt cell, `Total 1 234,56 €` broke after `Total 1` in both builds. The full amount alone measures about 125 pt and could fit on the next line. This case needs no-break-aware wrapping if the amount must stay together.

## Reproduce the extraction check

The CSV records TerraPDF 2.4.3 (`release`) and [commit 9184cb0](https://github.com/sahebansari/TerraPDF/commit/9184cb0178b6f02b3ef73f2db59f8f06c4286c2d) (`candidate`), tested on Windows x64 and .NET 10. Each input occupies its own page at 26 pt. Both builds used the same registered font bytes and the same built-in Helvetica control. The two-page specimen contains selectable release output for all 24 languages. Each language has three ordinary samples.

Glyph IDs and advances in the CSV are specific to the fixture font. The reference was HarfBuzz 15.0.0 with default features, LTR, and the input language and script. Position matches allow one unit per 1,000 em in each glyph advance and offset. Extraction counts require the original code-point sequence in both readers. Only PDFium line endings were normalized.

Run from the repository root with the .NET 10 SDK or later and Python. The script prints changes from the recorded reader output and the current exact-match counts.

```sh
python -m pip install pypdf==7.3.1 pypdfium2==5.15.2
python tools/pdf-compare/languages/replay.py tools/pdf-compare/languages/eu.csv tests/TerraPDF.Tests/TestAssets/Fonts/Lato-Regular.ttf artifacts/languages/eu
```
