# `TXT/cjk-detect`

**Exercises** — FS-06 §10's M1–M4 rule: "Han/Hiragana/Katakana/Hangul/Bopomofo script runs that no
resolved font covers emit W5006 once per sheet and feature `F-TXT-cjk` status `unsupported`; glyphs
render as `.notdef`" — and the guidance path beside it, "place Noto Sans CJK … in `--fonts-dir`;
Rendlio then resolves it via §1 step 1 and renders normally".

**Feature ids** — `F-TXT-cjk`.

**Warning codes** — `W5006` (warn), beside `W5004` (warn) and `W5003` (warn), which fire for their
own reasons and are asserted so.

One workbook, read twice. The **detected** variant scans no fonts directory; the **rendered** variant
points `--fonts-dir` at this fixture's `fonts/`. Nothing else differs — same cells, same requested
family — which is what makes the pair a statement about coverage rather than about two inputs.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | **two** sheets. `Cjk` carries `A1` Han + Hiragana, `A2` Katakana + Hangul, `A3` the ASCII control; `Cjk2` carries `A1` Bopomofo. Every cell's style record names `Rendlio Fixture CJK` |
| `fonts/RendlioFixtureCjk-Regular.ttf` | a face declaring that family and covering exactly the ten characters the three CJK cells use |

**Two sheets, deliberately.** W5006's cadence is "once per sheet", and a single-sheet workbook
cannot tell that apart from once per conversion. Sheet `Cjk` has **two** uncovered CJK cells and
gets **one** warning; sheet `Cjk2` has one and gets a **second**. Both halves of the sentence, in one
file.

**All five scripts, deliberately.** §10 names five and the fixture uses all five, so a detection rule
that quietly dropped one would have a cell to fail on.

**The ASCII control cell asks for the same family as the CJK ones.** A control that named a different
family would show only that a different request behaves differently. Naming the same one shows that
§10's detection keys on the *script of the run*: `A3` resolves through exactly the same font as `A1`
and `A2` in either variant, and reports no `F-TXT-cjk` entry and no W5006 either way.

## Provenance of the face

**Written byte by byte; not vendored, and not a subset of anything.** The generator is
`tests/Rendlio.Text.Tests/TextFixtures.cs`, over the sfnt writer in
`tests/Rendlio.Text.Tests/SyntheticSfnt.cs`, and
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` holds the committed
bytes to it. To rebuild:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

It is a complete TrueType file — `OS/2`, `cmap`, `glyf`, `head`, `hhea`, `hmtx`, `loca`, `maxp`,
`name`, `post`, in the ascending tag order the format requires — of **732 bytes**. Eleven glyphs
(`.notdef` and ten CJK characters), every one of them empty, every advance 500/1000 em. An empty
outline is a *drawn* glyph as far as this fixture is concerned: shaping asks the `cmap` for a glyph
id, and a non-zero id is exactly what FS-06 §6.4 and §10 read as "covered".

- `name` IDs 1 and 16 both say `Rendlio Fixture CJK` (Windows platform, BMP encoding, en-US), and
  ID 2 says `Regular`.
- `cmap` is one format 4 subtable of nine segments, mapping — in ascending code-point order, which
  format 4 requires and every reader binary-searches — U+3072 ひ, U+3089 ら, U+30AB カ, U+30BF タ,
  U+3105 ㄅ, U+3106 ㄆ, U+4E2D 中, U+6587 文, U+AE00 글, U+D55C 한 onto glyphs 1–10.
- `OS/2.fsSelection` sets REGULAR (`0x0040`) and `head.macStyle` is `0`, so the two style sources
  agree. `OS/2.fsType` is `0` — installable embedding.

The family name is one no vendor ships, so a host's own font set can never satisfy the request by
accident — which is what makes the no-directory variant a genuine "no covering font" rather than a
machine that happens to lack one.

**Why not Noto Sans CJK.** FS-06 §10 names Noto as the *guidance* a user follows, and Noto Sans CJK
is ~35 MB per weight — the reason §10 gives for bundling no CJK font at all. Unit fixture inputs stay
under 200 KB (`docs/DEVELOPMENT.md` §6), so vendoring it is out; and vendoring a *subset* of it
would put a derived font in the tree whose licence and derivation a reader then has to check rather
than read, for a file whose only job is to answer one family request with ten glyphs. Patching a
bundled face is further out still: every bundled family ships under the SIL OFL with its name
*reserved*, and a modified copy beside the pristine vendored set would turn
`src/Rendlio.Text/Assets/manifest.json`'s provenance into something to verify. ADR-018's five new
families change none of that — and none of them carries a CJK code point either.

**This constrains the fixture, never the product.** "No CJK font is bundled" (FS-06 §10) binds what
ships. This face is **test data standing in for the documented Noto guidance**, and it lives under
`spec/fixtures/`, which no distribution carries — not the NuGet package, not the Docker image, not
the CLI archive.

**Licence.** Written for this repository, from the sfnt format, deriving nothing from any
third-party font — so no upstream licence attaches to it and it needs no row in
`spec/dependency-policy.json` or in `docs/adr/011-bundled-fonts-carlito-caladea.md`. The
vendored-asset provenance those two govern is `src/Rendlio.Text/Assets/`, which this file is not
part of.

## Assertions

`tests/Rendlio.Text.Tests/CjkDetectFixtureTests.cs`. The `rendered` entries the faithful variant
asserts are visible under `--diagnose` only — FS-09 §3's convert-mode filter drops `rendered` from a
conversion report — so the suite builds its report in Diagnose mode and asserts the pipeline rather
than the filter.

| case | what it pins |
|---|---|
| the fixture's own shape | two sheets, four cells, every cell requesting the fixture family, and all five of §10's scripts present — without which "once per sheet" could not be told from once per conversion |
| **(a)** one W5006 per sheet | exactly two warnings, `warn`, located at the **sheets** (`Cjk`, `Cjk2`) and worded as FS-06's table states — two cells on sheet one share one warning |
| **(a)** the feature entry | `F-TXT-cjk` `unsupported`, `count` 3, `locations[]` the three CJK **cells**, `locationsTruncated` false, and one fixed `detail` for the whole conversion |
| **(a)** the glyphs | every glyph of every op is gid 0, and the missing-character count is the cell's length |
| **(a)** the W5004 interplay | §6.7's per-cell W5004 (with its count) and §10's per-sheet W5006 both fire, and `F-TXT-shaping` `approximated` sits beside `F-TXT-cjk` `unsupported` — two true statements about one cell under FS-09 §3 |
| **(a)** the ASCII control | no W5006 and no `F-TXT-cjk` entry of either status, from a cell that made the same request |
| **(b)** step 1 answers | `Source = UserDir`, `SourceSha256` = the committed face's digest, `SubstitutionReason` null, no substitutions, nothing missing |
| **(b)** rendered | no W5006, no W5004, `F-TXT-cjk` `rendered` with `count` 3, `detail` null, the three cells as locations |
| **(b)** the glyphs are the face's | each character's gid is its declared position in the generator's own `cmap`, not merely non-zero |
| **(b)** every covered character | all ten shape to their declared glyph one at a time — the guard that a mis-ordered format 4 coverage cannot make the fixture report a detection the *font* caused |
| **(b)** the control leaves the face | the Latin run is a range the face does not cover, so §6.4 hops it to the bundled set: drawn, reported as the fallback it is (W5003), and not a CJK finding |
| a covered sheet beside an uncovered one | the sheet whose CJK was drawn does not consume the warning a later sheet owes |
| half-covered CJK | a run the face covers only part of is still a finding — "covering that range" is all of it (FS-06 §6.4), and a mostly-broken cell must not read as rendered |
| determinism | each variant's compat report is byte-identical over two runs, and the two variants' are not each other's |

`tests/Rendlio.Text.Tests/CjkDetectionTests.cs` carries the rule's other seams — which five scripts
§10 names (read out of the FS), a script outside them that is *also* undrawable and must not be
detected, a wrapped cell, and a finding with no sheet at all.

## No golden IR yet

`expected.ir.json` is **not producible at this point in the front's sequence**. FS-01 §6 turns a
workbook style record into the `FontKey` FS-06 §1 resolves, and FS-03 places the resolved face; both
are unmerged, so nothing can walk this workbook end to end. The targeted assertions above are what
satisfy the registry's REG005 in the meantime, and `input.xlsx` is the input the end-to-end assertion
will use when the two arrive.

## Excel

Desktop Excel opens this workbook: it is an ordinary package — content types, package and workbook
relationships, **two** worksheets, a style table naming the family once per cell, and a
schema-complete theme part (`a:ea`/`a:cs` beside `a:latin`, and every `a:fmtScheme` style list at
`CT_StyleMatrix`'s minimum of three entries). Nothing in it is meant to be refused; the cells' text
is CJK, which is content and not structure. The row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 0** where `rendlio sheets convert` answers
**exit 2**, and that difference is stated rather than accidental (FS-09 §5, FS-09 **OPEN-6**).
`F-TXT-cjk` is this workbook's only `unsupported` id, and FS-09 §5 rules it outside a diagnose: its
refusal is "no face in this run's resolved stack covers these characters" (FS-06 §10) — a fact about
the **host's fonts** rather than about the file. The two variants this fixture is built around are
the proof: the same bytes report `unsupported` with no `--fonts-dir` and `rendered` with one, so a
diagnose that raised the id would give one file two verdicts on two machines, and FS-09 §4's exit 2
would stop being a statement about the file.

Reading the cells is not the objection — FS-09 §5 bounds what a diagnose may *publish*, and a
diagnose already reads every cell value. The consequence, written down so a consumer need not infer
it, is FS-09 §4's: exit 2 from a diagnose is a statement about the file and not a forecast of a
conversion's exit, and a `diagnose` below 2 is not the claim that a conversion will be.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day FS-09 §5 changes its mind the row reddens rather
than rotting.
