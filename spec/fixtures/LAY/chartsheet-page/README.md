# LAY/chartsheet-page

**Exercises:** FS-03 **§4.3**: a chartsheet as one page of its own, with the parts of the module that
page reaches: §5's chartsheet arm, §11's header and footer read off the chartsheet's own
`headerFooter`, §12's assembly for a sheet with no cells, and §14's transform for a chartsheet's
drawing. It is also the workbook FS-01 §2.1's `chartsheet` relationship row and its chartsheet reader
are exercised over end to end.

**Registered under:** `F-LAY-chartsheet` (FS-03), beside `CHT/chartsheet-chart`.

## Intent

Two sheets in workbook order, one page each:

| sheet | kind | pages | what it states |
|---|---|---|---|
| `Data` | worksheet | 1 | `A1:B4`: two labels, three regions and the three numbers the chart's cache quotes |
| `Chart` | chartsheet | 1 | its own landscape page, its own margins, its own header and footer, and one `xdr:absoluteAnchor` chart frame |

Every number below is arithmetic over what the package states, and it is the page Excel prints: Excel
`16.0.20430` drew this file's chart from `(72, 72)` to `(648, 504)` on a 792 × 612 page, with `Chart` in
the header and `Page 2 of 2` in the footer.

## The chartsheet's page, derived

`xl/chartsheets/sheet2.xml` states, in `CT_Chartsheet`'s sequence:

```xml
<sheetViews><sheetView workbookViewId="0"/></sheetViews>
<pageMargins left="0.5" right="0.5" top="0.75" bottom="0.75" header="0.3" footer="0.3"/>
<pageSetup orientation="landscape"/>
<headerFooter><oddHeader>&amp;C&amp;A</oddHeader><oddFooter>&amp;CPage &amp;P of &amp;N</oddFooter></headerFooter>
<drawing r:id="rId1"/>
```

- **Paper.** No `@paperSize`, so §5.1 gives Letter, 612 × 792 pt; `landscape` swaps it (§5.2):
  **792 × 612 pt**.
- **Margins.** §5.4's inches × 72: left and right **36**, top and bottom **54**, header and footer
  **21.6**. All six attributes are written because a `pageMargins` stating fewer is a package desktop
  Excel refuses.
- **Body.** `x ∈ [36, 756]`, `y ∈ [54, 558]` — **`(36, 54, 720, 504)`**.
- **No scale.** `CT_CsPageSetup` states no `@scale`, `@fitToWidth` or `@fitToHeight`, so §5.3 has no
  input here and the report records no `F-LAY-scale` for this sheet.

`xl/drawings/drawing2.xml` holds one frame:

```xml
<xdr:absoluteAnchor><xdr:pos x="457200" y="228600"/><xdr:ext cx="7315200" cy="5486400"/>…
```

EMU / 12700 gives `pos` **(36, 18)** pt and `ext` **576 × 432** pt. §4.3's measured rule draws the
frame at the size its anchor states, with its top-left corner at the body's top-left corner plus
`xdr:pos`:

```
x = 36 + 36 = 72        y = 54 + 18 = 72        w = 576        h = 432
```

so the frame lands at **`(72, 72, 576, 432)`**. Its right edge is 648 and its bottom 504, both inside
the body, so the clip cuts nothing. `pos` is deliberately not zero: Excel's own save writes (0, 0), at
which "the body's corner" and "the body's corner plus the position" are one point and a page that
ignored the position would pass.

**What the seam is handed.** The painter plans the frame once over the anchor's own rectangle,
`(36, 18, 576, 432)` in the chartsheet's drawing space, and paints it once with the body's corner
`(36, 54)` as the origin at scale 1 (§14's chartsheet paragraph), inside a clip that is the body.

**Header and footer.** §11 over the chartsheet's own strings: `&C&A` is the sheet's name, **`Chart`**,
centred on the band; `&CPage &P of &N` is **`Page 2 of 2`** — the data sheet's page is the first of the
document's two (§11.3).

## The data sheet's page

`Data` states no print markup, so it prints on Letter portrait with §5.4's Normal preset — body
`(50.4, 54, 511.2, 684)` — and §4.2's used range is `A1:B4`: one page, the first of the document.

## Provenance

Written by `tests/Rendlio.Layout.Tests/LayoutFixtures.cs` from the `Rendlio.Model` records it declares
(`ChartsheetDataWorksheet`, `ChartsheetChartsheet`), packed stored, and regenerated with
`RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~LayoutFixtureRegeneration`;
`LayoutFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` holds the bytes to the
declaration. The chart part is a clustered column over `Data!$A$2:$A$4` and `Data!$B$2:$B$4` with its
cache — `CHT/detect-families`' column chart in shape, every reference qualified because a chartsheet has
no cells for an unqualified one to resolve against. No theme part, for `LayoutFixtures`' own reason: no
part of the package reads one.

## Assertions

`tests/Rendlio.Layout.Tests/ChartsheetPageFixtureTests.cs`, over the committed bytes and, where the
frame is the subject, over a fake `IChartFramePainter` that fills the frame's own rectangle through the
page transform:

1. **Two pages**, `Data` then `Chart`, the chartsheet's page map `printed: true, pages: 1`.
2. **The chartsheet read off the package**: landscape, the six margins, the footer string, and one
   absolute-anchored chart frame naming `xl/charts/chart1.xml`.
3. **Its own page**: 792 × 612, the white background, and the body clip `(36, 54, 720, 504)`.
4. **The frame**: planned once over `(36, 18, 576, 432)`, painted once with the transform
   `(36, 54, 1)` and the body as the clip, landing at `(72, 72, 576, 432)`.
5. **The header and footer**: `Chart` and `Page 2 of 2`, outside the body clip.
6. **The report**: one `F-LAY-chartsheet` `rendered` at `Chart`, no `skipped`, no `F-LAY-scale` and no
   warning located on the chartsheet.

`ChartsheetPageTests` beside it carries the cases one workbook cannot: a frame larger than the body,
a chart that is hidden, not printed or anchored to cells, a shape beside
the chart, two charts, a chartsheet with no chart frame, the selection
flags, the page numbering across three sheets, the probe and the page cap.

## The golden

`expected.ir.json` is the run `LayoutEngineRun` writes, and `LayGoldenTests` holds it. That run composes
no chart painter — `Rendlio.Layout.Tests` references no chart module — so page 2 is the chartsheet's
background, its body clip holding no chart ink, and its header and footer; layers 2–6 have no input on
a sheet with no cells, which is why the body clip holds nothing else either. A product conversion
composes FS-05's painter and draws the chart on this page; `CHT/chartsheet-chart` is the fixture whose
golden is that conversion.

## Both verbs

`rendlio sheets convert` over these bytes answers **exit 1**: it draws the chart on page 2, and because
the package carries no theme the chart's text asks for Excel's own Aptos Narrow, for which Carlito
stands in (W5001).

`rendlio sheets diagnose` answers **exit 2**, and the difference is stated rather than accidental (FS-09
§5): it lays out no page, so it offers the chart to no renderer and says **W4021** and the chart's
`F-CHT-*` ids `unsupported`, as it does for every chart (FS-05 OPEN-32 (l)). Both verbs agree on the page:
`F-LAY-chartsheet` is `rendered` at `Chart` in the diagnose (FS-09 §3 keeps it out of a conversion's
report), and both report the chartsheet `printed: true`.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` carries this fixture as a stated row and
**asserts that the two verbs differ**, so the day a diagnose grades a chart without a page the row
reddens rather than rotting.
