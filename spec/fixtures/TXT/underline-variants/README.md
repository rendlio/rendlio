# `TXT/underline-variants`

**Exercises** — FS-06 §8's geometry table: all four `ST_UnderlineValues` underline kinds and the
strikethrough, emitted as `fillRect` ops **after** the `text` ops they decorate, in the IR's y-down
convention. Eight cells: one per kind, one for the 0.5 pt thickness floor, one for the §7
super/subscript interaction, and one for OPEN-6's trailing space.

**Feature ids** — `F-TXT-underline` **and** `F-TXT-strike`. The fixture is listed under both because
§8 is one rule set with two registry entries: the four underline rows and the strikethrough sentence
after them share `pos`, `t`, the span and the paint order, and a workbook that exercised one without
the other could not pin the order the two are emitted in.

**Warning codes** — none. FS-06's W5xxx table has no code for a decoration and FS-00 §8 closes the
set; the fixture's family is one FS-06 §2 bundles, so §1 resolves it in silence, every glyph is
covered, and §8 is a placement rule with no deviation to report. The compat report carries
`F-TXT-underline`, `F-TXT-strike` and `F-TXT-vertalign` as `rendered` beside `F-TXT-resolution` and
`F-TXT-shaping`, and nothing else.

**Open items** — `OPEN-5` (where exactly does an accounting rule sit, and does it stop short of the
cell's edges?) and `OPEN-6` (does Excel's underline span a trailing space?). This fixture answers
**neither**, and which way it points matters: it pins what *Rendlio* does with the formulas FS-06 §8
records, so that OPEN-5's discovery task — this same workbook rendered in Excel at 400% zoom on the
oracle rig — has something to compare against. If Excel turns out to disagree, that is evidence for
the OPEN row and the golden moves with the FS text and the constants, in one change, never alone. The
rig's instructions are
[`docs/internal/oracle-probes/FS-06-open-5-accounting-underline.md`](../../../../docs/internal/oracle-probes/FS-06-open-5-accounting-underline.md).

`OPEN-15` is new with this fixture and is stated in FS-06's Open-decisions table: §8's decoration unit
— per styled run, per shaped run, or per cell for the accounting kinds. See
[Two cases this fixture does not carry](#two-cases-this-fixture-does-not-carry).

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, eight cells `A1`–`A8`. Seven ask one thing of the whole cell and state it on the `cellXfs` entry's own `font` record — `u`, `strike`, `sz` and `name val="Carlito"`; `A7` alone is inline rich text, two `<r>` runs, because only its second run is raised and decorated. [Why that split matters](#excel) is not stylistic |
| `expected.decorations.ir.json` | the golden: FS-06 §6's `text` ops and §8's `fillRect` ops for those eight cells, interleaved in paint order, in canonical IR form |

The eight cells:

| cell | text | runs asking for | what it pins |
|---|---|---|---|
| `A1` | `single` | `single` | one rule at `yB + pos`, height `t`, spanning `wRun` |
| `A2` | `double` | `double` | the second rule at `+ 2t`, which leaves a gap of exactly one `t` |
| `A3` | `singleAccounting` | `singleAccounting` | `y = yB + pos + t` (provisional, OPEN-5) and the **full cell content width** span, which is not `wRun` |
| `A4` | `doubleAccounting` | `doubleAccounting` | both of the above at once |
| `A5` | `strike` | `strike` | the rule above the baseline, at the font's own `OS/2` position and size |
| `A6` | `tiny` | `single` + `strike`, at **5 pt** | the `0.5pt` floor engaged for the underline and, in the same cell, absent for the strike |
| `A7` | `x` + raised `2` | run 2 only: `single` + `strike`, superscript | FS-06 §7's last bullet — the reduced size's metrics at the shifted baseline |
| `A8` | `trail ` | `single` | OPEN-6's trailing space, which `wRun` includes |

Each cell's text is the `ST_UnderlineValues` token it asks for, the way the FS-06 §1 and §3 fixtures
spell their cells with the style they request: a human who opens the workbook can read what each row
is meant to show, and the four rules are then visibly different from one another rather than four
copies of one line.

**Where the workbook states each decoration is not arbitrary.** A style that covers a whole cell goes
on the cell's `font` record, which is how a workbook ordinarily spells one — and for the two
accounting kinds it is the only place desktop Excel draws one from at all (see [Excel](#excel)). Only
`A7` needs rich text, because a cell font cannot say "this half". `TextFixtures.UnderlineRun` derives
that from the declaration rather than carrying a flag beside it, so the two cannot drift: a cell of one
baseline-aligned run goes on the font, anything else is rich text.

**None of it changes what §8 is handed.** FS-01 §6.4 resolves a cell font and a run's overrides into
one `(underline, strike)` pair per run, so the golden below is a function of
`TextFixtures.UnderlineCells` alone and moving a decoration between the two places moves no rect.

### Why the golden is not called `expected.ir.json`

Because it is not one, for the same reason as
[`TXT/vertalign-super-sub`](../vertalign-super-sub/README.md#why-the-golden-is-not-called-expectedirjson).
`expected.ir.json` means *the IR of this workbook*, and nothing can produce that yet: FS-01 §6 turns a
workbook's style records and rich text into the styled runs FS-06 §6 shapes and the `u`/`strike` pairs
§8 reads, and FS-03 places the resolved glyphs in a cell on a page **and computes the cell content
width the accounting kinds span** — both unmerged. `expected.decorations.ir.json` is a document built
**around the decorated runs alone**, so that the canonical serializer (FS-08 §6, the only serializer
any golden may use) has something to serialize. Everything outside `pages[0].ops` is a carrier and
none of it is a claim:

- the page is `1 pt × 1 pt`, the smallest FS-08 §7 admits — chosen precisely so it cannot be mistaken
  for a page FS-03 computed;
- `meta.sourceSha256` is the digest of the empty byte string, because the run that produced these ops
  read no workbook;
- the eight cells' ops sit on one page one after another, each starting at `xPt = 0` — they are eight
  segments in their own coordinates, not a layout;
- `fonts[]` is not a carrier — `ops[].fontId` indexes it and FS-08 §7 rejects a document whose ids do
  not resolve.

The name also distinguishes it from its §7 sibling's `expected.runs.ir.json`, which carries `text` ops
alone. The true `expected.ir.json` lands when FS-01 §6 and FS-03 do, over this same `input.xlsx`.

## The accounting span is an input, not a derivation

FS-06 §8 spans the two accounting kinds over the "full cell content width (cell inner rect minus FS-03
text insets and indent)". Every term of that is **FS-03's**: §2's cell rect, §8.1's 1.5 pt horizontal
text insets and §8.4's indent unit — which is itself provisional under an FS-03 open row. FS-06 owns
no notion of a cell at all: its input is one visual line segment and its output is in that segment's
own coordinates. So `TextDecorator` takes the span from its caller as a `CellContentSpan(xPt,
widthPt)`, and this fixture supplies explicit values rather than computing any:

| input | value | why this value |
|---|---|---|
| `CellContentSpan.XPt` | **−1.5 pt** | FS-03 §8.1's horizontal inset, so the number reads as something a real caller would pass — and it is unmistakably not one this front could have derived, since no run of the fixture starts left of its own segment |
| `CellContentSpan.WidthPt` | **144 pt** | two inches, wider than every run the fixture shapes (the widest is `A4`'s, about 81 pt), so an implementation that spanned the accounting kinds over `wRun` — or the ordinary kinds over the content width — produces different numbers here rather than a plausible-looking golden |

The same span is supplied for all eight cells, including the six that have no accounting run. That is
deliberate: it is what makes the golden show that `single`, `double` and the strikethrough span
`wRun` and read the span not at all.

**Cross-front ordering.** The `expected.ir.json` above needs FS-01 §6 (rich text → runs and
decorations) and FS-03 (cell rects, insets, indent, baselines) before it can exist, so the fronts land
in this order: FS-06 §4/§5/§6 → FS-03 §2/§3/§8 → FS-06 §8/§9. §8's *geometry* does not wait on FS-03 —
that is what taking the span as a parameter buys — but its end-to-end golden does.

## Ground truth — where every number in the golden comes from

Two independent sources, and neither is this pipeline.

**The vertical geometry: the font's own binary tables.** Pinned in
`tests/Rendlio.Text.Tests/CarlitoTables.cs` and read out of the vendored
`src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf` (Carlito 1.104, digest `f6418f70…` per
`src/Rendlio.Text/Assets/manifest.json`) with a throwaway table reader — `post` (version 3.0) for the
underline pair and `OS/2` for the strikeout pair. `FontMetricsTests.Vendored` records the same four
numbers for all twenty-six bundled faces and holds `FontMeasurement.ReadMetrics` to them. An oracle taken
from the code under test would prove only that the code agrees with itself.

`head.unitsPerEm` = **2048**.

| field | design units | em ratio |
|---|---|---|
| `post.underlinePosition` | −103 | −0.05029296875 |
| `post.underlineThickness` | 194 | 0.0947265625 |
| `OS/2.yStrikeoutPosition` | 512 | 0.25 exactly |
| `OS/2.yStrikeoutSize` | 134 | 0.0654296875 |

Two notes on that table, both load-bearing:

- **`underlinePosition` is negative and the IR's `y` grows downwards.** The two signs would cancel, so
  FS-06 §8 writes `pos = |UnderlinePos| × sizePt` and takes the magnitude explicitly. A rule at
  `yB + UnderlinePos` would be drawn *above* the text.
- **The strikeout position is exactly a quarter of the em.** 512/2048 is exact in binary64 at every
  size, which is why half of the golden's strike offsets can be read without arithmetic: −2.75 at
  11 pt, −1.25 at 5 pt.

**The horizontal geometry: FS-06 §6's own output.** §8's claim about the span is that it *is* the
run's advance — `rect.w == ShapedLine.RunAdvancesPt[i]` — so the advances are not re-derived here.
Where they come from is `TXT/shape-kern-liga`, which pins Carlito's `hmtx` advances and its `kern` and
`liga` behaviour against the font's own tables. Two consequences worth stating, because a reader
checking the golden by hand will hit both: **these strings kern** (`c`+`c` in `Accounting` adjusts by
−17 design units) and **`t`+`i` ligates** to gid 2210 under the `liga` feature §6.5 switches on, so
`A6`'s `tiny` shapes to three glyphs and `A3`'s sixteen characters to fifteen. Both belong to §6.5 and
its OPEN-3, not to §8: if that feature set ever moves, this golden's widths move with it and every
geometric assertion in the suite still holds, because each is written against `RunAdvancesPt` rather
than against a number.

`A7` is the one cell whose widths are fully derivable from the table above plus two `hmtx` readings,
because both its runs are a single character and nothing can kern or ligate across a run boundary:
`x` is gid 138 at 887 units and `2` is gid 401 at 1038.

**The geometry: FS-06 §8 restated, at the sizes the workbook asks for.** With
`pos = |UnderlinePos| × sizePt` and `t = max(UnderlineThickness × sizePt, 0.5pt)`:

| kind | rect(s), y-down | span |
|---|---|---|
| `single` | `y = yB + pos`, height `t` | `wRun` |
| `double` | `y₁ = yB + pos`; `y₂ = y₁ + 2t`; each height `t` | `wRun` |
| `singleAccounting` | `y = yB + pos + t` (provisional, OPEN-5) | full cell content width |
| `doubleAccounting` | the accounting `y`, and a second line at `+ 2t` | full cell content width |
| strikethrough | `y = yB − StrikePos × sizePt`, height `StrikeThickness × sizePt` | `wRun` |

At the three sizes the workbook reaches:

| `sizePt` | `pos` | `UnderlineThickness × sizePt` | `t` | `StrikePos × sizePt` | strike height |
|---|---|---|---|---|---|
| 11 | 0.55322265625 | 1.0419921875 | 1.0419921875 | 2.75 | 0.7197265625 |
| 5 (`A6`) | 0.25146484375 | 0.4736328125 | **0.5 — floored** | 1.25 | 0.3271484375 |
| 7.3333… (`A7`, = `2/3 × 11`) | 0.36881510416… | 0.69466145833… | 0.69466145833… | 1.83333… | 0.47981770833… |

**The floor is a floor, not a constant.** Carlito's underline is 0.0947265625 em, so
`0.0947265625 × sizePt < 0.5` exactly when `sizePt < 0.5 × 2048 / 194` = 5.278… pt. `A6`'s 5 pt is
inside that and every other cell is outside it, which is what makes the floor case a claim about the
floor rather than about every rule in the fixture. **And it applies to the underline alone**: FS-06 §8
states the strikethrough's height as `StrikeThickness × sizePt` with no minimum beside it, so `A6`'s
strike stays at 0.3271484375 pt under a floored 0.5 pt underline. That asymmetry is the FS's, and the
tempting "fix" — one floor for both — would be a rule about Excel's rendering that FS-06 does not
state.

**`A7` is FS-06 §7's last bullet, which is the one clause of §7 that is §8's to implement.** "Underline
and strike geometry for such runs uses the reduced size's metrics at the shifted baseline" — so the
`sizePt` in every formula above is §7's effective size `2/3 × 11` and the `yB` is §7's shifted
baseline `−0.33 × 11` = −3.63, both of which come from `ShapedLine.RunPlacements`:

| rule | `y` | height |
|---|---|---|
| underline | `−3.63 + 0.36881510416…` = −3.26118489583… | 0.69466145833… |
| strike | `−3.63 − 1.83333…` = −5.46333333333… | 0.47981770833… |

Both rules start at the *raised* run's origin, `4.76416015625` — the `x` before it, not the segment's
0 — and span the raised run's own reduced-width advance of `3.716796875`.

## Every constant is falsifiable, which is the point of choosing these eight cells

Six plausible implementations produce six different goldens:

| what it would do | what would show |
|---|---|
| paint the rules before the text, or append them all at the end of the segment | `A7`'s two rects sitting at a different index than after the raised run's `text` op |
| span the accounting kinds over `wRun` | `A3`'s rect about 75.7 pt wide at `x = 0` instead of 144 pt at `x = −1.5` |
| span the ordinary kinds over the content width | `A1`'s rect 144 pt wide instead of 25.7812 |
| put the second rule of a double at `+ t` rather than `+ 2t` | `A2`'s rules touching, with no gap between them |
| drop the 0.5 pt floor | `A6`'s underline 0.4736328125 pt high instead of 0.5 |
| give the strike the same floor | `A6`'s strike 0.5 pt high instead of 0.3271484375 |
| measure `A7`'s rules at the size the run asked for, or off the segment's baseline | 1.042 instead of 0.6947, or `+0.3688` instead of `−3.2612` |
| trim the trailing space out of the span | `A8`'s rect 17.6118 pt wide instead of 20.0986 |

`UnderlineFixtureTests` asserts against each of those by name, so a stage that quietly took one of
them fails here rather than producing a golden that still looks plausible.

## Excel draws no rule for a run-level accounting underline

**Observed, not inferred**, on desktop Excel 16.0.20326 while confirming this fixture shows what it
claims. `<u val="singleAccounting"/>` inside a **rich-text run's `rPr`** is read back by the object
model — `Range.Characters(1, 16).Font.Underline` returns `xlUnderlineStyleSingleAccounting` — and is
**drawn as nothing at all**, at any row height, with gridlines off so a rule near the cell's bottom
edge could not be mistaken for one. The same token on the **cell font** draws a full-cell-width rule
below the text, and so does `double`/`single` in either place. Excel's own writer agrees that the cell
is the unit: setting `Characters(1, 4).Font.Underline` to an accounting kind through the object model
makes Excel save the accounting `u` on the cell's `font` record and strip it from the run's `rPr`.

That is why this fixture states the two accounting kinds on the cell font. Stated per run, `A3` and
`A4` would hand OPEN-5's rig a workbook where the two cells the rig exists to measure show nothing.

**What it does *not* change is `TextDecorator`.** FS-06 §8 draws what it is asked to draw and says
nothing about who may ask; whether a run-level accounting request survives resolution is FS-01 §6.4's
question, and filtering one out here would be inventing a rule the FS does not state (CONTRIBUTING.md's
first hard rule). Filed as a follow-up against the two fronts rather than acted on in this change.

## Two cases this fixture does not carry

Both are **FS-06 OPEN-15**, filed with this change, and both are the same unanswered question: what is
§8's *unit*?

1. **One styled run split across two faces.** FS-06 §6.4 re-resolves an uncovered cluster range, so
   one underlined run can become two `text` ops with two different `post` tables behind them. §8 says
   the rules go "after the corresponding `TextRun`" — which reads per shaped run — while
   `ShapedLine.RunAdvancesPt`, the FS's own `wRun`, is per styled run. The engine draws one rule over
   the styled run's whole advance, measured from the face that drew its first glyph. A fixture for it
   would need a font-fallback hop inside an underlined run, which is `TXT/cjk-detect`'s machinery
   rather than this fixture's subject.
2. **Two accounting runs in one cell.** §8's table is per run and the span is the cell's, so a cell
   whose two rich-text runs both ask for `singleAccounting` gets two identical full-span rules — which
   rasterise as one line when the runs share a colour, and as the later run's colour when they do not.

Neither is a defect this change introduces; both are readings §8 does not choose between, and the row
records the one implemented so a later change knows what it is changing.

## Assertions

`tests/Rendlio.Text.Tests/UnderlineFixtureTests.cs`:

| case | what it pins |
|---|---|
| the cells decorate to their golden | the canonical bytes of the eight segments, against the committed file |
| every rule is §8's table over the font's own four fields | per cell: each rect recomputed from `CarlitoTables`' design units and `DecorationGeometry`'s named constants — so the golden and the font's binary have to agree, not the golden and the decorator |
| every rule is painted after the run it decorates | per cell: the ops are the run's `text` ops then the run's rects, run by run — which also excludes appending every rect at the end of the segment |
| the double underline leaves a gap of exactly one thickness | `y₂ − (y₁ + t) == t` |
| the floor engages at the small size and the strike has none | 0.5 against 0.4736328125, and 0.3271484375 unfloored beside it, as literals |
| the accounting kinds span the supplied width and the others span the run | both directions, against `RunAdvancesPt` and against the supplied span |
| the superscript's rules are at the reduced size off the shifted baseline | §7's pair consumed, and the three wrong readings excluded by name |
| the trailing space is inside the span | measured against the same text shaped without it, and against the space glyph's own advance |
| the committed workbook states the decorations the assertions draw | `sheet1.xml` and `styles.xml` walked as markup, in both of the workbook's two shapes: for the seven single-style cells the `font` record their `xf` names, for `A7` each run's `rPr` — `u`, `strike`, `sz` and the family — plus both sizes present, all four kinds present, `xml:space="preserve"` on exactly the one text that needs it, and no accounting kind on any run |
| resolution reported no deviation, and both features are `rendered` | `Source = Bundled`, reason null, no warnings, no `fonts.substitutions[]`, no `fonts.missing[]`, and `features[]` exactly the five, with `F-TXT-underline`'s count 7 cells and `F-TXT-strike`'s 3 |
| determinism | two independent runs serialize to the same bytes (FS-00 §3 R4) |
| the golden is canonical and valid | re-serializing it reproduces it, and FS-08 §7 validation is clean |
| committed form | LF endings, no BOM, one trailing LF |
| the rig's three documents state the constants the code applies | FS-06 §8, the OPEN-5 probe sheet and this README each quote `y = yB + pos + t`, the `full cell content width` span, the `+ 2t` second rule and the `0.5pt` floor |

`tests/Rendlio.Text.Tests/DecorationTests.cs` carries the rest of FS-06 §8 against the decorator
directly — the table over synthetic metrics at sizes no bundled face reaches, the boundary's refusals,
a run that shaped to nothing, a rule that would paint nothing, the per-cell report cadence over
several segments, and the culture case.

## Provenance of the workbook

Generated by `tests/Rendlio.Text.Tests/TextFixtures.cs` over the raw ZIP writer in
`tests/Rendlio.Harness/ZipBuilder.cs`, and held to the committed bytes by
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces`. The eight cells are
declared once, in `TextFixtures.UnderlineCells`, and the workbook, the runs the assertions shape and
the decorations they expect are all built from that one declaration — so the bytes and the golden
cannot come to describe different cells. To rebuild both:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~UnderlineFixtureTests
```

then review the diff, re-probe `spec/excel-verdicts.json` and commit.

No `fonts/` directory: this fixture is about what the **bundled** Carlito's own `post` and `OS/2`
fields do to a rule's position, so supplying a face beside it would be supplying the thing under test.

## Excel

The same ordinary hand-authored package shape as its `TXT/` siblings — content types, package and
workbook relationships, one worksheet, a style table, and a schema-complete theme part (`a:ea`/`a:cs`
beside `a:latin`, and every `a:fmtScheme` style list at `CT_StyleMatrix`'s minimum of three entries) —
differing only in what its eight `font` records and its one rich-text cell state. `CT_Font` and
`CT_RPrElt` are both unbounded choices, so the child order is Excel's own habit rather than a schema
requirement: `strike`, then `u`, then (on a run) `vertAlign`, then `sz`, `color`, the family element
and `family`. That order is what a desktop-Excel-written package puts there, checked against one on
build 16.0.20326. Nothing in it is meant to be refused; its row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) is what says what desktop Excel does with
these exact bytes.

A decorated record states its token even for `single`, where `<u/>` with no `@val` would say the same
thing (FS-01 §5). All four kinds spelled the same way is what keeps this fixture about §8: one row of
four spelling its kind differently from the other three would make the workbook-markup assertion read
differently for that row for no geometric reason, and the `<u/>` reading is FS-01's fixture to pin.

`A8` is the only text that carries `xml:space="preserve"`, and it needs it: without the attribute a
conforming reader may strip the trailing space, which is the very character OPEN-6's case is about.
The other seven do not carry it, deliberately — adding it everywhere would have moved every other
`TXT/` fixture's `sha256`, each of which is pinned against a desktop-Excel probe.

**A human has opened it.** Rendered from desktop Excel 16.0.20326 at column width 34 and 44 pt rows,
gridlines off, and read: `A1` one rule hugging its text, `A2` two, `A3` one rule spanning the whole
cell well below the text, `A4` two of those, `A5` a line through the middle, `A6` a very small
underlined and struck word, `A7` a rule under the raised `2` and **not** under the `x` before it, and
`A8` a rule running on past the `l`. Carlito is not installed on that machine, so those are a
substituted face's rules and no position was measured from them — that is OPEN-5's rig's job, at 400%
zoom with Carlito installed. What the render establishes is that the workbook exercises what this
README says it exercises, which is the one thing a golden cannot say about itself.
