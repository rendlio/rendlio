# CHT/surface — Excel's own export draws it as a bitmap

**Exercises:** FS-05 **§3.10**'s surface refusal. Registered on `F-CHT-other` (M6) — the id FS-05's
"M6 registry split" section decides to replace with per-family ids when the implementation children
land.

**Provenance: authored by desktop Excel** through its own object model and saved by Excel
(`docProps/app.xml` names Microsoft Excel). Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m6`,
Excel 16.0.20326.20144, 2026-12-04 (RE-1246). Measurements:
[`docs/internal/oracle-probes/FS-05-m6-families.md`](../../../../docs/internal/oracle-probes/FS-05-m6-families.md) §7.

## Intent

Three sheets — `surface`, `wireframe`, `topview` — one chart each, in a stated 360 × 240 pt frame,
over a 5 × 5 grid with a saddle in it:

```
10 18 26 18 10
18 30 42 30 18
26 42 14 42 26
18 30 42 30 18
10 18 26 18 10
```

The saddle is deliberate: it makes the value axis cut the surface into bands whose boundaries are
readable contours rather than straight lines, so a page that *did* carry vector bands would have
plenty of them to count.

## What was measured, and what phase 2 will pin

**One placed image per page, covering the plot.** The image census over all 44 pages of the M6 run is
the measurement: `stacked-groupings`, `doughnut-ofpie`, `radar`, `bubble`, `stock` and the chartEx
plan carry **zero** placed images between them, and every page of this workbook carries **exactly
one**, at `[112.68, 102.72, 382.14, 317.58]` (`[103.08, 102.60, …]` for `topview`).

What stays vector on those pages is the chart-area fill and border, the axis tick-mark polylines, the
legend swatches and 63 text spans. **The surface body, its colour bands, the floor, both walls and the
gridlines drawn on them are all inside the bitmap.** Confirmed by reading a 110 dpi render of page 1.

That is the measured reason FS-05 refuses the family: the module's purpose line — "no raster" — has
nothing to match, and the **oracle yields no vector geometry to measure a projection against**, so the
alternative (render Excel's projection from a fitted formula) has no measurement available to it.

**Markup, for the record.** `surface` and `wireframe` are `c:surface3DChart` with
`c:wireframe val="0"`/`"1"`, `c:bandFmts`, a `c:serAx`, and `c:view3D rotX="15" rotY="20" rAngAx="0"`.
`topview` is **`c:surfaceChart`** — not the 3-D element — with `rotX="90" rotY="0" perspective="0"`.
All three write `c:floor`, `c:sideWall` and `c:backWall`.

## Excel verdict: opens

An ordinary workbook — three charts over one 5 × 5 table. Probed with
`tools/fixture-verdicts -- probe` on the committed bytes; Excel opened it without a repair prompt.

## Expectation at this milestone

**Not met, and §3.10 says it will stay unmet.** Nothing renders a chart at M1, and a surface chart is
one of the five constructs §3.10 keeps at `unsupported` past M6 — W4002, for the measured reason
above. `tests/Rendlio.Charts.Tests/ChartM6FixtureTests.cs` pins the markup; the image census that
carries the refusal lives in the probe record, since the PDF it was taken from is oracle output and
oracle output is never committed (FS-13; URS SEC-07).

## Do not re-pack this file

Re-saving through anything but desktop Excel destroys the provenance and moves the SHA-256
`spec/excel-verdicts.json` pins. The exported PDF is not committed; a re-run should hash to

```
414b33c93608eaf6ce24f35671b7b388ea474c7febd1031aeb90f7643bcc3e9c
```
