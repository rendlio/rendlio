# LAY/hash-hinting-budget — a column Excel fitted to its dates, measured a second way

**Exercises:** FS-03 **§8.1**'s hinting budget and FS-03 **OPEN-57**, over FS-02 §17 rule 4.

**Registered under:** `F-NUM-hash-fill` (FS-02, **M1**). The id is FS-02's because the behaviour under
test is rule 4's — the cell that would hash and does not.

**Expectations are targeted assertions, not a golden** (FS-03 §Fixtures marks the row
*(assertions)*). The workbook's three line charts are drawn with their date axis as a category axis
— `F-CHT-date-axis` at `approximated`, W4017 — until FS-05 §5.2 lands, so a committed
`expected.ir.json` here would be re-baselined by that section rather than by this one.
`HashHintingBudgetFixtureTests` in `tests/Rendlio.Layout.Tests` holds the expectations.

## Provenance: these bytes are `CHT/date-axis`'s, copied

`spec/fixtures/LAY/hash-hinting-budget/input.xlsx` and `spec/fixtures/CHT/date-axis/input.xlsx` are
**byte-for-byte the same file** — both hash to
`6ac449f4cc0977ef5d2483e5ba48c8afb5e147febb42af2f272ce929ae40fa83`, and `spec/excel-verdicts.json`
carries a row for each pointing at that one hash. The original was **authored by desktop Excel**
through its own object model and saved by Excel, by `tools/oracle-probe/fs05-charts.ps1 -Verb m4`,
Excel 16.0.20326.20144, 2026-11-29 (RE-1163).

**Copied rather than re-authored, deliberately.** What FS-03 §8.1 needs from this workbook is the one
thing no generator in this repository can produce: a `cols/col` width **Excel itself chose** by
AutoFit, written with `@bestFit="1"`. Re-packing the package — through the harness's `ZipBuilder`,
through a trimmed-down copy, through anything but Excel — would replace that width with one this
project computed, and the fixture would then be measuring its own arithmetic against itself. Copying
the bytes also means no second Excel observation is claimed for them: the probe that settled the
`CHT/date-axis` row is a probe of exactly these bytes.

**Do not re-pack this file**, for the same reason `CHT/date-axis`'s README gives, and do not "fix"
the duplication by making one of the two a link: a fixture directory is the unit FS-03's Fixtures
table and `LayGoldenTests` enumerate.

## Intent

Three sheets — `gap-days`, `gap-days-auto`, `months` — each with a `Date` column Excel auto-fitted to
its six `yyyy\-mm\-dd` cells:

```xml
<cols><col min="1" max="1" width="10.07421875" bestFit="1" customWidth="1"/></cols>
```

The Normal cell style is **Aptos Narrow 11 regular**; the format is the workbook's own
`numFmtId="164"`, `yyyy\-mm\-dd`. Eighteen date cells in all (`A2:A7` on each sheet).

## Ground truth

**FS-03's own arithmetic at FS-03 §2.1's own calibrated MDW, and one observation of Excel: that Excel
sized this column to these dates.** The `@bestFit="1"` is the observation — it is what Excel writes
for a column it fitted to the cells — and the rest follows by arithmetic a reader can check by hand.

Column, by §2.1 step 2 (Aptos Narrow, 11 pt, regular → **MDW 7**) and §2.2:

```
256 × 10.07421875  = 2579
Truncate(128 / 7)  = 18
(2579 + 18) / 256  = 10.14453125
10.14453125 × 7    = 71.01…        → Truncate → 71 px
71 × 0.75          = 53.25 pt      → §8.1: wIn = 53.25 − 3 = 50.25 pt
```

Text, by §8.1's `W` — FS-02 §17 rule 2's sum over the display, in the resolved face (FS-06 §3 maps
Aptos Narrow onto **Carlito**, whose digit and hyphen advances are the same):

```
"2024-01-01"  = 8 digits × 5.575195 pt + 2 hyphens × 3.367676 pt = 51.336914 pt
```

Six places, because a reader checking that line by hand needs the advances the engine sums rather
than the ones the IR prints. Carlito's em is 2048 units, a digit is 1038 of them and a hyphen 627, so
FS-08 §6's canonical serializer rounds them to `5.5752` and `3.3677` — and a hand-sum of *that* pair
gives 51.3370, one ten-thousandth above the `51.3369` the W3022 message carries. The unrounded sum is
`9558 × 11 / 2048 = 51.336914`, which is what both the trigger and the message are computed from.
`HashHintingBudgetFixtureTests` pins all three figures against the drawn op.

So `W − wIn` = **1.0869 pt** = 1.45 px, and rule 4's trigger fires — on a column Excel fitted to this
very string. The two sides are not the same measurement: Excel fitted the column with GDI-hinted,
whole-pixel advances (7 px per digit — exactly the MDW §2.1's table records), and `W` is summed from
unhinted ones (7.434 px per digit). §8.1's budget is the **lesser** of `n × 0.75 pt` and one whole
advance of the display, so for this ten-advance display it is the hyphen: `3.367676 − 2 × EPS =
3.357676 pt` (`EPS` is 0.005), under the 7.5 pt the per-advance bound allows. 1.0869 is inside it — under a third of it —
so the date is drawn.

**The second bound is why that gap matters.** It landed with RE-1435 because the per-advance bound
scales with `n` while the divergence it models is per advance, so on a ten-glyph display it admitted
an overhang of more than one whole digit — and §8.10 cuts that off the *leading* side of a
right-aligned number. Eleven cells over seven `NUM` fixtures were drawing a different value from the
one FS-02 produced (`8:42:27 AM` as `:42:27 AM`, `2023-01-01` as `023-01-01`) at the **default**
column width of every sheet no one sized. This fixture is the other case, and the pair is what says
the bound discriminates rather than disables: a column Excel *fitted* to the string is over by about
a pixel and a half, not by a glyph.

**Not a substitution artefact.** The Aptos Narrow the rig box carries has the same `hmtx` advances for
digits and `-` as Carlito, and the same column with a **Calibri** Normal — also MDW 7 — goes over by
the same amount: it hashed before §8.1's budget and is rescued by it now.
`HashHintingBudgetFixtureTests` carries that control as a synthetic sheet rather than a second
workbook, because a hand-edited package would be bytes no Excel has opened.

## Key assertions

1. **No cell draws a `#`.** Zero text ops in the emitted IR whose `unicode` starts with `#` — the
   defect this fixture exists for produced eighteen.
2. **All eighteen dates are drawn**, as text ops carrying `2024-01-01` … `2024-01-12` on the two
   `gap-days` sheets and the six month ends on `months`.
3. **The report says so.** `F-NUM-hash-fill` carries exactly **18** `approximated` occurrences and
   no `rendered` ones, and the run carries **18** `W3022` warnings, one per cell, each naming the
   cell and both widths.
4. **The arithmetic above is the engine's**, not this README's: the `clipRect` §8.10 wrapped each
   rescued date in measures 50.25 pt — so 53.25 pt of column — and the display's own advances sum to
   51.3369 pt, both read back off the run rather than transcribed into the assertion.
5. **The overhang goes on the leading edge.** §8.2 puts a right-aligned line at
   `innerLeft + (wIn − W)`, so the 1.0869 pt the date is over by is clipped off the *left* of the
   first digit. That is the trade this arm makes against a column of hashes, and it is pinned rather
   than left to be noticed.
6. **The budget is a threshold and not a licence.** The same column and the same serial under a
   `yyyy-mm-dd hh:mm:ss` code — nineteen advances, about 41 pt of overhang against either bound —
   still hashes, and still reports nothing.
7. **Which bound binds, and that the clip leaves ink of every advance.** The rescue here is the
   hyphen's 3.3577 pt and not ten advances' 7.5 pt, read off the drawn op's own glyph advances; and
   the 1.0869 pt clipped is under the leading digit's 5.5752 pt, so the most significant glyph is
   narrowed rather than removed. That is OPEN-57's second bound as a property of this page.

**Three things this workbook cannot show, pinned on synthetic sheets in the same test class.** Each
was a review finding on the branch that added them, and each needs a shape these three sheets do not
have:

| what | why not here |
|---|---|
| the rescue is recorded **once per cell**, not once per page that draws it | every sheet here is one page, so an unguarded per-page write would have counted 18 either way. The control states `_xlnm.Print_Titles` over a row holding a rescued cell and paginates it |
| the budget's `n` is the **widest line's** advances | no display here divides — a `yyyy-mm-dd` rendering has no hard LF. The control uses a format code whose literal carries one |
| a surrogate pair is **one** advance, not two `char`s | every character here is ASCII |

## Excel verdict: opens

Ordinary date-formatted cells throughout; nothing here is meant to be refused. The observation is
`spec/fixtures/CHT/date-axis`'s — identical bytes, same hash, same row.

## What closes this fixture's provisional half

FS-03 **OPEN-57**. Its discovery task measures Excel's *text-side* measure on the FS-13 §2.1 rig; when
it reports, **both** of §8.1's bounds are replaced by the measured rule, W3022 may leave FS-03's table
altogether, and assertion 3 above is re-pinned with it. The rig task owes a **default-width** control
sheet as well as the AutoFitted one, because the eleven cells the second bound moved were in columns
no measurement of any string produced. Assertions 1 and 2 are what the date column
looks like in Excel and are not expected to move.

## Both verbs

These are `CHT/date-axis`'s bytes, and the two verbs part over them as that fixture's README states:
`rendlio sheets diagnose` answers **exit 2** where a conversion answers **exit 1**, and the difference
is stated rather than accidental (FS-09 §5). The conversion draws the three line charts — the date
axis as a category axis, W4017 — and its terminal condition is FS-09 §4's `warnings`; this fixture's
own subject, the eighteen W3022 rescues, is a conversion's alone. A diagnose runs no LAYOUT, so it
offers no chart part to a renderer and each of the three keeps FS-05 §12's sentence: **W4021**, and
every construct §12's table keys on reported `unsupported`, three times — `F-CHT-axis-numfmt`,
`F-CHT-axis-value`, `F-CHT-data-labels`, `F-CHT-date-axis`, `F-CHT-gridlines`, `F-CHT-legend`,
`F-CHT-line`, `F-CHT-series-colors` and `F-CHT-title`. That is FS-05 Open 32 (l)'s documented
fallback for a verb that runs no LAYOUT.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.
