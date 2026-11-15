# PDF/dash-strokes

**Exercises:** the three paint rows of FS-07 §4's operator table that are not a rectangle —
`FillPath` → `rg` + `m`/`l`/`c`/`h` + `f`/`f*`, `StrokePath` → `R G B RG` + `w w` + `[d…] 0 d` +
`<cap> J <join> j 10 M` + path + `S`, and `Line` → the same paint state at `0 J 0 j` plus
`x1 y1 m x2 y2 l S`.
**Feature:** `F-PDF-17`.
**Owning FS section:** FS-07 §4 (op → PDF operator mapping), §3 (coordinate mapping), §5 (colour);
FS-08 §3.1 (the path language and the cap/join value sets).

## Intent

One page, eight ops, arranged so that **every operand FS-07 §4 makes a function of the op is
exercised, and every one it fixes is exercised twice**. §4's stroke row has four operand groups and
only one of them — the miter limit — is a constant of the mapping; the rest come from the op, and a
fixture that carried one stroke would agree with an emitter that hard-coded all four.

| # | op | what it separates |
|---|---|---|
| 1 | `fillRect` 0 0 432 288, white | the page background. PNG has no intrinsic one (FS-07 §10.2), so the raster this page is compared against needs it; the PDF does not care. |
| 2 | `strokePath` blue, 6 pt, `dash [9, 12]`, **butt cap, miter join** | the row's default cap and join — omitted from `input.ir.json` per FS-08 §6.1 rule 2, which is exactly why they need to reach the stream anyway: `0 J 0 j` is also the PDF initial state, so an emitter that wrote nothing would pass on this op alone and fail on ops 3 and 4. |
| 3 | `strokePath` red, 6 pt, **solid**, **round cap, round join** | the undashed case, which writes `[] 0 d` — ISO 32000-1 §8.4.3.6's own spelling of an unbroken line, and hence the faithful rendering of FS-08 §3.1's absent `dash`. See "Why a solid stroke writes `[] 0 d`" below; what FS-08 §7 rejects is an empty array in the *IR*, which is a different statement. |
| 4 | `strokePath` green, 6 pt, `dash [12, 15, 3, 15]`, **square cap, bevel join** | the third of each. With ops 2 and 3 it makes all three `cap` and all three `join` values present, which is what FS-07's Fixtures row for this fixture asks for. Its dash array has four elements where op 2's has two, so a golden that had transcribed one array over the other shows. |
| 5 | `line` black, 4 pt, `dash [9, 4.5, 1.5]` | FS-08 §3.1 gives `line` no `cap` and no `join`, so §4's Line row writes `EmitterStrokeState.LineOpCap`/`.LineOpJoin` — butt and miter. The op **immediately before it is at square/bevel**, so an emitter that left the paint as the previous op set it writes `2 J 2 j` here: one display list, two renderings, which FS-00 §3 R4 forbids. The array is **odd-length**, which PDF cycles (ISO 32000-1 §8.4.3.6) and Skia cannot take — the raster back-end doubles it, this side writes it verbatim, and the two draw the same dashes. |
| 6 | `line` purple, 4.25 pt, **solid** | the second `line`, so the row's own constants are checked twice rather than once, and a fractional `widthPt` for the operand formatter. It is also **the witness for the `[] 0 d` rule**: it follows a dashed op, and its butt caps project nothing, so a leaked dash pattern is plainly visible on it and on nothing else on this page. |
| 7 | `fillPath` orange, **`nonzero`**, a pentagram | `f`. |
| 8 | `fillPath` blue, **`evenodd`**, the same pentagram 120 pt lower | `f*` — and the reason both stars are pentagrams. On a convex path the two operators paint identical pixels, so a golden with `f` and `f*` swapped would still look right and a raster comparison would still pass. A pentagram's centre has winding number 2 and crossing count 4: **filled under `nonzero`, a pentagonal hole under `evenodd`**. That hole is the whole of the difference, and it is visible. |

## The numbers, and why these ones

**The three strokes are the same five segments, one row lower each time.** `M`, `L`, `L`, `C`, `L`
at `y`, `y + 36` and `y + 54` for `y = 24`, `84`, `144`, all at 6 pt. They differ **only** in cap,
join, dash and colour, so the raster they are compared against is a comparison of caps and joins
rather than of three unrelated shapes. The vertex at `(60, y)` is a **90° corner** — miter ratio
`1 / sin 45° ≈ 1.414`, well inside the fixed limit of 10, so the miter is drawn rather than cut
back to a bevel and the three joins are three different pictures. Both ends of the path are free,
so both caps are visible.

**The `C` is there because §4 says cubics and nothing else.** FS-08 §3.1's path language is `M`
(2 args), `L` (2), `C` (6) and `Z` (0) — producers pre-flatten arcs — so `c` is the only curve
operator a content stream can carry, and a fixture without one leaves the six-operand row of the
mapping untested. `Z` → `h` is in the two fill paths.

**Pentagram vertices** are `centre + 60 · (cos θ, sin θ)` at `θ = −90° + 144° k`, traversed in `k`
order, which is the `{5/2}` star polygon and is what makes the path self-intersect:

| k | θ | op 7 (centre 312, 84) | op 8 (centre 312, 204) |
|---|---|---|---|
| 0 | −90° | 312, 24 | 312, 144 |
| 1 | 54° | 347.2671, 132.541 | 347.2671, 252.541 |
| 2 | 198° | 254.9366, 65.459 | 254.9366, 185.459 |
| 3 | 342° | 369.0634, 65.459 | 369.0634, 185.459 |
| 4 | 126° | 276.7329, 132.541 | 276.7329, 252.541 |

Those are the only fractional coordinates on the page, and they are fractional to four decimal
places — the quantum FS-08 §6.1 rule 6 already holds a point value to. So the golden shows a
coordinate written verbatim at the finest resolution the IR carries, and the operands in
`expected.content.txt` can be read straight off `input.ir.json`. `4.5`, `1.5` and `4.25` do the same
job for a dash length and a stroke width.

**Every gap is wider than the caps that project into it, and that is not decoration.** A round or
square cap extends half the stroke width past *each* end of *every* dash, so two of them close a
gap narrower than the stroke width and the dashed stroke renders solid. The first draft of this page
had exactly that — op 4 at 6 pt with 3 pt gaps under a square cap, and op 3 inheriting 4.5 pt gaps
under a round one — and both looked solid in Chrome, which is a fixture that has stopped testing its
own subject while still passing every assertion about its own text. Hence op 2's 12 pt gaps at butt
caps and op 4's 15 pt gaps at square ones: `15 − 6 = 9 pt` still visibly open. Op 5 is a `line`, so
its caps are butt and project nothing, and its gaps can be small. The rule is asserted, not just
written down: `DashStrokesFixtureTests.Each_dashed_strokes_gaps_are_wider_than_its_own_cap_projection`.

**Colours.** FS-07 §5 emits `component / 255` at four decimal places, so each paint was chosen to
land somewhere the rounding can be read:

| op | colour | channel bytes | operands |
|---|---|---|---|
| 1 | white | 255, 255, 255 | `1.0000 1.0000 1.0000` |
| 2 | blue | 68, 114, 196 | `0.2667 0.4471 0.7686` |
| 3 | red | 192, 0, 0 | `0.7529 0.0000 0.0000` |
| 4 | green | 0, 176, 80 | `0.0000 0.6902 0.3137` |
| 5 | black | 0, 0, 0 | `0.0000 0.0000 0.0000` |
| 6 | purple | 112, 48, 160 | `0.4392 0.1882 0.6275` |
| 7 | orange | 237, 125, 49 | `0.9294 0.4902 0.1922` |
| 8 | blue | 68, 114, 196 | `0.2667 0.4471 0.7686` |

Ops 2 and 8 share a colour deliberately: it reaches the stream as `RG` for the stroke and `rg` for
the fill, which are two graphics-state parameters, and an emitter that wrote `rg` on a stroke row
would set the fill colour and then stroke in whatever the page last stroked with.

Every paint is **opaque** (`alpha = ff`) on purpose. FS-07 §4 prefixes a paint with a `gs` when
alpha < 255 and §5 defines the shared `ExtGState` objects it names; both belong to `F-PDF-alpha`,
whose fixture `spec/fixtures/PDF/alpha-extgstate` paints a translucent `fillPath`, `strokePath` and
`line` of its own. A translucent paint here would add a `gs` line to the golden above and move this
fixture onto that row's subject — the paint state is what this one separates.

## What this fixture deliberately does not carry

No `save`/`restore` and no `clipRect`: the graphics-state stack is `PDF/clip-nesting`'s subject and
this one's is the paint state. No text and no image — `F-PDF-embed-subset` and `F-PDF-images`.

## Cap and join are the op's own, and nothing here is approximated

FS-07 OPEN-5 asked whether the two back-ends honour FS-08 §3.1's three caps and three joins or
narrow them to butt and miter, and it **resolved to honouring all six** (RE-764). So there is no
`ReportBuilder` entry behind any op on this page, no feature row for a narrowed cap and no `W7xxx`
code — deliberately, because nothing raises one. FS-00 §10 is satisfied by removing the deviation
rather than by reporting it, and this fixture is what holds the emitter to that: an emitter that
drew butt for op 3's `round` would be wrong twice, unfaithful and silent, and its golden would
differ from this one at `1 J`.

The same six values are drawn by the raster back-end from the same `input.ir.json`
(FS-07 §11), and `PNG/pdf-raster-agreement` is where the two are required to agree in pixels.

## Why a solid stroke writes `[] 0 d`

FS-08 §3.1 spells a solid stroke as an **absent** `dash`, and this page's two of them reach the
stream as the **empty array** rather than as no operator at all. The dash pattern is a
graphics-state parameter (ISO 32000-1 §8.4.3.6), so omitting the operator does not reset it — it
leaves whatever pattern the last stroke on the page set, and a stroke's appearance then depends on
which op preceded it. That is one display list and two renderings, which FS-00 §3 R4 forbids, and it
is the same argument FS-07 §4's Line row already makes for the cap and the join.

It was **measured, not reasoned**: an earlier draft of this fixture omitted the operator, and op 6
— solid, purple — rendered in Chrome as a dashed line in op 5's `[9 4.5 1.5]` pattern. FS-07 §4 now
states the rule in prose. The raster back-end needed no change and has no counterpart clause: its
stroke paint assigns the dash effect on every op, so `null` already means solid there.

## Provenance

`expected.content.txt` was derived from FS-07 §4's table independently of the emitter, then compared
against what the emitter produces. That comparison found a defect **in the emitter** (a doubled
space before each path-construction operator), and the page was then rendered in Chrome inside a
minimal hand-written PDF wrapper, which found the second one above. Both were fixed in the emitter
rather than transcribed into the golden. Every side of this is read against the FS text and ISO
32000-1, and none of it is evidence about Excel: this is an *emitter* fixture, whose oracle is the
operator table, not a workbook.

## Files

| file | role |
|---|---|
| `input.ir.json` | the input. A hand-authored `DocumentIr` in the canonical form of FS-08 §6. |
| `expected.content.txt` | the golden **content stream**: the operator text of the one page, exactly as emitted. |
| `expected.pdf.sha256` | the SHA-256 of the whole produced PDF, added with the document layer (FS-07 §8) — one constant the Windows run and the Ubuntu run assert against identically. `spec/fixtures/PDF/deterministic-double-run/README.md` explains what that pin is and is not. |

There is **no `input.xlsx`**: this is an *emitter* fixture, the kind whose input is a display list
rather than a workbook, because FS-07 §1 states the emitter's contract over a `DocumentIr`. The
registry kind and its REG004 slot are `docs/FEATURE-REGISTRY-TOOLING.md` §6.5; the worked example is
`spec/fixtures/PNG/dpi-scaling/`.

There is **no `expected.pdf`**: a committed binary would be reviewable by nobody and would need
regenerating by hand on every deliberate change. `expected.pdf.sha256` is the same pin in a form a
person can read, and the file it pins is written to `artifacts/pdf-determinism/` by every run of the
suite for anyone who wants to open it.

## The produced document

`tests/Rendlio.Render.Pdf.Tests/Fs07DoubleRunGateTests.cs` covers this directory the way it covers
every `spec/fixtures/PDF/*/input.ir.json` — by **discovery**, not by name: two emissions are
byte-identical, the emission matches `expected.pdf.sha256` on win-x64 and on linux-x64
(`tools/linux-gate/linux-gate.ps1 engine`), the file is a PDF a reader written from ISO 32000-1 can
walk, and — because this fixture commits a golden — the page's stream object, inflated by a decoder
this repository did not write, is `expected.content.txt` byte for byte
(`The_page_stream_inflates_to_the_fixtures_own_golden`). That last row is the one this fixture adds
to the gate. The three paint rows it exercises reached a whole document only when `PdfSharpEmitter`
routed `FillPath`, `StrokePath` and `Line` to `PdfContentWriter` instead of throwing the placeholder
it carried while those rows were still this fixture's owner's to land, and the golden is what says
the route landed on the right rows: byte identity and a digest would be just as satisfied by a
document that drew every stroke with the wrong operator, provided it did so twice.

**Seen.** The emitted `artifacts/pdf-determinism/<tfm>/PDF-dash-strokes.pdf` was rasterised with a
PDF renderer outside this tree (MuPDF, through PyMuPDF 1.28) and read against the op table above, by
eye and by pixel. By eye: the three strokes sit one row lower each, blue dashed with a sharp mitred
corner and flat ends, red unbroken with rounded ends and a rounded corner, green dashed with square
ends that project past each dash and a cut-off corner; below them the black `line` cycles its
odd-length pattern long-short-long and the purple `line` under it is unbroken; on the right the
`nonzero` pentagram is a solid orange star and the `evenodd` one is a blue star with a white
pentagonal hole. By pixel, at the input's own coordinates: the `nonzero` centre `(312, 84)` reads
`(236, 125, 49)` and the `evenodd` centre `(312, 204)` reads `(255, 255, 255)`; op 5's line carries
ink on 50 % of two hundred samples along its length and op 6's on 100 %, which is `[] 0 d` holding in
the produced document and not only in the golden's text; and the red and green strokes' 90° corners
at `(60, 84)` and `(60, 144)` read their own paints, `(191, 0, 0)` and `(0, 176, 79)`. The image is in
this change's internal notes; the artefact is regenerated by every run of the suite, so anyone can
repeat it.
