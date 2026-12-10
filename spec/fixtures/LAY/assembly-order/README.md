# LAY/assembly-order

**Exercises:** FS-03 **§12** — the normative per-page IR emission order, layers 1–9, which this
module owns and FS-08 §5 mirrors. Not one layer's geometry: every layer here has its own fixture for
that. What this one pins is the *sequence* — that layer 3 follows layer 2, that layer 5 follows
layer 3, that layer 6 follows layer 5, that layers 2–7 sit inside one
`save`/`clipRect(printable body)`/`restore` frame, and that layers 8 and 9 emit outside it.

**Registered under:** the layer-owning ids whose ink the golden pins *in its §12 position* —
`F-LAY-gridlines` (layer 2), `F-LAY-merge` (layer 3's merged-union fill), `F-LAY-borders` (layer 5),
`F-LAY-rotation` (layer 6's `fillPath`) and `F-LAY-hf` (layer 8). §12 itself has **no registry id**:
page assembly is the composition of the layers rather than a feature a workbook can declare, so the
fixture attaches as evidence to the ids it composes and adds none.

## Intent

**One sheet, one page, and every M1 layer of §12 non-empty at once.** A fixture that pinned the
order over a page missing a layer would pin nothing about where that layer goes, so the workbook is
authored backwards from §12's numbered list: whatever it takes to make each line produce at least
one op, and nothing more. One page, because every page after the first is another copy of the same
order and the golden is meant to be read by a human against nine numbered lines.

A4 portrait (`paperSize="9"`), Normal margins (0.7 / 0.7 / 0.75 / 0.75 in, header and footer 0.3),
`printOptions gridLines="1"`, Calibri 11 as the Normal font. The body clip that follows from those
margins is `(50.4, 54)` sized `494.4756 × 733.8898`.

| §12 layer | what the workbook declares for it | what the golden holds |
|---|---|---|
| 1 — page background | nothing; it is unconditional | one `fillRect`, `#ffffffff`, `0 0 595.2756 841.8898` |
| 2 — printed gridlines | `printOptions gridLines="1"` | 34 `line` ops in `#000000ff` — §7's colour as **measured** on the rig (FS-03 OPEN-5, 2026-11-28), not the provisional grey this row named until then |
| 3 — cell fills | three kinds of effective fill (below) | 7 `fillRect` ops in `#fff2ccff` |
| 4 — CF geometry | nothing — no `conditionalFormatting` element | empty |
| 5 — borders | four `thin` sides on the merged anchor | 4 `line` ops in `#1f1f1fff` |
| 6 — cell content | seven drawn cells, one of them angled | 4 loose `text` ops + 3 §8.10 wrappers |
| 7 — drawings | nothing — no `drawing` part | empty |
| 8 — header & footer | `&LAssembly&Corder` / `&Cpage &P` | 3 `text` ops, outside the clip |

68 ops on the page: `fillRect` 8, `line` 38, `text` 9, `fillPath` 1, and 4 each of `save`,
`clipRect` and `restore` — one body frame plus three per-cell wrappers.

### Three kinds of effective fill, because layer 3's resolution is FS-01 §6.2's ladder

Layer 3 asks the *effective* fill of every cell of the slice, which is the full style ladder and not
the cell's own `@s`. The three rungs are declared separately so that a pass that read only one of
them fails visibly:

| where the fill is declared | cell | what it proves |
|---|---|---|
| the cell's own `@s` | `B1` | the ordinary rung — and `B1` states **no value**, so it is layer 3 with no layer 6 |
| the merged anchor's `@s` | `A2`, range `A2:B2` | §8.9's "the anchor's effective fill paints the whole union rect" — **one** rect `112.5` wide, not one per member |
| `cols/col/@style` | column **D** | the rung a stated-cell walk cannot see: column D declares a fill and **no `c` element anywhere**, so every drawn row of it is filled |

Column D is the one that matters most, and **row 4 is why**. Selecting a whole column in Excel and
giving it a fill writes no cell at all, so a layer that walked the stated cells the way §8's content
pass does would paint `B1` and the union and miss column D entirely. Row 4 states no cell of any
kind and is still filled — `(219.15, 114)` sized `56.25 × 15`, the `@defaultRowHeight` — which is
the same claim made where no markup at all is present to make it.

The seven rects, in the golden's own order, are row-major over the slice: row 1's `B1` then column
D, row 2's union then column D, then column D alone on rows 3, 4 and 5. A merged range takes the
place of its first drawn member, which is why the union precedes row 2's column-D rect rather than
following it.

### §7's rule (b) and layer 3 name the same cells

Every fill the sheet paints suppresses the gridlines on its own edges — "either adjacent cell has an
effective fill". Both layers ask one type, `SheetFills`, which is pure over (sheet, styles) — each
builds its own instance and two of them cannot disagree — so the ink and the suppression cannot part
company over *which* cells have a fill; what the fixture adds is that they agree about *where*. Column D contributes **zero** gridlines at either of its edges and zero along
any row of it, and the 34 that survive are exactly the edges no filled cell touches. A fill drawn at
the wrong offset would sit over gridlines that are still there and leave a gap somewhere else, which
is what `No_gridline_is_drawn_on_an_edge_layer_3_filled` measures.

### §8.10's wrapper is owed by three cells, and one of them is a `fillPath`

§8.10 wraps "the cell's text runs *and* the `fillPath` ops of rotated text", and only where the
content does not provably fit. Both halves are in the page:

- **`E1` "edge"** — in the 24.75 pt column E, wrapped.
- **`A3` "far too wide for its own column"** — `B3` holds a value, so §8.8 admits nothing and the
  allowed rect is `A3`'s own inner box, wrapped.
- **`E5` "turned"** — `textRotation="45"`, whose rotated bounding box is wider than column E, so the
  wrapper is owed around a `fillPath` of 166 path segments rather than around a `text` op.

Four cells fit and are drawn loose — `A1`, the merged anchor `A2` (centred across the union, not in
its own cell), `B3` and `A5`. A layer 6 that wrapped every cell would draw the same ink and fail
here, which is §8.10's other half ("cells whose content provably fits skip the clip").

### Every content row fixes its own height, deliberately

Rows 1, 2, 3 and 5 all state **`customHeight="1"` with an explicit `@ht`** (20, 20, 20 and 60 pt).
This is the fixture's own guard against a re-baseline it has no stake in. §3.2's auto row height
applies only "when `customHeight` is false" and §3.1 makes a stated `@ht` "user-fixed: use it
exactly, never auto-grow or shrink" — so no height in this golden is one §3.2 measured, and §3.2
step 4's padding being provisional under FS-03 **OPEN-3** cannot move this page's every `y`, every
baseline and its op count on the day that row closes. That would be a re-baseline of the flagship
order-pinning golden for a reason that is not a page-assembly change at all.

Each height is at or above what its row lays out, so fixing it clips nothing layer 6 is here to pin
— the 60 pt on row 5 is above §8.6's `h′` for the angled cell, which
`Layer_6_wraps_the_overflowing_cells_and_only_those` measures rather than assumes. §3.2's own
behaviour is pinned by `LAY/row-auto-metrics`, not by this fixture. Row 4 states no row element at
all and takes §3.1's default 15 pt; a row with no cell has nothing for §3.2 to measure either.

### What is deliberately absent

- **No `conditionalFormatting` and no `drawing` part**, so layers 4 and 7 are empty. That is a page
  with nothing of those layers to draw, not a layer that has not been implemented: FS-04's geometry
  is its own child's, and layer 7 draws FS-19's autoshapes, connectors and groups since RE-1162
  phase 4a — it would draw one here if this workbook anchored one. Their *slots* — that an op
  landing in either would land between layers 3 and 5, and between 6 and the `restore` — are pinned by
  `LayoutEngineTests.The_body_layers_emit_in_section_12s_order_…` over lists nothing has to declare,
  because a workbook cannot state them.
- **One font record, with no `u` and no `strike`.** FS-06 §8's decoration rules are implemented
  (they emit as `fillRect`s after the runs they cross), so layer 6 carries none here because the
  workbook declares none — and `LAY/rotation-stacked` is the fixture that owns that rule. Adding an
  underline would put FS-06 §8's geometry in a fixture about an op sequence.
- **No second sheet, no `printArea`, no repeated titles, no manual break.** Each would add pages
  without adding a layer, and §6's pagination has four fixtures of its own.
- **No theme part and no `sharedStrings`**, for the reason `spec/fixtures/README.md` §3 gives.

## Provenance

Generated OPC package, written by `tests/Rendlio.Layout.Tests/AssemblyOrderFixtures.cs` over
`tests/Rendlio.Harness/ZipBuilder.cs`. Six parts — `[Content_Types].xml`, `_rels/.rels`,
`xl/workbook.xml`, `xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml` and `xl/styles.xml`.
About 5 KB, well under CONTRIBUTING.md's 200 KB limit.

The fixture is declared **twice over** — as `Rendlio.Model` records and as the markup written from
them — which is the arrangement every LAY generator uses. `AssemblyOrderFixtureRegeneration` holds
the two together: every `cellXfs` index and every `fills` slot the generator names is resolved
through the real FS-01 style read and compared to the record declared beside the markup, so the
generator cannot state `patternType="none"` in the XML, declare a solid in the record, and pass the
assertions by asserting the wrong colour consistently. The worksheet states its children in
`CT_Worksheet`'s own sequence and each `border` states its sides in `CT_Border`'s, both of which
Excel refuses out of order.

Zip entries are written in a fixed order with every entry timestamped 1980-01-01, and the container
is **stored, not deflated**, through `ZipBuilder.BuildStored` — `spec/fixtures/README.md`
§"A generated fixture is packed **stored**, never deflated" carries the invariant and the reason. So
repacking yields identical bytes on any machine and under either target framework.

Rebuild the bytes and the golden together:

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 \
  --filter FullyQualifiedName~AssemblyOrderFixtureRegeneration
```

then review the diff against §12's nine numbered lines, re-probe `spec/excel-verdicts.json` for the
workbook, and commit. `-f net10.0` is not optional — without it two test hosts write one
`input.xlsx` concurrently. Changing the bytes without refreshing the ledger fails the verdict gate
with `XLV032`.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. Everything the package declares is ordinary
`CT_Worksheet` and `CT_Xf` content that Excel itself writes whenever a person fills a column, merges
two cells, boxes them, angles a label or sets a header: `printOptions gridLines="1"`, a `cols`
element whose fourth span carries `@style` and no cell of its own, four rows stating
`customHeight="1"` with an explicit `@ht`, one `mergeCell`, a solid `patternFill`, a four-sided
`thin` border, `textRotation="45"` inside `CT_CellAlignment`'s own 0–180 domain, and an
`oddHeader`/`oddFooter` pair. The theme part and `sharedStrings` are both optional. Nothing in it is
meant to be refused.

## Assertions

`tests/Rendlio.Layout.Tests/AssemblyOrderFixtureTests.cs`. **The golden pins the bytes; these pin
what they mean** — a golden regenerated after a layer moved would be just as green, because it says
nothing about which op belongs to which layer.

1. **One page of one sheet**, A4 portrait, and the page map FS-09 publishes.
2. **The frame**: `Ops[0]` is a white `fillRect` covering the page — read against the page's own
   size, so the claim is coverage rather than a transcription of A4 — then `save` and
   `clipRect(printable body)`, with the matching `restore` and everything after it being layer 8.
3. **The body layers run in §12's order.** Each layer is found by its own *evidence* — a gridline is
   a `line` in §7's colour, a border a `line` in the workbook's own border colour, a fill a
   `fillRect` in the workbook's fill colour, layer 6 the text and the outlines — and the claim is
   about runs: every op of one layer precedes every op of the next. So an op added to any layer
   moves no assertion and a *reordering* fails. An op of a kind no layer accounts for throws rather
   than being counted as one.
4. **Layer 3's seven rects**, each at the rect arithmetic spelled out above, compared as a list so
   both the geometry and the row-major order are pinned at once — including the union being one rect
   two columns wide.
5. **No gridline runs along an edge layer 3 filled** (§7's rule (b), in geometry).
6. **§8.10's wrapper is owed by three cells and by no other**, the third of them around a
   `fillPath`, whose flattened ink is measured to be wider than its clip (which is why the wrapper
   is owed) and inside it vertically (which is why the fixed row height clips nothing).
7. **Layer 8** is the header and the footer and nothing of layer 6: `Assembly`, `order`, `page 1` —
   `&P` expanded by §11.2.
8. **The report**: one `W3017` for the sheet's one angled run and **no other** `W3xxx`. The fixture
   is about the order, so any other layout warning would be a property of the workbook nobody
   authored deliberately.

Plus the three shared LAY theories in `LayGoldenTests`: that the fixture has a golden because FS-03's
Fixtures table does not mark its row *assertions*, that `expected.ir.json` is the canonical IR of
the committed workbook and is itself canonical and IR-1.0-valid, and §12's **double-emission byte
compare** — two runs, each with its own parse, font resolver and shaper, serializing to the same
bytes.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the committed workbook: one A4 portrait page of
68 ops, in §12's order, as tabulated above. Layer 4 is empty and will regenerate this golden when
its child lands — which is the point at which the *slot* assertion in `LayoutEngineTests` stops
being the only thing pinning where it goes. Layer 7 is empty for a reason no child changes: with
no `drawing` part there is nothing anchored for its painters to draw, so this golden's layer-7
slot stays pinned by that assertion alone.

Exit **1**, and two `info` warnings: the `W3017` above, and the one `W5002` every LAY fixture raises
because each declares Calibri, which is not bundled and which FS-06 §3's table maps to the bundled
Carlito. **Neither warning earns that 1 any more** — since 2026-11-27 (RE-1148) FS-09 §4 has a
floor at `warn` and an `info` entry does not reach the verdict. What earns it is one `approximated`
occurrence: **`F-LAY-spill`**, for this sheet's overflowing cells. The number did not move; what it
is attributable to did.

**And the substitution is no longer part of that attribution.** RE-1169's FS-06 §3.1 grades a
`metric-substitute` row `rendered` — Carlito states Calibri's advances, so every column width, line
break and page break on this page is the one Calibri would have produced and only the outlines are
not Calibri's — so `F-TXT-metric-subst` and `F-TXT-resolution` are no longer `approximated` beside
the `W5002`, and a conversion report filters them out entirely (FS-09 §3). The `W5002` is now the
whole of what the substitution contributes, and it contributes nothing to the verdict. Measured
through the CLI, Debug:

```
sheets convert spec/fixtures/LAY/assembly-order/input.xlsx
  exit=1  status=warnings
  warnings:  W9001/warn, W3017/info, W5002/info
  features:  F-LAY-spill approximated count=1
  fonts.substitutions[]: [Calibri -> Carlito, metric-substitute]
```

`F-LAY-spill` is what earns the 1. Reading that block against the two
paragraphs above is the point of printing it: two warnings, one occurrence, and only one of the
three reaches the verdict.

No occurrence is recorded for layer 3 itself. The layer paints what FS-01 §6.5 resolved, and which
`fills/fill` records are faithful and which are the M1 approximation is decided and recorded by the
reader that built them (`Rendlio.Ooxml.FillReader`, with `W2003`/`W2004` and the STY pattern and
gradient ids); FS-03's registry has no fill row of its own and its `W3xxx` table no fill code.
Inventing either would be an FS change rather than an implementation choice. This workbook's one
painting fill is a `solid`, which FS-01 §6.5 renders faithfully at every milestone, so the run
records no fill approximation of any kind.

The occurrences the run does record are the ones the composed layers own: `F-LAY-gridlines`,
`F-LAY-merge` (`A2:B2`), `F-LAY-borders`, `F-LAY-rotation` (`E5`) and `F-LAY-hf`, each `rendered`
once, together with what §2–§6 record for any laid-out sheet (`F-LAY-paper`, `F-LAY-margins`,
`F-LAY-mdw`, `F-LAY-scale`, `F-LAY-page-order`, `F-LAY-pagination`, `F-LAY-used-range`,
`F-LAY-col-default`, `F-LAY-col-width`, `F-LAY-row-height`) and what §8 records per drawn cell
(`F-LAY-halign` and `F-LAY-valign`, seven each).

One of those is worth naming because it is not a §12 property and would otherwise read as noise:
a single **`F-LAY-spill` `approximated`** at `E1`, carrying FS-03 **OPEN-46**'s detail. `E1`'s
rightward walk ran out of columns at the right edge of the rectangle §4.2 *derived* — column E is
the last column of the used range and the grid has columns past it — and `E1`'s text is still wider
than what the walk left it, so ink was lost to an edge whose significance §4.2 states no rule for.
That is a true property of any fixture whose overflowing cell sits in its last column, and it is
`LAY/used-range-trim`'s row to own rather than this one's; it is recorded here only because §8.8
decides it at the moment this cell is laid out. `A3`'s much wider overflow records **no** spill
occurrence at all: `B3` holds a value, so no neighbour was admitted and the walk never reached an
edge.
