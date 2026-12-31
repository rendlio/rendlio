# CHT/data-labels-defaults — what Excel writes, and draws, for a data label

**Exercises:** FS-05 **§4.8**. Registered on `F-CHT-data-labels` (M1).

**Provenance: authored by desktop Excel**, through its own object model, and saved by Excel —
`docProps/app.xml` reads `<Application>Microsoft Excel</Application>`. That is the point of the
fixture. The question §4.8 had to answer is what Excel's *writer* emits when nothing is asked for,
and a hand-authored `c:dLbls` could only have established that Excel reads back what we wrote.

Built by `tools/oracle-probe/fs05-charts.ps1 -Verb m4`, Excel 16.0.20326.20144, 2026-11-29
(RE-1163). The measurements are written up in
the unpublished oracle-probe record FS-05-m4-features §3.

## Intent

**Eighteen sheets, one chart each**, so one page of the exported PDF is one chart. Every chart sits
in the same stated frame — `ChartObjects().Add(36, 36, 360, 240)` pt — because a label offset in
points is only a number when the frame it sits in is one.

| sheets | what they are for |
|---|---|
| `col-default`, `bar-default`, `line-default`, `scatter-default`, `pie-default`, `area-default` | `HasDataLabels = True` and **nothing else**. What Excel chooses when nothing is asked for IS §4.8's defaults sentence. |
| `col-outEnd`, `col-inEnd`, `col-ctr`, `col-inBase`, `line-above`, `line-below`, `line-left`, `line-right`, `pie-bestFit` | one chart per position enum, so the `c:dLblPos` **spelling** is mapped to the enum by Excel's own writer rather than from a remembered table, and the offset in points is read off the same page |
| `pie-leaders` | five long category names on one pie — the arm where a label would have to leave its slice, and where `c:showLeaderLines` would mean something |
| `col-crowded` | twelve near-equal columns, the smallest chart where default labels could collide |
| `col-numfmt` | a series whose cells carry `$#,##0.00`, so the label's number-format **source** can be read against what the label printed |

## What was measured

**Excel writes no `c:dLblPos` for any default.** The default position is the element's *absence*;
the effective position is the per-family default below. This is the fixture's single most important
reading, because a reader that treats an absent `c:dLblPos` as "no position" draws every default
label in the wrong place.

| family | default position | (FS-05 §4.8 previously said) |
|---|---|---|
| clustered column, clustered bar | `outEnd` | `outEnd` — unchanged |
| line, XY scatter | **`r`** | `t` (above) — **corrected by this fixture** |
| pie | `bestFit` | `bestFit` — unchanged |
| area | `ctr` | `ctr` — unchanged |

All six defaults write `c:showVal val="1"` and `showCatName`/`showSerName`/`showPercent`/
`showLegendKey`/`showLeaderLines` all `0` — **the value alone, on every family including pie**.

**No `c:numFmt` is written into `c:dLbls` at all**, even for the money-formatted series: the format
survives only as `<c:formatCode>"$"#,##0.00</c:formatCode>` in the value cache, and the labels
printed `$1,234.50`, `$987.25`, `$2,500.00`, `$410.75`. So an absent `c:numFmt` means *the cached
value's format code*.

**The offsets** (text baseline, at the default 10 pt label font, exported at 9.96 pt; labels centred
on the shape's cross-axis to within 0.01 pt):

| family | token | baseline relative to |
|---|---|---|
| column | `outEnd` / `inEnd` / `ctr` / `inBase` | bar top −7.32 / bar top +13.87 / bar mid +3.30 / bar base −7.29 |
| bar | `outEnd` | left edge 6.1 pt past the bar's end, baseline +3.30 from the bar's centre |
| line, scatter | `r` / `l` / `t` / `b` | left edge +10.6 / right edge −10.6 (both baseline +3.28); centred, baseline −11.83 / +18.38 |
| area | `ctr` | midpoint of the point's value and the axis baseline, +3.30 |

Those offsets are one size of text at one gap. What they come from was measured on 30 December 2026 with labels that state a
fill and an edge: a box 3 pt wider than its text at each end and 1.5 pt higher over and under it, 3 pt from its bar or its
marker (§4.8). At 10 pt that gives the table above to a twentieth of a point.

`col-crowded` drew all twelve labels with none dropped or displaced, as Excel leaves every label but a pie's. `pie-leaders`
drew no leader line, because every label stayed inside its slice. The three pies' labels stand by best fit, which Excel moves
off the middle of a slice by some points, by no rule found (**Open 17**).

## Excel verdict: opens

An ordinary workbook whose only unusual property is that every chart carries data labels. Excel
wrote it, so it loads by construction; the row in `spec/excel-verdicts.json` is the observation, not
an assumption.

## Expectation at this milestone

**Drawn, labels and all.** `tests/Rendlio.Charts.Tests/ChartProbeRenderTests.cs` holds every chart to the values Excel wrote
on it. On the three pies `F-CHT-data-labels` is `approximated` with **W4013**, for the best fit; on the other fifteen it is
`rendered`. The package carries no golden IR.

## Both verbs

`rendlio sheets diagnose` over these bytes answers **exit 2** where a conversion answers **exit 1**, and
the difference is stated rather than accidental (FS-09 §5): a diagnose runs no LAYOUT, so it offers no
chart part to a renderer and each keeps FS-05 §12's sentence — **W4021**, one per part, and every
construct `unsupported` — which is FS-05 Open 32 (l)'s documented fallback. The row is
`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs`', and it asserts that the two verbs differ.

## Do not re-pack this file

Re-saving it through any tool but desktop Excel destroys what it is evidence of, and moves the
SHA-256 `spec/excel-verdicts.json` pins. The exported PDF the offsets were read from is **not**
committed (oracle output never enters the tree); a re-run reproduces it, and it should hash to

```
08b74a8e5760a875f85574cf9d4895de2221036a03a7536c276ae7a50e1215f9
```

Authored into a neutral directory rather than into the repo, because Excel writes the saving
directory into `xl/workbook.xml` as an `x15ac:absPath` — the reason the driver takes an
`-OutputDirectory`.
