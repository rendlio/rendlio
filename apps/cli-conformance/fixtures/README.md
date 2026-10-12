# CLI-conformance fixtures

The five inputs CONFORMANCE.md §2 names. Each one exists to produce **one input class** at the CLI
seam, and every row's meaning depends on a byte property of its fixture — so those properties are
asserted by `FixtureIntegrityTests`, not merely described here. If a fixture rots into something
else, its row keeps passing while proving something different, and that test is what stops it.

These live outside `spec/fixtures/`, deliberately: `spec/` is engine surface and M1-only
(`apps/README.md`, rule 1). They are therefore **not** part of the engine's fixture taxonomy, need
no `spec/excel-verdicts.json` row, and are not swept by `tools/fixture-verdicts` (whose census walks
`spec/` only).

| File | Rows | Input class | The property the row depends on |
|---|---|---|---|
| `valid.xlsx` | T1, T2, T3, T11, T14 | a clean workbook | a ZIP with `xl/workbook.xml` declaring exactly `Summary` then `Data`, **no** `xl/vbaProject.bin`, and one distinctive string in a cell |
| `vba.xlsm` | T7, T12 | macro-enabled workbook | byte-for-byte the same workbook parts as `valid.xlsx` **plus** `xl/vbaProject.bin` — so T7/T12 differ from T1/T11 in exactly one property |
| `renamed.xlsx` | T6 | a ZIP that is not a workbook | a real word-processing package (`word/document.xml`) under an `.xlsx` name, with **no** `xl/workbook.xml`. FS-16 §13 `play-renamed-zip`: it passes the API's magic check and fails in the engine |
| `encrypted.xlsx` | T5 | encrypted / legacy container | opens with the OLE2 (CFB) signature `D0 CF 11 E0 A1 B1 1A E1`, which is what an Excel-encrypted workbook actually is |
| `notazip.xlsx` | T4 | not a container at all | bytes that match **neither** the ZIP local-file header `50 4B 03 04` nor the CFB signature |

## The sentinel

`valid.xlsx` carries `SENTINEL-CELL-TEXT-MUST-NOT-LEAK` as a shared string. Row T11 asserts no
report string contains it — ENG-12, "diagnose never exposes cell contents". Without distinctive
text in the workbook that assertion would hold for a report that leaked everything the workbook
happened not to contain, so the sentinel is what makes the check non-vacuous. Do not remove it, and
do not add a second copy of the same text anywhere the report could legitimately quote.

## Reproducing them

All five are fully determined by their recipe — no clock, no randomness, no capture from a real
Excel install. Regenerating produces byte-identical files (verified).

- **`valid.xlsx` / `vba.xlsm`** — a minimal but genuinely valid SpreadsheetML package:
  `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`, `xl/_rels/workbook.xml.rels`,
  `xl/worksheets/sheet1.xml`, `xl/worksheets/sheet2.xml`, `xl/styles.xml`,
  `xl/sharedStrings.xml`; `vba.xlsm` adds `xl/vbaProject.bin`, its relationship, and the
  macro-enabled content types. Entries are written in that order, each with
  `LastWriteTime = 2026-08-22T00:00:00Z`, at `CompressionLevel.Optimal` — the fixed timestamp is
  what makes the ZIP bytes reproducible.
- **`vbaProject.bin`** is a CFB header followed by fixed filler, **not** a compiled VBA project.
  Neither the stub nor the engine executes or parses it — both only need the part to *exist*
  (macros are never run or rendered, FS-09 §3 / FS-16 §13) — and shipping real macro bytes in a
  test fixture would be shipping executable content for no gain.
- **`renamed.xlsx`** — `[Content_Types].xml`, `_rels/.rels`, `word/document.xml`, same fixed
  timestamp.
- **`encrypted.xlsx`** — 4096 bytes: the 8-byte CFB signature, then filler
  `b[i] = (i * 31 + 17) mod 256`.
- **`notazip.xlsx`** — 2048 bytes of `b[i] = (i * 137 + 11) mod 256`, with the first four bytes
  forced to `00 FF 13 37`. Described as "random bytes" in CONFORMANCE.md §2, but committed fixtures
  are fixed by definition: a fixture whose bytes change per generation is not a fixture, and
  `input.sha256` is asserted against the file.

Two of these are hostile-shaped by design (`encrypted.xlsx`, `notazip.xlsx`). They are inert data —
no macro, no exploit, no oversize archive. The zip-bomb and timeout classes are **not** fixtures
here at all: rows T8 and T9 reach them through the stub's `PLAY_*` hooks, because the stub inflates
no archives and the real CLI's triggers for those rows are CONFORMANCE.md OPEN-B.
