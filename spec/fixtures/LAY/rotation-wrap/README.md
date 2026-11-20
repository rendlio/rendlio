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

**§8.6 step 5's flattening, and `W3017` with it.** `Rendlio.Layout` consumes no glyph outlines, so an
angled run is drawn upright and records `F-LAY-rotation` `unsupported`; `LAY/rotation-45`'s README
sets out why the outline belongs to the FS-06 front. `A1` is therefore clipped like an upright cell
because it *is* drawn upright — which is why question 2 above is a question for the rig and not a
claim this fixture makes about Excel.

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
2. `F-LAY-rotation` carries exactly one `unsupported` row, count 1, and its one location is **`A1`**.
3. Neither raises a `W3xxx`: FS-03's table has no row for an un-rotated cell, a faithfully wrapped
   cell owes none, and this release invents neither.
4. `A1` draws **one** op, wider than `wIn`; `B1` draws **three**, each inside `wIn`, and they
   concatenate back to `A1`'s single line — one text, told apart by the rotation and nothing else.
5. Exactly one §8.10 cell clip is emitted, it is `A1`'s (its span opens on that cell's text origin
   and closes before `B1`'s column), and it is the cell's own inner width and full height, so
   nothing reaches the row above or below. `B1` carries no clip: the fill left it nothing to cut.

## Expectation at this milestone

`expected.ir.json` is the canonical IR (FS-08 §6) of the workbook as laid out today: one page holding
§12's layer 1, its body clip frame, and layer 6 — four `text` ops, of which `A1`'s single one is
inside a cell clip and `B1`'s three are not. Layers 2 (§7's gridlines) and 5 (§9's borders) are
implemented; this workbook declares neither printed gridlines nor a border, so they contribute
nothing here. Layers 3, 4 and 7 — cell fills, FS-04's CF geometry and drawings — are still their own
children's, and each will regenerate this golden when it lands.

**It will be regenerated once more on this front.** When §8.6 step 5 lands, `A1`'s `text` op becomes
`fillPath` ops and a `W3017` appears in the report — and `B1`'s three stay three, which is the whole
claim of this fixture and the one thing that change must leave alone.

The other half of that sentence has already been spent: §8.5 step 2 landed while this child was in
review, `B1`'s one op became three, and this golden was regenerated for it. That is the event the
fixture was written in anticipation of, and it is what turned the *ink* half of the claim from a
statement about an absence into a measurement — the report half discriminated all along.
