# `TXT/cjk-fallback`

**Exercises** FS-06 §6.4 and §10 with a font folder: letters the font in use does not have are drawn with a
font of the user's, whatever its name; and §1's font collections.

**Feature ids** `F-TXT-cjk`.

**Warning codes** `W5010` (warn) with the folder, and beside it `W5006` and `W5004` (warn) for the one
character no font has; without the folder those two for every cell with such letters.

An ordinary list: every cell is in Calibri, which has no Chinese, Japanese or Korean letter, and the workbook
names no font that has. `TXT/cjk-detect` is the other case, a workbook that names the font itself.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, six cells in Calibri: `客户价格表`, `ひらカタ中文`, `고객 가격표`, `Nr. 中 10`, `中㐀文`, `ascii` |
| `fonts/RendlioFixtureEast.ttc` | a collection of three fonts of ten characters each: `Rendlio Fixture East Digits`, `Rendlio Fixture East One` and `Rendlio Fixture East Two` |

- The first font of the collection has the ten digits and no letter. Whoever took a collection for its first
  font would draw boxes.
- `East One` has `客价格表` and not `户`; `East Two` has all five. Excel divides such a text where a font ends
  and stays with the next one as long as that has the characters, so the first character is `East One`'s and
  the other four are `East Two`'s.
- `㐀` is in no font here. It is the one box on the page.

The three fonts are written byte by byte by `tests/Rendlio.Text.Tests/TextFixtures.cs` and derive from no
other font, like the one of `TXT/cjk-detect`. Every glyph is the same square, so a page of this fixture shows
where a font drew and not what. The collection keeps a table once that several of its fonts have, as real ones
do. To write the files again:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

## Assertions

- `tests/Rendlio.Text.Tests/FontFallbackTests.cs`: which font takes which character, what the report says, and
  the same without the folder.
- `tests/Rendlio.Engine.Tests/UserFontConversionTests.cs`: whole conversions to PDF, PDF/A and PNG, and that
  the three fonts in one file draw the same document as in three.

## Excel

Desktop Excel opens this workbook. The row in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins
that to these exact bytes.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 0** where `rendlio sheets convert` without the folder
answers **exit 2**, for the reason `TXT/cjk-detect` gives: `F-TXT-cjk` is a fact about the fonts of this run and
not about the file, and FS-09 §5 rules it outside a diagnose (FS-09 **OPEN-6**).
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` reads that off the two reports.
