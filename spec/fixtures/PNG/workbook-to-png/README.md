# PNG/workbook-to-png

**Exercises:** FS-00 §3's pipeline end to end for `--format png` — PARSE → MODEL → the FS-06 text
stage → LAYOUT → FS-07 §10's rasteriser → FS-12 §10's write scope — as `Rendlio.Engine`'s
`WorkbookConversion` composes it. Within that: FS-07 §10.1 (the points → pixels formula, per page),
§10.2 (the surface and the white prefill), §10.3 (the encode, and the chunks it does *not* write),
§10.4 (one file per printed page, `{stem}`/`{page}`/`{pages}`), §11 (the `fontId` → face lookup the
Engine wires), FS-10 §2 (`--pages`, `--dpi`, `--png-pattern`, `--emit-ir`), FS-12 §10 items 1–2 (the
set is promoted whole or not at all).

**Registered under:** `F-PNG-raster` and `F-PNG-naming`. The other PNG fixtures drive the two fronts
from a hand-authored display list (`PNG/dpi-scaling`, `PNG/deterministic-encode`,
`PNG/text-placement`, `PNG/pattern-naming`); what none of them can show is that a **workbook**
reaches them, and that is this one's subject. It is the raster counterpart of
[`spec/fixtures/PDF/workbook-to-pdf`](../../PDF/workbook-to-pdf/) and is absent from FS-07's own
Fixtures table for the reason that one is: the table is a table of emitter fixtures.

**Expected outcome:** **four** PNG files — `input-1.png` … `input-4.png` — in the `-o` directory and
nothing else, `pages.count = 4`, and `result.status = "warnings"` with exactly three warnings
(`W3001`, `W5002`, `W9001`), none of them the rasteriser's, and exactly two feature entries, neither
of them the font substitution's (FS-06 §3.1).

## Intent

The smallest committed workbook whose pages are not all the same size.

| what the package states | why this pipeline needs it |
|---|---|
| four visible worksheets, each with its own `pageSetup` | four pages, and FS-07 §10.1's `ceil(lengthPt × dpi / 72)` therefore has four different answers. A rasteriser that sized every page from the first one passes every single-page fixture in the tree and fails here |
| A4 landscape, an unknown paper code, explicit `paperWidth`/`paperHeight`, and no `pageSetup` at all | the four states of FS-03 §5.1's decision, which is what makes those four sizes *different* rather than four copies of Letter |
| three inline-string cells on every sheet | FS-03 §8's cell pass has text to shape, so the pages carry `text` ops and the raster path has to reach FS-07 §11's `fontId` → face lookup. Without them the seam this change wires would be unexercised |

### The input is a copy, on purpose

`input.xlsx` is a **byte-for-byte copy** of
[`spec/fixtures/LAY/paper-orientation/input.xlsx`](../../LAY/paper-orientation/input.xlsx) — same
sha256, `c57ff0e3ca0b13b9f46e4ec5f036aa9c31f3834396ee3fa4eb6946a15c6a832d`, 7 074 bytes. Its row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) carries that file's verdict, evidence and
Excel build because it **is** that file.

Copied rather than authored for the reason `PNG/cli-pages` and `PDF/workbook-to-pdf` were: XLV021
wants an *observed* verdict and only a probe run against local Excel can write one
([`spec/fixtures/README.md`](../../README.md) §4), and this fixture's subject is what the engine does
with a workbook rather than what is in it.
`WorkbookToPngFixtureTests.The_input_is_the_byte_for_byte_copy_its_ledger_row_says_it_is` compares
the two files, so regenerating either one reds a named test rather than letting that hash go stale.

**A third path over one workbook's bytes, and the three do not overlap.**
`LAY/paper-orientation` owns FS-03 §5 and asserts paper sizes; `PNG/cli-pages` owns the command line
and asserts exit codes; this one asserts the files a conversion writes. Nothing here says anything
about paper sizes — the page geometry below is read out of the emitted IR and handed to
`PngGeometry`, so what is pinned is that the raster is the formula's answer *for that page*, not
that A4 landscape is 841.89 × 595.28 pt.

## Ground truth

**Measured on this tree, from the produced files** — the numbers below are what the run does, not a
prediction of it. Every one is asserted by a named test; none is a transcription that nothing checks.
The row that keeps this section honest is
`WorkbookToPngFixtureTests.Every_number_the_README_publishes_as_ground_truth_is_the_one_this_run_produces`.
**The digests do not stand in for them:** they pin the files, so they move when any of these moves —
and they move the same way for a hundred other reasons and name none of them.

The run is `--format png --dpi 96 --deterministic`, with the default `--png-pattern`.

| page | sheet | page size (pt) | raster at 96 dpi | file | bytes |
|---|---|---|---|---|---|
| 1 | `A4Landscape` | 841.8898 × 595.2756 | 1123 × 794 | `input-1.png` | 30 110 |
| 2 | `UnknownCode` | 612 × 792 | 816 × 1056 | `input-2.png` | 29 459 |
| 3 | `ExplicitDimensions` | 595.2756 × 841.8898 | 794 × 1123 | `input-3.png` | 30 245 |
| 4 | `Default` | 612 × 792 | 816 × 1056 | `input-4.png` | 29 046 |

Pages 2 and 4 are the same size and are **not** the same file: `UnknownCode` and `Default` carry
different cell text, so their digests differ. That is the pair that would hide a rasteriser drawing
one page four times.

| fact | value | where it comes from |
|---|---|---|
| files written | 4, named by FS-07 §10.4's default pattern | one per printed page; `{stem}` is `input` |
| ops per page | 17, 17, 17, 14 | FS-03 §12's layers: the page-background `fillRect`, three clipped `text` runs (§8), and FS-15 §9's `fillPath` last. The fourth page is three ops short because `Default!A1`'s text fits column A and skips §8.10's wrapper — the one cell of twelve that does |
| text ops | 12 — three per page | one per inline-string cell |
| fonts | 1 — Carlito, weight 400, upright | FS-08 §3's `fonts[]`; the package names a family this build metric-substitutes, which is the `W5002` below |
| warnings | `W3001`, `W5002` | the unknown paper code (FS-03 §5.1), the font substitution (FS-06 §1) |
| feature entries | 2 — `F-LAY-paper` and `F-LAY-spill` (count 11), both `approximated` | FS-09 §3 filters `rendered` in convert mode, and the font substitution is now on that side of the filter: Calibri takes FS-06 §3's `metric-substitute` row and §3.1 grades that class `rendered`, so `F-TXT-metric-subst` and `F-TXT-resolution` leave this list while the `W5002` and the `fonts.substitutions[]` row above stay. The spill entry is FS-03 **OPEN-46**'s: eleven of the twelve cells are wider than column A with nothing significant in B onwards, so §8.8's walk runs out of print range and §8.10 cuts each at A's right edge |
| `pages.count` | 4 | the number of **files written** — see "What `{page}` counts" below |

**No warning and no feature entry is the rasteriser's, and that is the point of listing all of
them.** FS-07 §11 declares no report entry — nothing in the op mapping is approximated, and `image`,
the one thing that would be, is unreachable **by this fixture**: FS-07 OPEN-7 is closed for both
back-ends — the raster half by RE-1232's §11 `Image` row, the PDF half by RE-1231's §6 table — and
this workbook declares no `images[]` entry for either to draw. So the second emit arm added no
deviation of its own: the two entries are FS-03 §5.1's substituted paper size and FS-03 §8.8's clip
at the print range's edge, and both are raised before a pixel is written. The third warning, FS-06
§1's metric substitution, no longer has a feature entry beside it — §3.1 grades a metric-compatible
substitute `rendered` because it changes the outlines and none of the geometry — which is why the
warning list is one longer than the feature list and is itself worth reading here: the substitution
is reported, in `warnings` and in `fonts.substitutions[]`, and is not charged as a deviation. These
two lists are what say so.

### The per-page digests

```
input-1.png  dd425867b78a07a222bd4e9f65f8bff904bf063c13b2b5d7f827687d5058de9d
input-2.png  20ded2b16f6c5a1ae968827d13e29726e72a4a7e1840540945896238a0d9b967
input-3.png  38a854d255cb854ee4a0c71cc7142e325974d0d30838c75cd213bb7ffc7e3051
input-4.png  6d0dd3d94ce7133e7d16f6b54ef3aff4bddd66bc6c0b0620223b03eda86e89e9
```

**One table, asserted by the Windows run and by the Ubuntu run** — `PNG/text-placement`'s pattern,
and `TXT/subset-determinism`'s README for why one constant read on two platforms is the cross-compare
and two self-regenerated expectations are not. They are not an oracle: nothing outside this
repository knows what SkiaSharp 3.119.0 *should* rasterise this workbook to. They are change
detectors for exactly what FS-07 §8 forbids — bytes moving without a commit, and bytes that depend on
the host.

**They hold across platforms because the pages' text does not go through a scaler.** FS-07 §11 reads
each glyph's outline out of the face's own `glyf` record and draws it with `canvas.DrawPath`; the
retired text-blob row handed each glyph to DirectWrite on Windows and FreeType on Linux and measured
different pixels (FS-07 OPEN-14, RE-679). A change that put a scaler back on this route reds all four
rows on one platform only.

They also move with the engine version, and the test asserts `RendlioBuild.Version` *first* so a
release bump reds with the cause named rather than with four hex mismatches to diagnose — even though
FS-07 §10.3 puts no producer string and no timestamp into a PNG, so a bump alone moves nothing here.

## What the fixture refuses

Four refusals ride on the **options** a run states. None invents a warning code — FS-00 §15 rule 2
makes that an FS change — and none leaves a file behind, because each is raised before the first
page is rasterised and therefore before anything reaches FS-12 §10's scope.

| asked for | outcome | row |
|---|---|---|
| `--png-pattern sheet.png` on this four-page document | refused, naming the page count and `{page}`, directory left empty | FS-07 §10.4's own stated refusal — the first build that can reach it, because it is a rule about a page count |
| `--png-pattern "{sheet}.png"` | refused for the **token**, which is the earlier fault | **FS-07 OPEN-9** — a `{` must open one of the three tokens |
| the default pattern with an input that has no file name | refused, saying to name the pages with a pattern that has no `{stem}` | **FS-10 OPEN-22** |
| `--format pdf` to a directory, or `--format png` to a file | refused as an argument fault (exit 5, a host defect) rather than written to the wrong shape of path | **FS-10 OPEN-21** — the CLI's own pre-flight, which turns the user-facing half into exit 3, lands with the change that cuts `convert` over to this pipeline |

`page-{page}.png` with the same nameless input converts normally: the third row is about the one
token that has nothing to expand from, not about piped input.

Two more failures ride on the *destination* and the *resolution* rather than on the pattern, and
neither is a `ConversionRefusedException` or is raised before the input is opened:

| asked for | outcome | row |
|---|---|---|
| an `-o` directory that is not there | the write fails, exit 5, and the directory is **not** created on the way | **FS-10 OPEN-21**'s own sentence — "a library caller that names a missing directory gets exit 5 rather than exit 3" until the CLI's pre-flight lands |
| a `--dpi` outside FS-07 §10.1's 96…600 | `ArgumentOutOfRangeException`, exit 5, nothing written | FS-10 §2's reader refuses 95 and 601 with exit 3 *before* a run begins, so a value that reaches the rasteriser is a wiring fault. It throws rather than clamping: a clamp would be a page rasterised at a resolution nobody asked for, with no report entry to name it |

## All or nothing

FS-12 §10 item 2 — "Multi-page PNG output renames only after all pages succeeded" — is the one claim
the eight refusals above cannot show. Each of them is raised before the first page is rasterised, so
the empty directory they leave proves only that nothing was attempted.

So one run here fails **after** the whole set has been written. The obstruction is placed on the
`--emit-ir` temp path and on nothing else — the page names are unobstructed, and `WritePages` reaches
the IR only once the last of them has returned, which the raised exception's own stack confirms. Four
`.rendlio-partial` files therefore existed when the run failed, and what the directory holds
afterwards is nothing at all: no promoted page, and no leftover temp file either (FS-12 §10.3's
disposal). The commit that would have renamed them is `OutputProtocol.Run`'s and was never reached.

A directory standing where a temp file belongs is the device `PartialOutputScopeTests` already uses
for this: permanent rather than transient, provoked on demand, and refused identically on Windows and
POSIX.

## What `{page}` counts

FS-07 §10.4 makes `{page}` "the 1-based page number" and `{pages}` "the total page count" and does
not say whether either is the *document's* or the *selection's*. **FS-07 OPEN-20** records the
silence; the documented fallback in force here is the **document's**, and this fixture is where it is
pinned:

- `--pages 2,4` writes `input-2.png` and `input-4.png`, byte-identical to pages 2 and 4 of the whole
  run — a file's name says which page of the workbook it is, and does not change when the selection
  does.
- `--pages 2 --png-pattern "{page}-of-{pages}.png"` writes `2-of-4.png`, not `2-of-1.png`.
- The report's `pages.count` beside those names is **4 → 2**: the number of files written. The two
  numbers describe different things on purpose, which is the same shape of divergence FS-10 OPEN-10's
  cell already records for `sheets[].printed` — and this run shows both at once, four `printed: true`
  sheets against two files.
- §10.4's missing-`{page}` refusal is measured against the same document, so a `{page}`-less pattern
  is refused on this workbook even under `--pages 2`, which would have written exactly one file. That
  cost is stated in the row rather than discovered later.

## Assertions

`tests/Rendlio.Engine.Tests/WorkbookToPngFixtureTests.cs`:

1. The input is the byte-for-byte copy its ledger row says it is.
2. Four PNG files through `ConversionEngine.Convert`, with no CLI involved, and nothing else in the
   directory.
3. Each file's `IHDR` is FS-07 §10.1's answer for its own page — read off the emitted IR through
   `PngGeometry`, with a non-vacuity check that the four sizes are not all one.
4. Two deterministic runs are byte-identical page for page; each page's SHA-256 is the one constant
   above, asserted at the engine version it was measured at.
5. No page carries a `tEXt` or a `tIME` chunk (FS-07 §10.3), walked rather than searched for.
6. `--pages` writes only the selected pages, under the document's own numbering, and `{pages}` stays
   the document's total.
7. A pattern without `{page}` is the typed refusal and leaves the directory empty (FS-12 §10.3); a
   pattern with a fourth token is refused for the token first.
8. A `{stem}` pattern over an input with no file name is refused; one without `{stem}` converts.
9. Every page carries a `text` op, and `PngRasteriser`'s seamless overload refuses one — so a
   completed run *is* the evidence that FS-07 §11's lookup was supplied.
10. `ResolverFaceSource.FaceBytes` is the resolver's own `FontBytes`, and an id nobody assigned is
    refused rather than answered with a substitute face.
11. Every page ends with FS-15 §9's `fillPath` and carries its red ink.
12. `--emit-ir` writes a validator-clean canonical document beside the set, through the same scope.
13. The report counts the files written, lists all four sheets, and carries exactly the three
    warnings above.
14. Every number this README publishes as ground truth is the one the run produces.
15. A run that fails **after** the whole set has been written promotes nothing and leaves no
    `.rendlio-partial` behind — FS-12 §10 item 2, over a set that really was written (§All or
    nothing above).
16. An `-o` directory that is not there fails the run and is not created on the way (FS-10 OPEN-21);
    a `--dpi` outside §10.1's range throws rather than being clamped.
17. The names *and* the pixels are the same under `de-DE`, `tr-TR` and `ar-SA` — asserted against the
    constants above rather than against a second run, with the host's culture data probed first so
    the theory cannot pass vacuously on a box without ICU.
18. A non-deterministic run needs no entropy and writes the same bytes as a deterministic one: FS-07
    §10.3 puts neither a document id nor a timestamp into a PNG, so §8.6's "differ ONLY in" leaves
    nothing to differ.
19. `{stem}` is the FS-09 §2 *reported* file name's stem, not the path the pipeline opened — the two
    differ for FS-10 §2's `-`, which buffers stdin to a guarded temp file (OPEN-17).
20. `ResolverFaceSource` refuses a null resolver, rather than surfacing it as a
    `NullReferenceException` from inside a page's first text op.

`tests/Rendlio.Engine.Tests/WorkbookConversionTests.cs` keeps the format census beside it: `pdfa` is
the one `--format` value this pipeline still refuses by name, and the day it is not, that test
shrinks rather than going quietly stale. It also holds `ConversionDestination`'s three factories to
setting exactly one of the three kinds each, which is the record's own stated reason for being three
factories rather than three settable members.

## Provenance

Nothing generates this directory. `input.xlsx` is copied from `LAY/paper-orientation`, whose own
README §Intent states what each of its four sheets is for and how the package was authored. There is
no `expected.ir.json`: the targeted assertions above are this fixture's expectation (`docs/FEATURE-REGISTRY-TOOLING.md` §6.5, REG005).

**No `expected.png` set, and no `*.sha256` files either.** The digests belong beside the engine
version they were measured at, and splitting the two across a file and a source constant is how one
of them goes stale — the argument `PDF/workbook-to-pdf`'s README makes for its single digest, over
four.
