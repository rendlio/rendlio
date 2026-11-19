# `.notdef` under PDF/A-2b — FS-07 §7 row 5

**Exercises:** FS-07 §7 row 5 (ISO 19005-2 §6.2.11.8) and the W7002 row of FS-07's warning table.
**Features:** `F-PDF-a2b`.
**Owning FS section:** FS-07 §7 row 5, with FS-06 §6 step 7 (a missing glyph renders gid 0 of the
last-resort font) and FS-06 §11.1–§11.2 (gid 0 is retained in every subset, contours verbatim)
upstream of it, and FS-07 §4 (the `TextRun` and `FillPath` rows) and §11 (the raster path that draws
the same record) beside it.

## The rule, and the three things this fixture is here to say

PDF/A-2b forbids a reference to `.notdef`. Row 5 resolves it without changing what the page looks
like: a missing glyph follows FS-06 §6 step 7's gid-0 rule in **both** profiles and in **both**
back-ends, and under `PdfA2b` the PDF emitter draws that glyph's *outline* as path ops rather than
showing its code.

| FS-07's fixture-table row asks for | State |
|---|---|
| no gid-0 `Tj` reference | **asserted** — over the operator text and over the produced document, and the `Pdf17` control arm shows all six codes |
| W7002 emitted | **asserted** — once, `info`, with the count, under `PdfA2b`; not raised at all under `Pdf17` |
| the drawn outline is the PNG back-end's own gid-0 geometry — one `glyf` record, one decoder, one placement rule | **asserted, in three links, and exactly** — compared segment for segment, at every size this fixture draws, with no tolerance anywhere. The two rasterisations are compared beside it as the sanity check FS-07's row names, and measured below. Nothing is deferred |

`tests/Rendlio.Render.Pdf.Tests/NotdefTofuFixtureTests.cs` is the row-by-row class.

### The third assertion, and why it is three links rather than one comparison

The obvious form — rasterise the PDF and the PNG at one dpi and compare the pixels — is not
available in this tree and would be weaker than what is here if it were. Nothing in the repository
renders a PDF (that is a whole second rasteriser, and FS-07 §10's is the PNG one), so the comparison
would need an external viewer as an oracle; and a comparison at one dpi says the two agreed at that
dpi, where what row 5 needs is that they are drawing **one geometry**.

So the claim is made by construction and measured in the three places that can measure it:

1. **The subset's gid-0 record is the source face's.** The PDF emitter is handed
   `subsetBytes` and nothing else; the raster path is handed the whole face (FS-07 §11's lookup). If
   those two records differed, everything below would be about two glyphs.
   `tests/Rendlio.Text.Tests/NotdefTofuRecipeTests.The_subsets_gid_0_outline_is_the_source_faces_gid_0_outline`
   decodes both and compares them segment for segment, at every size this fixture draws.
2. **One decoder, in a leaf both back-ends reference.** `Rendlio.Ir.SfntGlyphOutlines` decodes a
   `glyf` record's contours — the on/off-curve rule, the implied midpoints, the start-point choice,
   the one fixed closing-edge spelling — and it is the *only* thing in `src/` that does.
   `src/Rendlio.Render.Png/TrueTypeFace.cs` is its raster sink (an `SKPath`, quadratics kept) and
   `PdfEmbeddedFont.TryNotdefOutline` is its vector one (FS-08 §3.1's `M`/`L`/`C`/`Z`, each quadratic
   raised to the exactly equal cubic). `Fs06SubsetContractTests.The_only_sfnt_readers_in_src_are_this_fronts_and_the_shared_outline_one`
   is the census that keeps it the only one, and
   `tests/Rendlio.Render.Png.Tests/SharedOutlineReaderTests.Both_sinks_are_faithful_to_one_walk_of_one_record`
   records the walk once through the public sink and holds both spellings to it — every glyph of all
   eight bundled faces, exactly, with no tolerance anywhere.
3. **What this stream draws is that decoding, at the placement both back-ends compute.**
   `NotdefTofuFixtureTests.Each_placeholder_is_the_glyf_records_own_outline_at_the_glyphs_resolved_origin`
   parses every filled path back out of the operator text and compares it against
   `SfntGlyphOutlines.Outline(0, sizePt)` translated by `GlyphPlacement.Resolve` — the same shared
   placement FS-07 §4 makes the PNG path use.

That is stronger than a pixel compare in the direction that matters: it fails if the two paths are
ever computed from different bytes, at any dpi, on any platform.

### The sanity check: the pixels, looked at, and what they retired

FS-07 §7 row 5 and its fixture row both used to state the acceptance as "pixel-identical", and this
is the measurement that retired the word (the FS now states it as the one-geometry claim above, and
names the raster comparison as the check beside it). The two artefacts are rasterised by two
different scan converters, so they cannot be identical. Rendered side by side at 144 dpi on
2026-11-17 — the `PdfA2b` and `Pdf17` documents through MuPDF 1.29, the PNG back-end through its own
Skia path:

| pair | differing pixels | max delta |
|---|---|---|
| `PdfA2b` vs `Pdf17`, **one** rasteriser | 837 / 165888 (0.505 %) | 64 / 255 |
| `PdfA2b` vs the PNG back-end | 1478 / 165888 (0.891 %) | 69 / 255 |
| `Pdf17` vs the PNG back-end | 1517 / 165888 (0.914 %) | 88 / 255 |

All three pages carry their ink in the same place — bounding boxes `(48, 63)–(150, 223)`,
`(48, 64)–(150, 223)` and `(48, 63)–(150, 223)`, a single row of anti-aliasing apart — and every
difference is edge coverage. **The load-bearing row is the first one:** the two profiles differ by
half a percent *through the same rasteriser*, on a page whose only difference is that one shows a
glyph and the other fills its outline. So a literal reading of "pixel-identical" is not achievable by
any emitter and is not what row 5 can be asked to deliver; what it can deliver, and what FS-07 now
asks for, is that the two back-ends draw **one geometry**. That is the claim this fixture makes, and
the raster comparison is the sanity check beside it rather than the proof.

**What the seam question turned out to be.** This child was written expecting to have to grow FS-06
§11.6's handoff with a gid-0 outline, "the same seam the `/W` array hit", or else to file the
remainder as gated. Neither was needed and neither would have been right. `Rendlio.Text`'s sfnt
reader hands over glyph records as *bytes* and decodes no contour, so it could not have supplied the
geometry without a new decoder; and the decoder that does exist — the one FS-07 §11 (RE-937) landed
so that raster geometry would be "one record read twice" — was the one whose output this fixture's
third assertion is against. Homing it in `Rendlio.Ir`, the leaf both emitters already reference, is
FS-07 §4's own answer for `GlyphPlacement` applied a second time. FS-06 §11.6's "exactly one sfnt
reader exists in the tree" was corrected with it: it had already been false, and the census that
should have caught it looked at file names.

## Intent

One 288 × 144 pt page, a white background, three text runs, six missing glyphs.

The missing character is **U+2318 PLACE OF INTEREST SIGN** (⌘), and the choice is load-bearing on two
counts. It is uncovered by the whole FS-06 §6.4 chain — neither bundled face has it, and with no
`--fonts-dir` the chain ends at the last-resort Carlito, so §6 step 7 draws gid 0. And its `Script`
is `Common`, so FS-06 §6.2's itemizer attaches it to its neighbours instead of cutting a run at it —
which is the only reason the *middle-of-a-run* case is reachable at all. A Han or Thai character
would have been cut into a run of its own and the interesting case would quietly have become the
trivial one. Both properties are asserted in `NotdefTofuRecipeTests`, so a later bundled face that
covered U+2318 reddens the producer rather than making the PDF assertions vacuous.

| run | text | glyphs | placeholders | what it is for |
|---|---|---|---|---|
| 0 | `AB⌘CD` | 5 | 1, at index 2 | **the middle case.** A shown glyph moves a viewer's pen by the font's advance and a path moves it by nothing, so `C` and `D` are only in the right place if the emitter restarts its text matrix at an absolute origin |
| 1 | `⌘AB⌘⌘CD⌘` | 8 | 4 | leading, an adjacent **pair**, and trailing — a stretch of shown glyphs broken at every position it can be broken at |
| 2 | `⌘` | 1 | 1 | a run that is **nothing but** a placeholder: no text object is opened for it at all. At 16 pt and in a second colour, so the same `glyf` record is drawn at a second scale and the fill colour is the run's rather than a constant |

**Six placeholders, and the number is the point.** W7002 is one entry per document carrying a count,
so a fixture with one missing glyph could not tell a per-glyph warning from a per-document one, and a
fixture with all six in one run could not tell a per-run one either.

## What this fixture does not cover, and where that is stated

**A CFF-flavoured font.** Row 5 reads gid 0 out of the subset's `glyf` record, and an `OTTO` face has
no `glyf` — its outlines are Type 2 charstrings, which nothing in this tree decodes (FS-07 OPEN-14's
open half). The fallback in force is FS-07 **OPEN-19**: the glyph is *omitted* — nothing drawn,
nothing referenced — and **W7004** plus one `unsupported` `F-PDF-a2b` occurrence states the loss, so
the engine reports what it cannot render instead of throwing for content (FS-00 §10).

That branch is not exercised by this fixture, and deliberately: no bundled face is CFF-flavoured
(FS-06 §1 admits one only through `--fonts-dir` or the opt-in system scan), so covering it here would
mean vendoring an `.otf` and taking an ADR-016 licence decision this rule does not need. It is
asserted instead over a hand-assembled `OTTO` subset, in
`tests/Rendlio.Render.Pdf.Tests/Fs07NotdefFallbackTests.cs` — the count, the absent path, the
still-absent gid-0 reference, and the report entry — with `SyntheticSubset` carrying the argument for
why the bytes are assembled rather than vendored.

## What the substitution costs, stated because nothing else states it

`font-0.handoff.json` maps gid 0 to `⌘`: FS-06 §11.6's `gid → unicode` map is per cluster lead glyph,
and a missing character's cluster leads with gid 0. Under `Pdf17` that makes the tofu extractable as
U+2318. Under `PdfA2b` nothing shows gid 0 at all, so the entry is present in the `ToUnicode` CMap
and unreachable through the content stream — the character is not in the page's text.

That is inherent to row 5 as FS-07 states it: a document cannot both decline to reference `.notdef`
and carry it in its shown text. FS-07 §4's ToUnicode paragraph is about the CMap and is unaffected;
no FS text claims extraction of a substituted glyph, and **none is invented here**. PDF has a
construct that would recover it (`/ActualText` marked content, ISO 32000-1 §14.9.4) and FS-07 names
no such thing, so it is filed rather than added — `[discovered:RE-691]`, tier-2.

## Files

| file | role |
|---|---|
| `input.ir.json` | the display list. Produced by `tests/Rendlio.Text.Tests/NotdefTofuRecipe.cs` — shaped and subset by the shipped FS-06 stages over the bundled Carlito — and committed canonical (FS-08 §6) |
| `font-0.handoff.json` | FS-06 §11.6's handoff for `fonts[0]`, minus the bytes: the tag, the em, `maxp.numGlyphs`, the retained gids and the two maps |
| `font-0.subset.ttf` | the bytes — the FS-06 §11.2–§11.4 subset, **23472** bytes, `sha256 3a288c1310bce59226d0a83c8c33411d790598d2d17951be957922c1233963d0`, embedded as `CKSPFY+Carlito` |
| `expected.a2b.content.txt` | the page's operator text under `PdfProfile.PdfA2b` — where row 5 applies |
| `expected.pdf17.content.txt` | the same page under `PdfProfile.Pdf17` — **the control arm**, where gid 0 is shown like any other glyph |
| `expected.pdf.sha256` | the SHA-256 of the whole produced **Pdf17** document, the cross-platform pin every PDF fixture carries (FS-07 §8) |

There is **no `input.xlsx`**: this is an *emitter* fixture, whose input is a display list rather than
a workbook (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5, REG004's `input.ir.json` slot).

**Two goldens rather than one, and that is the fixture's shape.** Row 5 is conditioned on the profile
and the FS says so, so a fixture that only ever emitted `PdfA2b` could not tell "the emitter
implements row 5" from "the emitter cannot write a gid-0 code at all". The two files are 400 and 22
lines: the difference is six glyph outlines, and it is meant to be read.

Regenerate all of them with `RENDLIO_WRITE_FIXTURES=1`, inputs first
(`tests/Rendlio.Text.Tests`' `NotdefTofuRecipeTests`) and outputs after
(`tests/Rendlio.Render.Pdf.Tests`' `NotdefTofuFixtureTests`), because the outputs are derived from
the inputs.

## What Carlito's `.notdef` actually is

Not the hollow box W7002's wording pictures: a **question mark inside a frame** — 4 contours, 43
cubics, 9 straight edges, measured 2026-11-17 on the committed subset and pinned by
`The_placeholder_outline_has_contours_so_the_assertion_above_is_not_vacuous`. Pinned as a shape
rather than as "not empty", because "the emitted path equals the decoded outline" is satisfied
trivially by two empty lists, and a decoder that had lost every curve would still be "not empty".
The warning's wording is FS-07's and is transcribed verbatim (FS-09 §6); it is not this fixture's to
correct.

## veraPDF

This fixture is validated like every other: `tools/verapdf-gate/verapdf-gate.ps1` recurses
`artifacts/pdf-a2b/` — which every run of the suite fills with the `PdfA2b` emission of every
`spec/fixtures/PDF/*/input.ir.json` — and the bar is **zero failed rules**. `build.yml`'s
"PDF/A-2b conformance" step is where CI runs it. Row 5 was the one row `PDF/a2b-verapdf`'s README
recorded as unreached by the gate, for the reason it gave: no document this tree could produce drew a
missing glyph, so the validator had nothing to report for it. This fixture is what puts the rule
under the instrument.
