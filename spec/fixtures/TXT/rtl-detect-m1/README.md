# `TXT/rtl-detect-m1`

**Exercises** — FS-06 §6.3's **M1** rule, in full: *"no reordering. If any character in the cell has
Bidi_Class R or AL, emit W5005 once per cell and record feature `F-TXT-rtl` with status
`unsupported` at that location; render in logical order, `dir = ltr`."* Four cells, four cases — a
Hebrew cell (Bidi_Class `R`), an Arabic cell (`AL`), a mixed cell holding **two** right-to-left runs,
and a Latin control that must stay silent.

**Feature ids** — `F-TXT-rtl`, recorded `unsupported` at each right-to-left cell. The id's own
milestone is **M4** and that is unchanged: M4 is the UAX#9 reordering and the RTL alignment flip,
which this release does not attempt. M1 owns the honest half — saying so.

**Warning codes** — `W5005` (once per right-to-left cell), and `W5004` beside it, because no bundled
face can draw these scripts. See "Why every right-to-left glyph is a placeholder" below.

**Open items** — none. §6.3's M1 rule is stated in full in the FS and turns on a Unicode property
rather than on an Excel behaviour, so there is nothing here for the oracle rig to discover. What the
implementation had to choose — *which* Unicode version's Bidi_Class — is recorded below and in
`src/Rendlio.Text/BidiClass.cs`.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet `Fonts`, four cells `A1`–`A4`, every style record naming `Carlito` |
| `expected.runs.ir.json` | the golden: the four cells' FS-06 §6 ops, in canonical IR form |

### The four cells

Written by code point rather than as literal characters, here and in the generator. An editor and a
markdown renderer both lay literal right-to-left text out in **visual** order, so a table of literal
cells would show them in an order this fixture exists to distinguish from the stored one.

| cell | code points | reads as | Bidi_Class | expected |
|---|---|---|---|---|
| `A1` | U+05E9 U+05DC U+05D5 U+05DD | *shalom* | `R` ×4 | one W5005 |
| `A2` | U+0633 U+0644 U+0627 U+0645 | *salam* | `AL` ×4 | one W5005 |
| `A3` | `A ` + A1 + ` B ` + A2 + ` C` | mixed | `L`, `R`, `L`, `AL`, `L` | **one** W5005 |
| `A4` | `Control` | Latin | `L` ×7 | **no** W5005 |

`A3` and `A4` are the pair that makes the cadence a claim rather than a coincidence: a detector that
warned per run would give `A3` two warnings, and one that warned per cell unconditionally would give
`A4` one. Either would still pass every assertion `A1` alone can make.

### Why the golden is not called `expected.ir.json`

For the same reason its sibling `TXT/shape-kern-liga`'s is not: it is a document built around FS-06
§6's ops alone, not the end-to-end IR of the workbook. FS-01 §6 turns a workbook style record into
the `FontKey` FS-06 §1 resolves, and FS-03 places the resolved glyphs in a cell on a page — both
unmerged, so nothing can walk `input.xlsx` end to end yet. Everything outside `pages[0].ops` is a
carrier and none of it is a claim: the page is 1 pt × 1 pt (the smallest FS-08 §7 admits, chosen so
it cannot be mistaken for a page FS-03 computed), `meta.sourceSha256` is the digest of the empty
byte string because the run that produced these ops read no workbook, and `fonts[]` is the
resolver's own table because `ops[].fontId` indexes it. The four cells' ops sit on that one page in
row order, each in its **own** segment coordinates — so `xPt` restarts at 0 at each cell, which is
FS-03's business to translate and not something this document asserts.

The true `expected.ir.json` lands when FS-01 §6 and FS-03 do, over this same `input.xlsx`.

## Ground truth — where the Bidi_Class answers come from

**From the Unicode Character Database, not from a framework and not from the host.** .NET exposes no
`Bidi_Class` at all; `System.Globalization` is backed by the machine's ICU build, which differs
between a developer's box and the CI runner; and HarfBuzz — which FS-06 §6.2 does take the Script
property from — implements no bidi and exposes no such function (checked against the pinned
HarfBuzzSharp 8.3.1.1 assembly: its `UnicodeFunctions` has combining class, general category,
mirroring and script, and nothing else). FS-00 §3 R4 rules out an answer that can depend on the
machine, so the table is committed bytes in `src/Rendlio.Text/BidiClass.cs`.

| what | value |
|---|---|
| Unicode version | **15.1.0** |
| source file | `https://www.unicode.org/Public/15.1.0/ucd/extracted/DerivedBidiClass.txt` |
| SHA-256 of that file | `b57884c59a3a5348d86faed39965bbddb4e4493d3c16c1ec378ec26bfb5821be` |
| derived | 40 `R` ranges over 3,647 code points; 29 `AL` ranges over 1,769 |

**Why 15.1.0 and not another.** It is the Unicode version HarfBuzz 8.3.1's own tables carry
(`src/hb-ucd-table.hh`: *"on file with this description: Unicode 15.1.0"*), so FS-06 §6.2's script
itemization and §6.3's detection answer about the same Unicode rather than about two.

**Extraction.** UAX#44 makes `Bidi_Class` a total function over U+0000..U+10FFFF, so the file's
explicit listing is laid over the file's own `@missing` defaults, in file order: start every code
point at `L`, apply each `@missing` range, then apply every listed line. Both passes are needed and
each catches something the other does not —

- the defaults are why an **unassigned** code point inside a right-to-left block is `R` or `AL` (the
  file's own header: *"unassigned code points in blocks reserved for right-to-left scripts are given
  either values R or AL"*), which merges those code points into the ranges around them and makes the
  table smaller than the listing;
- the listing is why U+0660 ARABIC-INDIC DIGIT ZERO is `AN` and not `AL`, why U+05B0 HEBREW POINT
  SHEVA is `NSM` and not `R`, and why the two Arabic mathematical **operators** at U+1EEF0..U+1EEF1
  are `ON` inside a block whose default is `AL`.

`tests/Rendlio.Text.Tests/BidiClassTests.cs` pins all four derived totals with a census over the
whole code space, and spot-checks every case named above against the character names the UCD gives
them. A mistyped digit in the table moves one of the four numbers.

## Why the Hebrew draws and the Arabic does not

Until ADR-018 neither bundled family's `cmap` carried a single code point of either script, so
§6.4's fallback chain ran out for all of it, §6.7 counted every character, and the golden's Hebrew
and Arabic glyph ids were all `0` — the last-resort `.notdef`.

FS-06 §2 bundles **Liberation Sans** now, which covers Hebrew and does not cover Arabic, so this one
workbook exercises the chain both ways: cell `A1` hops its range to Liberation Sans and draws real
glyphs, cell `A2` hops nowhere and draws four placeholders, and the mixed cell `A3` loses exactly its
Arabic half — eight missing glyphs became four. The suite asserts the counts per cell, because a
change that disabled the chain would give eight again and one that wrongly reported the Arabic as
drawn would give zero.

**None of that is right-to-left support, and the report does not claim it is.** All three cells still
raise W5005 and still record `F-TXT-rtl` `unsupported`: whether a face was found is §6.4's question
and whether the reading order was honoured is §6.3's, and only the first one's answer moved. Drawing
a Hebrew glyph in logical order with `dir = ltr` is what §6.3's M1 rule says to do — the placeholders
were an artefact of the bundle, never a decision.

The hop reports as any other does: one `fallback` substitution row naming Carlito → Liberation Sans
and one W5003, and **no** `fonts.missing[]` entry — Carlito was resolved at step 3, so naming it
missing would tell the user to install a font this engine bundles.

It does still mean this fixture cannot pin glyph *order*, and the reason moved rather than went away:
it is no longer that one `.notdef` reads like another, it is that pinning order against a vendored
face would make the claim depend on that face's glyph ids, which a re-vendoring moves.
`BidiDetectionTests.Right_to_left_glyphs_are_emitted_in_logical_order` carries that claim instead,
over a face written for it — six Hebrew letters on six distinct glyph ids, shaped forwards and then
backwards, so a pipeline that reordered by bidi level would answer both the same way. No face ships
beside this fixture: one that covered these scripts would be a face that had to be proven not to
change what the detection did, and the detection happens before any font is asked anything.

## Assertions

`tests/Rendlio.Text.Tests/RtlDetectFixtureTests.cs`:

| case | what it pins |
|---|---|
| shapes to its golden | the canonical bytes of all four cells, against the committed file |
| one W5005 per right-to-left cell | three warnings for four cells, at `A1`, `A2`, `A3`, severity `warn` |
| the feature entry | `F-TXT-rtl` `unsupported`, count 3, those three locations, and the `detail` sentence exactly |
| nothing for the control cell | no W5005 at `A4`, and no `F-TXT-rtl` row of any other status anywhere |
| `dir = ltr` and logical order | every op `ltr`; the ops' text, concatenated in paint order, is the cell |
| the mixed cell's five spans | named one by one, so a swap in the middle would fail |
| the placeholders | missing-glyph counts 4, 4, 8, 0 and one W5004 per right-to-left cell |
| no substitution | `Source = Bundled`, reason null, no `fonts.substitutions[]`, no `fonts.missing[]` |
| determinism | two independent runs serialize to the same bytes (FS-00 §3 R4) |
| the golden is canonical and valid | re-serializing it reproduces it, and FS-08 §7 validation is clean |
| the golden says `ltr` in its own bytes | eight text ops, eight `"dir": "ltr"`, no `"dir": "rtl"` |
| committed form | LF endings, no BOM, one trailing LF |

`tests/Rendlio.Text.Tests/BidiDetectionTests.cs` carries the rest of §6.3 — the wrapped-cell case,
rich-text runs, a right-to-left character that draws nothing (U+200F), one above the BMP (U+10800,
which a code-unit walk would miss), and the logical-order claim over a covering face.

## Provenance of the workbook

Generated by `tests/Rendlio.Text.Tests/TextFixtures.cs` over the raw ZIP writer in
`tests/Rendlio.Harness/ZipBuilder.cs`, and held to the committed bytes by
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces`. To rebuild both the
workbook and the golden:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~RtlDetectFixtureTests
```

then review the diff, re-probe `spec/excel-verdicts.json` and commit.

No `fonts/` directory, for the reason given above.

## Excel

Desktop Excel opens this workbook. It is the same ordinary hand-authored package shape as its
`TXT/resolve-*` and `TXT/shape-kern-liga` siblings — content types, package and workbook
relationships, one worksheet, a style table naming the family once per cell, and a schema-complete
theme part (`a:ea`/`a:cs` beside `a:latin`, and every `a:fmtScheme` style list at `CT_StyleMatrix`'s
minimum of three entries) — differing only in the four cells it carries. Nothing in it is meant to
be refused; the right-to-left text is ordinary inline string content, and the sheet declares no
`rightToLeft` view and no `readingOrder` alignment, both of which are M4's and neither of which this
fixture needs. The row in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to
these exact bytes.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 0** where `rendlio sheets convert` answers
**exit 2**, and that difference is stated rather than accidental (FS-09 §5, FS-09 **OPEN-6**).
`F-TXT-rtl` is this workbook's only `unsupported` id, and unlike its `F-TXT-cjk` sibling it *is* a
fact about the file's characters — FS-06 §6.3 reads their Bidi_Class and nothing else. It is outside
a diagnose on the other half of the same test: §6.3 raises it once per **shaped** cell, and which
cells a run shapes is which cells it renders, which is FS-03 §4's answer and the half of FS-09
OPEN-6 that is still open.

This is therefore the one committed workbook whose diagnose verdict the remaining half of OPEN-6
would move. `tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries it as a stated row and
**asserts that the two verbs differ**, so the day that half is decided is a red row rather than a
silent widening.
