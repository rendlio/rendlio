# LAY/rotation-wrap

**Exercises:** FS-03 **§8.6 step 1**'s exclusion — "soft wrap is **not** applied to rotated text" —
against an unrotated control that states the same text and the same `wrapText`. This is the probe
fixture for **FS-03 OPEN-11**.

**Registered under:** `F-LAY-rotation` (FS-03 — "text rotation 1–180").

## Intent

One A4 portrait sheet, two twenty-character columns (108.75 pt, `wIn` = 105.75 pt) and one 60 pt row
with `customHeight="1"` — OPEN-11's own discovery task asks for a **fixed** row height, and a row
that could grow would also make this workbook change shape underneath §8.6 when §3.2's auto-height
child lands.

| cell | states | text | what it pins |
|---|---|---|---|
| `A1` | `vertical="top"`, `wrapText="1"`, `textRotation="45"` | one long line | **OPEN-11's probe.** The soft fill is suppressed, so no soft break was owed and the cell earns no `F-LAY-wrap` entry *at all* — only `F-LAY-rotation` `unsupported`. Drawn whole, one op wider than `wIn` |
| `B1` | `vertical="top"`, `wrapText="1"` | the same text | the control: same wrap, same line, no rotation — so §8.5 step 2's fill **divides** it into three ops that each fit `wIn`, and it earns `F-LAY-wrap` `rendered` |

The two cells differ in the rotation and in nothing else, which is what makes the difference between
their report entries — and between one op and three — attributable to it.

**The page only began to show this when §8.5 step 2 landed.** Before it the fill did not exist and
*both* cells were drawn whole: the report still told them apart — `B1` earned `F-LAY-wrap`
`unsupported` and `A1` earned nothing — but no observation of the drawn page could, because an
engine that wraps nothing draws a suppressed cell and an unsuppressed one identically. The control
now genuinely wraps, so the suppression is measured against a live feature rather than against an
absence, and it is visible in the ink as well as in the report.

§8.10 wraps only what overflows it, so the clipping half of OPEN-11 is now also readable from both
sides: `A1` overflows and carries the clip, and `B1` — divided into lines that fit — no longer needs
one. That is this release's answer, not a claim about Excel.

## Open decision

**FS-03 OPEN-11** — "Rotated text interactions: soft wrap suppressed? overhang/clipping at cell
bounds?". Discovery task, verbatim: *"Fixture LAY/rotation-wrap: rotation 45 with wrapText=1, long
text, fixed row height"*. `A1` is that cell.

**The rig task, for whoever runs it.** Open these bytes in desktop Excel, print the sheet to PDF, and
look at `A1`:

1. **Is the soft wrap suppressed?** §8.6 step 1's provisional answer is that it is: rotated text is
   laid out as unrotated lines, hard LF only. This release draws `A1` as one undivided line and `B1`
   as three, so the two cells on the printed page are directly comparable with Excel's own: if Excel
   breaks `A1` into several rotated lines the way it breaks `B1` into several upright ones, the
   provisional is wrong and §8.6 step 1 changes — and with it §8.5's trigger, because the
   suppression is implemented as §8.6 winning over §8.5 for the cells both describe.
2. **Where does the ink stop?** §8.6 step 4 says rotated text is "clipped to its cell rect (no spill,
   no overhang)". `A1`'s neighbour `B1` is occupied, so ink over `B1` would be a spill this release
   does not draw. A fixed 60 pt row is what makes the vertical half of the question observable: a
   45°-rotated long line is far taller than 60 pt, so *something* has to be cut.
3. **Does the row height matter?** The row is `customHeight="1"`, so §3.2 may not grow it (§3.1). If
   Excel's own printed output ignores that for rotated text, §3.2's precedence has a case FS-03 does
   not state.

**Only the discovery PR amends FS-03's OPEN-11 row.** This fixture is the probe and the documented
fallback; nothing here encodes a measured answer, and
`Rotation_suppresses_the_soft_fill_and_the_unrotated_control_is_divided_by_it` pins what the engine
does meanwhile so that the rig's finding lands as a diff rather than as a rediscovery.

## What this fixture does *not* exercise, and why

**A face with no outlines, and the decoration arm of OPEN-45.** Both are `LAY/rotation-45`'s README
to explain and neither is reachable from any committed workbook; this one states Calibri 11 and
underlines nothing.

**§8.5 step 2's own rules on the control.** `B1` runs the greedy fill, but nothing here pins *how* it
breaks: the UAX-14 opportunities, the unbreakable-token overflow and the indent-narrowed width are
`LAY/wrap-greedy`'s, and `LAY/wrap-hard-lf` owns step 1's hard breaks. `B1` is here as the thing `A1`
is compared against — the assertions ask only that it was divided and that `A1` was not.

**The bounding-box arithmetic.** `LAY/rotation-45` is where §8.6 steps 2–4 are pinned, across the
90/91 boundary. This fixture states one angle and asks one question about it.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `RotationFixtures.Workbook` in
`tests/Rendlio.Layout.Tests/RotationFixtures.cs` from the `Rendlio.Model` records the fixture is
declared as. Six parts (one worksheet), no theme part (`spec/fixtures/README.md` §3), Normal font
Calibri 11, packed **stored** (§4); the committed bytes are compared against the generator on every
run. Regenerate with

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --no-build -f net10.0 --filter FullyQualifiedName~RotationFixtureRegeneration
```

**`-f net10.0` is not optional** — the project multi-targets and two test hosts would otherwise write
this `input.xlsx` concurrently with two runtimes' deflate tables. Re-probe
`spec/excel-verdicts.json` afterwards.

## Excel verdict

**Desktop Excel opens it** — build 16.0.20326, recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) and obtained by handing the committed
bytes to `tools/fixture-verdicts -- probe`. `textRotation` and `wrapText` are ordinary
`CT_CellAlignment` attributes and Excel writes both together whenever a person rotates a wrapped
cell; nothing in the package is out of contract.

## Assertions

`tests/Rendlio.Layout.Tests/RotationFixtureTests.cs`:

1. `F-LAY-wrap` carries exactly one row, `rendered`, count 1, and its one location is **`B1`** — so
   the rotated cell was taken out of §8.5 and the unrotated one was not.
2. `F-LAY-rotation` carries exactly one `rendered` row, count 1, and its one location is **`A1`** —
   §8.6 step 5 drew the turn the rest of the section measured.
3. **`W3017` once, count 1**, and it is the only `W3xxx` the workbook raises. One is the smallest
   count the row can carry, and it is the arm that separates "count the runs" from "count the cells"
   nowhere but on `LAY/rotation-45`. A faithfully wrapped cell owes no code, so `B1` adds none.
4. `A1` draws **one** `fillPath` — its line is undivided, and the block behind it is wider than
   `wIn`, read off the same cell under this workbook's unrotated `xf`; `B1` draws **three** `text`
   ops, each inside `wIn`, and they concatenate back to `A1`'s single line. One text, told apart by
   the rotation and nothing else.
5. Exactly one §8.10 cell clip is emitted and it is `A1`'s: it is the cell's own inner width and full
   height, and it closes before the leftmost of `B1`'s three lines, so nothing reaches the row above
   or below or the column beside. `B1` carries no clip: the fill left it nothing to cut. **What that
   clip now cuts is the turned box** — 185 pt square (`w′ = h′` at 45°) inside a 60 pt row
   `customHeight="1"` forbids growing — where before step 5 it cut an upright line merely wider than
   its column. **The clip leaves none of the cell's ink** — not almost none: the clip rect and the
   turned run are disjoint. The picture to discard is a run that starts inside the cell and exits.
   Step 3 anchors the box at the inner box's top-left (every row here states `vertical="top"`), a
   +45° run occupies that box's anti-diagonal from the **bottom**-left corner to the top-right one,
   and the bottom-left corner is some 125 pt *below* a 60 pt row — so the run begins outside the cell
   and **passes** it rather than travelling away from it, never entering: it runs parallel to the
   cell's anti-diagonal frontier, opening 123 pt clear of the row, closing on the cell
   over roughly its first two thirds, nearest the clip rect's far corner at about 12 pt, and
   drawing away only after that — `The_turned_run_passes_this_cell_rather_than_receding_from_it`
   reads the `x − y` axis and pins that nearest approach strictly between the run's two ends.
   `RotationFixtureTests.What_survives_this_cells_clip_is_measured_and_it_is_none_of_it` pins the
   disjointness by separating the two along `x + y`: a +45° turn leaves that quantity constant
   *along* the run and growing *across* it — and over this golden's own path it spans 13.5 pt
   where `x − y` spans 351 pt, and the test asserts that ratio rather than assuming it, so one
   line of that family holds the whole block on its far side. The path clears the clip's far
   corner by 15.0 in `x + y`, of which the assertion insists on 10 — a separation in that
   coordinate and not a distance: the nearest ink sits 12.4 pt from the corner, 10.6 pt off the
   separating line. Exact rather than sampled, because a half-plane is convex and
   a Bézier lies inside the hull of its control points. That is §8.6 step 4 read as written and
   not a defect of the pass — `h′` is what §3.2 would grow the row by, and this workbook forbids
   growing it on purpose — but it is also the sharpest thing this fixture has to say to **OPEN-11**,
   because what the engine prints for `A1` today is an empty cell.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: one page
holding §12's layer 1, its body clip frame, and layer 6 — **one `fillPath` inside a cell clip, and
three `text` ops outside it**. The path is `A1`'s single turned run; the three ops are `B1`'s three
lines, which need no clip. Layers 2 (§7's gridlines) and 5 (§9's borders) are implemented; this
workbook declares neither printed gridlines nor a border, so they contribute nothing here. Layer 3
(§12's cell fills) is implemented as well, and this workbook declares no filled cell, so it
contributes nothing here. Layer 4 — FS-04's CF geometry — is still its own child's, and it will
regenerate this golden when it lands. Layer 7 — §14's drawing frames — is wired, and draws nothing
here: no painter is composed at this milestone, and this workbook anchors no frame.

**Both halves of this fixture's anticipated regeneration have now been spent.** §8.5 step 2 landed
while this child was in review and `B1`'s one op became three; §8.6 step 5 landed after it and
`A1`'s one op became a path. Each was the event the fixture was written for, and each turned an
*ink* claim from a statement about an absence into a measurement — the report half discriminated all
along. **`B1`'s three stayed three across both**, which is the whole claim of this fixture and the
one thing either change had to leave alone.

**One `fillPath` is 307 kB of golden**, more than `LAY/rotation-45`'s six: this cell's run is a whole
long line at 11 pt rather than a single word. That is FS-03 **OPEN-12**'s size half at its own
extreme, and `LAY/rotation-45`'s README says what a golden of coordinates costs a reader.
