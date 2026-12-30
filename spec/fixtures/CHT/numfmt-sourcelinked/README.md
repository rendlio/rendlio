# CHT/numfmt-sourcelinked

**Exercises:** FS-05 **§5**'s axis-number-format paragraph, one arm per chart — `c:numFmt
@sourceLinked="1"` over a cache whose points carry a `formatCode`, an explicit `@formatCode` used
directly, an absent `c:numFmt` over a cache that states no code at all (→ General) — and **§2**'s
numeric categories, a date code over serial values drawn as dates in the workbook's 1900 date system.
Every label goes through FS-02's engine.

**Registered under:** `F-CHT-axis-numfmt` — the id this fixture is about — and the drawn
`F-CHT-column-clustered`, `F-CHT-axis-value`, `F-CHT-axis-category`, `F-CHT-gridlines`, `F-CHT-title`
and `F-CHT-series-colors`.

## Intent

**Every number below is computed by hand from the section that states it, and then checked against
the golden** — the rule `CHT/column-clustered-basic` set for the render fixtures. **Each arm is built so
that the other arms would draw something else**: the linked axis states `formatCode="General"` beside
`sourceLinked="1"` while its cache states a currency code, so reading the attribute rather than the
cache would draw `3500` where §5 draws `$3,500.00`; the explicit axis states a percentage over a
`General` cache, so linking would draw `0.9` where §5 draws `90.0%`; and the absent case's cache states
**no** code, which is the only way to reach §5's "else General" — a cache that said `General` would be
the linked arm reaching the same string by another route.

### The workbook

Two sheets, two charts each.

- **`Linked`** — a header row and three regions, `North`, `South`, `East`; `revenue` holds
  **1250.5, 2875.25, 1980.75** and `share` **0.12, 0.45, 0.83**. Frames anchored at rows 6 and 23
  (0-based 5 and 22): **(50.4, 129) → (338.4, 369)** and **(50.4, 384) → (338.4, 624)**.
- **`Dates`** — a header row and four months written as their serials, **45292, 45323, 45352, 45383**;
  `ratio` holds **0.35, 1.2, 0.8, 0.65** and `orders` **120, 95, 140, 110**. Frames at rows 7 and 24:
  **(50.4, 144) → (338.4, 384)** and **(50.4, 399) → (338.4, 639)**. The grid's cells carry no number
  format, so the sheet shows the serials; the chart's caches are what say they are dates.

The package states no `workbookPr/@date1904`, so FS-02 reads every serial in the **1900** system.

### The chart parts

Each a `c:barChart`, `barDir="col"`, `grouping="clustered"`, `c:gapWidth val="150"`, one series, a
one-run `c:title`, no legend, a `c:catAx` at `b` and a `c:valAx` at `l` with `c:majorGridlines`:

| chart | title | the value cache | the value axis's `c:numFmt` | the categories |
|---|---|---|---|---|
| `Linked 1` | `linked to the cache` | `c:formatCode` `"$"#,##0.00`, and every `c:pt` repeats it as `@formatCode` | `formatCode="General" sourceLinked="1"` | `c:strCache` |
| `Linked 2` | `explicit 0.0%` | `c:formatCode` `General` | `formatCode="0.0%" sourceLinked="0"` | `c:strCache` |
| `Dates 1` | `no numFmt anywhere` | **no `c:formatCode`** | absent | `c:numCache`, `mmm yyyy` |
| `Dates 2` | `dates on the category axis` | `c:formatCode` `General` | absent | `c:numCache`, `mmm yyyy`, and the `c:catAx` carries `formatCode="mmm yyyy" sourceLinked="1"` |

## What FS-05 says the output is

### Which code each axis takes

§5: "`c:numFmt @sourceLinked=1` (or element absent) → formatCode of the first cached point that has
one, else General; explicit `@formatCode` → used directly."

| chart | value axis | its code |
|---|---|---|
| `Linked 1` | linked | the cache's first point's **`"$"#,##0.00`** — the attribute's `General` is not read |
| `Linked 2` | explicit | **`0.0%`**, whatever the cache says |
| `Dates 1` | absent, and no point has a code | **General** |
| `Dates 2` | absent, and the cache's code is `General` | **General**, by the linked route |

And §2 for the categories: "`numCache` → formatted per its formatCode" — so both `Dates` charts' category
labels are the serials through **`mmm yyyy`**, whether the category axis says so (`Dates 2`) or not
(`Dates 1`). FS-02 in the 1900 system: 45292 is **1 January 2024**, and 45323, 45352 and 45383 are the
first of February, March (2024 is a leap year, so 29 days on) and April:
**`Jan 2024`, `Feb 2024`, `Mar 2024`, `Apr 2024`**.

### §5 — the four scales, and their labels through FS-02

| chart | data | steps 3–7 | labels |
|---|---|---|---|
| `Linked 1` | 1250.5 … 2875.25 | 0 … `2875.25 + 143.7625 = 3019.0125`, `rough 301.9`, `f = 3.02` → `u = 500`; **0 … 3500**, `d = 7` | `$0.00`, `$500.00`, `$1,000.00`, … `$3,500.00` |
| `Linked 2` | 0.12 … 0.83 | 0 … `0.8715`, `rough 0.08715`, `f = 8.715` → `u = 0.1`; **0 … 0.9**, `d = 9` | `0.0%`, `10.0%`, … `90.0%` |
| `Dates 1` | 0.35 … 1.2 | 0 … `1.26`, `rough 0.126`, `f = 1.26` → `u = 0.2`; **0 … 1.4**, `d = 7` | `0`, `0.2`, `0.4`, `0.6`, `0.8`, `1`, `1.2`, `1.4` |
| `Dates 2` | 95 … 140 | 0 … `147`, `rough 14.7`, `f = 1.47` → `u = 20`; **0 … 160**, `d = 8` | `0`, `20`, … `160` |

Through General the tick at 1 is `1`, not `1.0`: `Dates 1`'s labels are not one width, which is why its
widest is `0.2` and not `1`.

### §4 step 4 — the left band follows the format

The one rectangle the formats move is the value band, `widest label + 2 + 2.25`, because §4 step 4
measures **formatted** labels. In the bundled Carlito at 9 pt every digit and `$` is **4.5615**, `,`
**2.2456**, `.` **2.2720** and `%` **6.4336**, so:

| chart | widest label | left band | `rect_plot` |
|---|---|---|---|
| `Linked 1` | `$1,000.00` (and every label after it), **36.4482** | 40.6982 | (97.0982, 157.8) 235.3018 × 190.15 |
| `Linked 2` | `10.0%` (and every label after it), **22.3901** | 26.6401 | (83.0401, 412.8) 249.3599 × 190.15 |
| `Dates 1` | `0.2`, **11.3950** | 15.645 | (72.045, 172.8) 260.355 × 190.15 |
| `Dates 2` | `100`, **13.6846** | 17.9346 | (74.3346, 427.8) 258.0654 × 190.15 |

— each under a `1.2 × 14 + 6 = 22.8` title band in a 228 pt inner rect, over a `15.05` category band.
The same data at General would have made `Linked 1`'s band `4 × 4.5615 + 4.25 = 22.496`: 18.2 pt of plot
width is the currency format's.

### §3.1 — the bars

`m = 1`, `g = 1.5`: `b = S / 2.5`. `Linked 1`: `S = 235.3018 / 3 = 78.4339`, `b = 31.3736`; the
bar of 1250.5 is `1250.5 / 3500 × 190.15 =` **67.9379** pt. `Linked 2`: the bar of 0.12 is
`0.12 / 0.9 × 190.15 =` **25.3533**. `Dates 1`: `S = 65.0888`, `b = 26.0355`, the bar of 0.35
`0.35 / 1.4 × 190.15 =` **47.5375**. One series each, no `c:spPr`: every bar is accent 1, `4472C4`.

## Expected report

**No chart code.** Every arm here is drawn as §5 states it: three of the four axes carry a `c:numFmt`
and §12 keys `F-CHT-axis-numfmt` on that, and each is `rendered` — no format code here asks for a `*`
fill, a `_` skip or a section colour, the three answers `OPEN-32`(j) says an axis label has nowhere to
put. `rendered` is kept out of a `convert` report (FS-09 §6), so the `features[]` array carries **no
`F-CHT-*` row**. The run carries the font front's W5002 and, unlicensed, W9001; its terminal condition is
FS-09 §4's `warnings`, **exit 1**.

## Provenance

Hand-authored OPC package, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.NumFmtSourceLinked.cs` over the cross-family markup in
`ChartFixtures.CrossFamilyMarkup.cs` — whose `CategoryData` writes a numeric category cache with a code
and whose `SeriesData` writes a value cache with a code, with none, or with one on every point — and the
shared builder in `ChartFixtures.RenderPackages.cs`.
`FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the committed bytes
to the generator: stored entries, fixed order, 1980-01-01 timestamps. The theme and style parts are the
render fixtures' (`spec/fixtures/README.md` §3), and every chart element is written in its `CT_*`
sequence order.

### Desktop Excel verdict

`spec/excel-verdicts.json` carries the row: **`opens`**, probed with the probe verb on the committed
bytes at Excel 16.0.20430. Nothing in it is meant to be refused — four ordinary clustered column
charts, two of them over date categories.

## Assertions

`tests/Rendlio.Charts.Tests/ChartSharedAssertionTests.cs` holds all four charts to §11's S1–S8 — S4 is
each axis's labels exactly as the table above formats them (`ChartFixtureCharts.NumFmtSourceLinked`).
`tests/Rendlio.Charts.Tests/ChartCrossFamilyFixtureTests.cs`'s
`Date_serial_categories_are_labelled_through_the_caches_code_in_the_1900_system` reads both date charts'
category labels and the absence of any `F-CHT-axis-numfmt` row. `ChartRenderFixtureTests` holds the
golden.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where the conversion above answers
**exit 1**, and the difference is stated rather than accidental (FS-09 §5). A diagnose runs no LAYOUT,
so it offers none of the four chart parts to a renderer and each keeps FS-05 §12's sentence:
**W4021**, and every construct §12's table keys on reported `unsupported` — `F-CHT-axis-category`,
`F-CHT-axis-value`, `F-CHT-column-clustered`, `F-CHT-gridlines`, `F-CHT-series-colors` and
`F-CHT-title` four times each, and `F-CHT-axis-numfmt` three times, once per axis `c:numFmt` — with a
detail that names the verb rather than implying a render. That is FS-05 Open 32 (l)'s documented
fallback for a verb that runs no LAYOUT, and it is why FS-09 §4 makes a diagnose's exit 2 a statement
about the file and not a forecast of a conversion's exit.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.
