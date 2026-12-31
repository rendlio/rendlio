# PDF/min-text

**Exercises:** FS-07 §4's `TextRun` row — `BT`, `/F<id> size Tf`, `rg`, the §3 text compensation
`1 0 0 -1 x y Tm`, one `TJ` array per stretch of glyphs on the baseline and a fresh `Tm` for every
glyph with `dy ≠ 0`, `ET` — and the font embedding behind it: a Type0/CIDFontType2 font with
`Identity-H`, the CIDFont's `/W` array, the `FontFile2` subset (§7 row 4), the `CIDSet` (§7 row 6)
and the `ToUnicode` CMap.
**Features:** `F-PDF-embed-subset`, `F-PDF-tounicode`.
**Owning FS section:** FS-07 §4 (TextRun glyph emission, ToUnicode), §3 (coordinate mapping), §7
rows 4 and 6; FS-06 §11.1–§11.6 (the subset and the handoff it arrives on); FS-08 §3.1 (`text`).

## Intent

FS-07's Fixtures row for this directory is one sentence: **PdfPig-extracted text equals the source
string exactly.** One page, three runs, each chosen so that a reader extracting the page has to go
through a different part of §4 to get the string back:

| # | run | size · colour · origin | what it separates |
|---|---|---|---|
| 1 | `Total 1,234.50` | 12 pt · black · (24, 40) | the ordinary case — letters, a space, digits and punctuation, fourteen glyphs in one `TJ` array. All three runs ask for their pairs to be kerned, as a text box's can and a cell's do not (FS-06 §6.5). Carlito kerns `To` and `ta`, so the array carries two real adjustments (`88.8714`, `12.213`) beside the glyph strings, and the digits, whose shaped advance the IR holds to 1e-4 pt, show the sub-quantum corrections described below. |
| 2 | `Cafés`, the `é` typed as `e` and U+0301 | 12 pt · black · (24, 72) | six characters, **five glyphs**: Carlito draws `e` and U+0301 as its one `é` (gid 2007), which has to extract as the two characters that were typed: FS-06 §11.6's lead-glyph rule reaching a reader through a two-code-unit `bfchar`. Its last glyph, the `s`, carries `dxPt = −0.75`, a displacement §4's literal adjustment formula does not mention and the pen-tracked form handles — it enters the array as `62.5003`. Two more pairs are kerned, `a` with `f` (`5.8653`) and `f` with `é` (`24.9008`). |
| 3 | `H2O` | 16 pt · `#1f3864` · (24, 112) | the `2` carries `dyPt = 3` (+y down), so it is the glyph FS-07 §4's fresh-`Tm` rule exists for: it is shown alone, with `Tj`, after `1 0 0 -1 33.9688 115 Tm`, and the `O` after it starts another `Tm` back on the baseline at `(42.0782, 112)`. A second size and a second colour, so both operands appear in the golden with a value other than run 1's. |

**The extraction is the assertion, and it is made by a reader this repository did not write.**
`tests/Rendlio.Harness/MinTextExtractionTests.cs` opens the committed `expected.pdf` with PdfPig and
compares, per text object, the concatenated letter values against the `unicode` field of the
matching `text` op in `input.ir.json` — `Total 1,234.50`, `Cafés` with its accent as a character of its own, `H2O`, exactly. PdfPig is a
harness-only dependency (`spec/dependency-policy.json`), which is why that comparison is in the
harness and not beside the emitter's own tests; the harness references nothing under `src/`, so it
reads the committed bytes, and `tests/Rendlio.Render.Pdf.Tests/MinTextFixtureTests.cs` is what makes
the committed bytes the emitter's: it asserts `expected.pdf` is byte-for-byte what the emitter
produces from `input.ir.json` today.

## Where the input comes from

**This fixture's input is generated from a recipe, and the recipe is the source.** Every other
emitter fixture in this tree is hand-authored, and this one cannot be: the glyph ids in
`input.ir.json` have to be Carlito's, the embedded subset has to carry exactly those glyphs, and the
`ToUnicode` CMap has to say what FS-06 §11.6's cluster maps say — three things that come out of one
shaping of the same strings. The only code that can do that shaping and subsetting is
`Rendlio.Text`'s, and the PDF test assembly may not reference it: it holds the second implementation
of `IPdfEmitter`, and `Fs07ContractSignatureTests` proves ADR-001's claim that such an implementation
is writable against nothing above stage 6 by asserting that the assembly reaches nothing above
stage 6. So the recipe lives on FS-06's side of the seam — `tests/Rendlio.Text.Tests/MinTextRecipe.cs`
holds the three strings, their sizes, colours and origins, and the two offsets; shapes them with the
shipped `FontResolver`, `TextShaper` and `GlyphUsage` over the bundled Carlito; and subsets the face
with the shipped `FontSubsetter`. What it commits here is the **input and FS-06 §11.6's handoff**, in
three files: `input.ir.json`, the canonical display list; `font-0.handoff.json`, the handoff for
`fonts[0]` minus the bytes — the tag, the em, the descriptor facts, the retained gids and the two maps, in the order
`EmbedFont` takes them, plus the SHA-256 of the bytes; and `font-0.subset.ttf`, the bytes themselves.
`tests/Rendlio.Text.Tests/MinTextRecipeTests.cs` asserts all three are what the recipe produces today.

`tests/Rendlio.Render.Pdf.Tests/MinTextFixture.cs` then reads the committed handoff back into the
`PdfFontPayload` the emitter is fed — refusing a JSON and a subset file that disagree about the
digest — and plays it through the shipped `PdfSharpEmitter`. That is exactly the shape of the real
seam, where `Rendlio.Engine` hands the emitter a payload it did not derive. Every `expected.*` file
is that run's output, pinned by `MinTextFixtureTests`. Regenerate with `RENDLIO_WRITE_FIXTURES=1` —
the switch every regenerating suite in this repository uses — inputs first (`MinTextRecipeTests`),
then outputs (`MinTextFixtureTests`), because the outputs are derived from the inputs; then re-read
the tables here against the diff.

The recipe's edits after shaping are exactly two, and `MinTextRecipeTests` asserts that nothing else
differs between the shaped runs and the committed input: the `dxPt = −0.75` on the last glyph of
`Cafés`, and the `dyPt = 3` on the `2` of `H2O`. Neither is something the shaper produces for these
strings; both are the cases FS-07 §4 names.

The face is the bundled Carlito (`fonts[0].sourceSha256` = `f6418f70…6595`, the committed
`Carlito-Regular.ttf`), resolved at FS-06 §1 step 3 from a request for `Carlito`. `xPt`,
`yBaselinePt`, `sizePt` and `rgba` are the recipe's constants; every `gid` and `advPt` is the
shaper's, held to FS-08 §6.1 rule 6's 1e-4 pt because the document is committed canonical and read
back through the canonical reader before it is played.

## The font

| what | value |
|---|---|
| `/BaseFont`, `/FontName` | `XAVHSO+Carlito` — FS-06 §11.5's tag as handed over, plus the IR's `fonts[0].family`, composed in one place (ADR-001 Addendum A §A.6 instruction 3) and read by the Type0, the CIDFont and the descriptor. Written as a literal name token, so the `#xx` escapes a family with a space or a non-ASCII letter needs are this front's (ISO 32000-1 §7.3.5, UTF-8 bytes) and not PdfSharp's, whose name writer escapes a `#` a second time |
| subset bytes, `/Length1` | 25388 — `font-0.subset.ttf`, SHA-256 `ea0c6615e861a9e73ae492a9f6ee630a249ed002692c5c9fb8bc2e081726c36a`, which `font-0.handoff.json` states beside the file it describes |
| `unitsPerEm` | 2048 |
| retained gids | 21: gid 0 (FS-06 §11.1 always retains it) and the 20 the runs draw — 2, 7, 15, 27, 36, 45, 61, 111, 118, 124, 311, 314, 399–404, 1140, 2007 |
| `/W` | one entry per retained gid, `advance × 1000 / 2048` rounded half-to-even at four decimals, consecutive gids grouped: `399 [506.8359 506.8359 506.8359 506.8359 506.8359 506.8359]` is the six digits, all at Carlito's tabular 1038 units; `2 [226.0742]` is the space at 463 |
| `CIDSet` | 348 bytes, a bit for each of the subset program's 2783 glyph slots, drawn or not (FS-07 §7 row 6) |
| `ToUnicode` | 20 `bfchar` entries in one section, ascending by gid as the handoff enumerates them; gid 0 has none, and `<07D7> <00650301>` is the accented letter |
| `/Flags` | 4 — `Symbolic`, because `Identity-H` codes are glyph indices; the `Italic` bit would follow `fonts[].italic` |

The descriptor states Carlito's own metrics, in thousandths of its em: `FontBBox [-490 -259 1148 1015]`,
`ItalicAngle 0`, `Ascent 952`, `Descent -269`, `CapHeight 642`, `StemV 86`. They come with the handoff
in design units (`"descriptor"` in `font-0.handoff.json`; FS-06 §11.6), and the stem is measured on the
face's `l`, 176 of 2048 units, because a TrueType font states none. Up to version 1.0.2 all six were 0.

## The content stream, number by number

`expected.content.txt` is the one page's operator text before deflation, and every number in it can
be read off `input.ir.json` and the `/W` array above.

- `1 0 0 -1 0 144 cm` once, then `1 0 0 -1 x y Tm` at every glyph origin: FS-07 §3's two
  compensations, both consumed from `PdfContentWriter` and nowhere else.
- A `TJ` number `n` moves the pen by `−n/1000 × size` (ISO 32000-1 §9.4.3), and a shown glyph by its
  `/W` value `× size / 1000` — so the number that lands the pen on the next glyph's
  `GlyphPlacement.Resolve` origin is `(pen − xAbs_k) × 1000 / size`. With every `dx` zero that is §4's
  `(nominalAdvance − adv_k) × 1000 / size` exactly: `T` has `/W` 487.3047 (5.8477 pt at 12 pt) and the
  shaper advanced it 4.7812 pt because `To` is kerned, so `88.8714` follows the `T`; `t` before `a`
  is the second kern, `12.213`.
- The `62.5003` in `Cafés` is the `dx`: the pen after the `é` sits 0.75 pt right of where the
  displaced `s` is drawn, and 0.75 pt is 62.5 thousandths of 12 pt, plus the sub-quantum residue
  the run had accumulated by then.
- `0.0044`, `0.0052`, `0.0051`, `0.0049`: the IR holds an advance to 1e-4 pt, and a digit's exact
  advance is 6.0820313 pt, so the pen gains 0.0000313 pt on every digit. The writer tracks the pen
  through the numbers as written and corrects it when it is off the resolved origin by half a
  quantum or more — the point at which the IR itself would have rounded to a different position —
  so the correction lands every second glyph or so rather than after every one, and never
  accumulates. FS-07 §4 states the rule.
- Run 3 is `[<000F>] TJ`, then `1 0 0 -1 33.9688 115 Tm` and `<0191> Tj` for the raised `2` at
  `x + adv(H)`, `y + 3`, then `1 0 0 -1 42.0782 112 Tm` and `[<001B>] TJ` for the `O` back on the
  baseline at `x + adv(H) + adv(2)`.

## What this fixture deliberately avoids

**The accented letter is spelled one way only.** FS-06 OPEN-14 chooses the *shortest* string when two
clusters of one document reach one gid with different strings: a document that typed `e` and U+0301 in
one run and U+00E9 in another would extract both as U+00E9, and this fixture's key assertion would be
false by design. The row is FS-06's to close; this fixture stays out of its subject, exactly as
`TXT/subset-determinism` does.

Every paint is **opaque**. FS-07 §4's `TextRun` row carries the same `[gs]` prefix as the paint
rows and §5 defines the shared `ExtGState` it names; both are `F-PDF-alpha`'s, and a translucent
run here would be refused by the emitter rather than drawn without its alpha.

No gid 0 is referenced (FS-07 §7 row 5, W7002 — `PDF/a2b-notdef-tofu`), no PDF/A profile is
requested (`F-PDF-a2b`: the `FontFile2` and the `CIDSet` are §7 rows 4 and 6's objects, and veraPDF's
reading of them is `PDF/a2b-verapdf`'s once that input carries a font), and there is no image.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input: the recipe's shaped display list in the canonical form of FS-08 §6 — REG004's `input.ir.json` slot for an emitter fixture. |
| `font-0.handoff.json` | the input's other half: FS-06 §11.6's handoff for `fonts[0]` minus the bytes — `irFontId`, the subset file's name and SHA-256, the tag, the em, the retained gids and the two maps, ASCII, keys ascending. Produced and pinned by `tests/Rendlio.Text.Tests`. |
| `font-0.subset.ttf` | the handoff's bytes: the FS-06 §11.2–§11.4 subset of the bundled Carlito (OFL-1.1, `src/Rendlio.Text/Assets/Licenses/Carlito-OFL.txt`), 25388 bytes, embedded verbatim as the `FontFile2` stream. Committed because the PDF test assembly cannot produce it and the emitter has to be handed it; the tag it carries is content-derived, so the file is the same on every host. |
| `expected.content.txt` | the golden **content stream**: the operator text of the one page, before deflation. |
| `expected.tounicode.txt` | the golden **ToUnicode CMap** program. |
| `expected.pdf` | the emitted document, **byte for byte** — 12 743 bytes. |
| `expected.pdf.sha256` | its SHA-256, the cross-platform pin `Fs07DoubleRunGateTests` asserts on win-x64 and, through `tools/linux-gate`, on linux-x64. |

**This is the one PDF fixture that commits `expected.pdf` itself, and the reason is the reader.**
`PDF/clip-nesting`, `PDF/dash-strokes` and `PDF/deterministic-double-run` commit a digest and no
binary, because a binary is reviewable by nobody and the file it pins is written to
`artifacts/pdf-determinism/` on every run. Here the key assertion is made by PdfPig from
`tests/Rendlio.Harness`, which references nothing under `src/` and cannot produce the document — so
the document has to be in the tree for it to read. The digest is committed beside it anyway, so the
two halves of the pin stay in the same form as every other fixture's, and
`MinTextFixtureTests.Playing_the_input_reproduces_the_committed_document_byte_for_byte` is what
ties the binary to the emitter on every run.

There is **no `input.xlsx`**: this is an *emitter* fixture, the kind whose input is a display list
rather than a workbook (FS-07 §1). The registry kind and its REG004 slot are
`docs/FEATURE-REGISTRY-TOOLING.md` §6.5.

## The produced document

Covered by `Fs07DoubleRunGateTests` by discovery like every `spec/fixtures/PDF/*/input.ir.json`:
two emissions byte-identical, the emission matching `expected.pdf.sha256` on both platforms, a PDF
a reader written from ISO 32000-1 can walk, and the page stream inflating to
`expected.content.txt`. The six font objects are read back out of the bytes by
`PdfSharpEmitterFontTests` (their order, their references, their values) and by
`MinTextFixtureTests` (the `FontFile2` stream inflates to the FS-06 subset verbatim at its own
`/Length1`, the `CIDSet` bits are the retained gids, the CMap is the handoff's map, and
`XAVHSO+Carlito` is spelled the same in all three places).

**Seen.** `expected.pdf` was rasterised with a renderer outside this tree (MuPDF, through PyMuPDF
1.28) at 4× and read by eye: three lines of Carlito, `Total 1,234.50` in black at the top, `Cafés`
below it with the accent on its `e`, and `H2O` larger and in dark blue with the `2`
sitting below the baseline as a subscript. The same renderer's text extraction — a viewer's
select-all and copy — returned `Total 1,234.50`, `Cafés` (with U+0301 as a character of its own), `H2O`, one line each, and its
warning buffer was empty. The metadata is every PDF fixture's: the document id is the stand-in
`PdfEmission.DeterministicMeta` derives for all of them — the first sixteen bytes of the input's
`meta.sourceSha256`, here the SHA-256 of the empty input — so the trailer's `/ID` and the packet's
UUID are fixed constants (FS-07 OPEN-15's version nibble is whatever `PdfDocumentId` writes), and
the dates are §8.1's.

## Provenance

The strings, sizes, colours and origins are the recipe's, `tests/Rendlio.Text.Tests/MinTextRecipe.cs`;
the glyphs, advances, the subset and its handoff are the shipped FS-06 pipeline's over the bundled
face, committed as the input; the operator text and the objects are the shipped emitter's over that
input. Nothing here was measured from Excel and nothing here needs to be — this is an
*emitter* fixture whose oracle is FS-07 §4's table, ISO 32000-1 and a second PDF reader, not a
workbook. Landed with RE-688.
