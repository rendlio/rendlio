# CHT/view3d — the 3-D views, and the box whose projection cannot be read

**Exercises:** FS-05 **§3.10**'s 3-D refusal, and §12's deliberate exclusion of `c:serAx` from the
secondary-axis count. Registered on `F-CHT-other` (M6) — the id FS-05's "M6 registry split" section
decides to replace with per-family ids when the implementation children land.

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m6`,
Excel 16.0.20326.20144, 2026-12-04 (RE-1246). Measurements:
the unpublished oracle-probe record FS-05-m6-families §7.

## Intent

Seven sheets, one chart each, in a stated 360 × 240 pt frame.

| sheet | what it is for |
|---|---|
| `cube` | **one series, one category** — a single 3-D box in an otherwise empty plot cube |
| `bar3d` | the default view on two series × three categories |
| `bar3d-view` | `Elevation` 30, `Rotation` 40, `Perspective` 30, `RightAngleAxes` false |
| `bar3d-flat` | `Elevation` 0, `Rotation` 0, `RightAngleAxes` **true** — the degenerate view |
| `line3d` | `xl3DLine` |
| `pie3d` | `xl3DPie` |
| `area3d` | `xl3DArea` |

**`cube` is first and it is the point of the workbook.** One series and one category leave the plot
holding nothing but the floor, the two walls and a single box, so a projection could be read off named
corners instead of guessed from a thicket of overlapping ones. That is the measurement the milestone
asked for — and it is exactly the measurement the export refuses to supply.

**`bar3d-view` against `bar3d`** separates a stated view from the defaults; **`bar3d-flat`** is the
arm where the projection collapses onto the 2-D counterpart and only the depth axis differs.

## What was measured, and what phase 2 will pin

**Every page carries one placed image, and it is the plot.** `cube`'s is at
`[117.72, 133.68, 394.74, 317.58]`, `bar3d`'s at `[112.68, 102.72, 387.18, 317.58]`, `pie3d`'s at
`[97.80, 133.56, 393.90, 331.62]`. Against that, the five vector families in the same run carry zero
placed images between them across 34 pages. On `cube` the whole non-image remainder is **three** paths
— two axis tick polylines and one legend swatch — and on `pie3d` it is **four legend swatches and
nothing else**. Confirmed by reading 110 dpi renders of pages 1 and 2: the column, its shaded faces,
the floor, the walls and the gridlines drawn on them are all bitmap; the title, the axis labels and
the legend text are vector.

**So the projection cannot be measured from this oracle**, and FS-05 §3.10 refuses the family for that
reason, all but the pie, which §3.3 draws flat. The `c:view3D` the file states is read into the model per
§1 and rendered from by nothing.

**`c:view3D` as Excel writes it**, with `c:perspective` **absent** although the object model resolves
it to 30:

| sheet | `rotX` | `rotY` | `rAngAx` | chart-type element |
|---|---|---|---|---|
| `cube`, `bar3d` | 15 | 20 | 0 | `c:bar3DChart` `c:shape="box"` `c:gapWidth="150"` |
| `bar3d-view` | 30 | 40 | 0 | `c:bar3DChart` |
| `bar3d-flat` | 0 | 0 | **1** | `c:bar3DChart` |
| `line3d` | 15 | 20 | 0 | `c:line3DChart` + a **`c:serAx`** |
| `pie3d` | 15 | **0** | 0 | `c:pie3DChart`, no axes |
| `area3d` | 15 | 20 | 0 | `c:area3DChart` + a `c:serAx` |

`c:floor`, `c:sideWall` and `c:backWall` on every one, each with `c:thickness val="0"`.

**A negative worth keeping.** `line3d` and `area3d` declare **three** axis elements, which is "more
than two axis elements in one `c:plotArea`" — FS-05 §12's secondary-axis proxy. It does **not**
over-report, because §12 counts `c:valAx`/`c:catAx`/`c:dateAx` and `c:serAx` is not in that set. Note
also that `c:bar3DChart` writes a third `c:axId` of **`0`** with no `c:serAx` behind it, so a counter
driven off `c:axId` rather than off the elements *would* over-report here.

## Excel verdict: opens

An ordinary workbook — seven charts over three small tables. Probed with
`tools/fixture-verdicts -- probe` on the committed bytes; Excel opened it without a repair prompt.

## Expectation at this milestone

**One of the seven is drawn, flat.** A conversion draws `pie3d` as the flat pie of the same slices and
reports `F-CHT-other` at `approximated` with a detail that says so. The other six are left as the sheet
beneath them: each part keeps FS-05 §12's **W4021** and its constructs are `unsupported`, exit 2, and
§3.10 says they will stay so. `tests/Rendlio.Charts.Tests/ChartM6FixtureTests.cs` pins the markup, and
`ChartRendererTests.A_three_dimensional_pie_is_drawn_flat_and_named` the flat pie; the image census that
carries the refusal lives in the probe record, since the PDF it was taken from is oracle output and
oracle output is never committed (FS-13; URS SEC-07).

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
01e7650fb299c41821a151b278d3db6b1feef41e25fab87069ec51df2f6673b8
```
