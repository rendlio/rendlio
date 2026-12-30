# CHT/detect-families

**Exercises:** FS-05 **§12** — chart detection at M1, before any family renders ("For every part
reached by a `chart` relationship, one forward-only pass over the part's element names… **W4021**
(warn)… Every occurrence is `unsupported`") — and, since the model read landed, FS-05 **§1–§2**:
the same eight parts read into the `ChartSpace` model the families of §3 will render from. One
package, two readers, and the second one owes the first nothing: §12's sentence is unchanged.

**Registered under:** all **22** `F-CHT-*` rows (FS-05). Milestones M1, M1S, M4 and M6 — nine of the
twenty-two reached **M1** when RE-1244 landed the clustered bar families, two more, `F-CHT-line`
and `F-CHT-markers`, when RE-1163 landed the line family, a twelfth, `F-CHT-area`, when it
landed the area family, and a thirteenth, `F-CHT-pie`, with the pie, and a fourteenth, `F-CHT-scatter`, with the scatter; the other eight
are still beyond the release under test, which makes detection and honest flagging mandatory
rather than optional for them: `docs/RUBRIC.md` §8 forbids a beyond-release tag from being absent or `rendered`, and
FS-00 §7's "silence is a defect".

## Intent

**One chart part per §12 row, in one workbook.** The reason it is one workbook and not twenty-two is
what the fixture is for: RUBRIC §8 is a per-*file* test, so what has to be demonstrated is that a
single package can carry the whole registry and come back with an entry for every id. It does — the
union over the eight parts of `input.xlsx` is exactly the 22 ids `spec/features.yaml` declares for
the CHT area, and `ChartFixtureTests.One_workbook_covers_the_whole_F_CHT_registry_at_unsupported`
reads that list out of the generated registry rather than transcribing it, so a row added to the
registry fails here rather than going quietly uncovered.

### `input.xlsx` — the eight well-formed ChartML parts

| part | what it is | §12 rows it satisfies |
|---|---|---|
| `xl/charts/chart1.xml` | pie, exploded, labelled, titled, with a legend — and a **picture fill** | `pie`, `series-colors`, `pie-explosion`, `data-labels`, `title`, `legend` |
| `xl/charts/chart2.xml` | clustered column on both axes, gridlines, an axis number format | `column-clustered`, `series-colors`, `axis-category`, `axis-value`, `gridlines`, `axis-numfmt` |
| `xl/charts/chart3.xml` | clustered bar, **`c:grouping` absent** | `bar-clustered`, `series-colors`, `axis-category`, `axis-value` |
| `xl/charts/chart4.xml` | line with markers, `c:smooth val="1"`, a plot-area manual layout, labels **deleted** | `line`, `series-colors`, `markers`, `smooth`, `manual-layout`, `axis-category`, `axis-value` |
| `xl/charts/chart5.xml` | the same `c:lineChart` element under `percentStacked`, `c:smooth val="0"` | `stacked`, `series-colors`, `axis-category`, `axis-value` |
| `xl/charts/chart6.xml` | scatter, `scatterStyle smoothMarker`, `c:symbol val="none"`, two value axes | `scatter`, `series-colors`, `smooth`, `axis-value`, `data-labels` |
| `xl/charts/chart7.xml` | a **real combo**: area on a date/value pair, line on a second category/value pair | `area`, `line`, `series-colors`, `date-axis`, `axis-value`, `axis-category`, `secondary-axis` |
| `xl/charts/chart8.xml` | doughnut, `c:explosion val="0"` | `other`, `series-colors` |

**The negative arms live in the same workbook as the positive ones**, because a rule with an
ancestor or an attribute condition is only pinned when the case it must ignore is measured too — a
detection that fired on everything would satisfy every positive row above:

| the case | where | must not fire |
|---|---|---|
| `c:numFmt` inside a `c:dLbls`, not an axis | chart1 | `axis-numfmt` |
| `c:manualLayout` under the **title's** `c:layout` | chart1 | `manual-layout` |
| `c:dLbls` switched off by a `c:delete` that is its own direct child | chart4 | `data-labels` |
| a **per-point** `c:delete` inside a `c:dLbl` — one label off, the element still a request | chart6 | (the opposite: `data-labels` **does** fire) |
| `c:symbol val="none"` | chart6 | `markers` |
| `c:smooth val="0"` | chart5 | `smooth` |
| `c:explosion val="0"` | chart8 | `pie-explosion` |
| a scatter chart's **two** `c:valAx`, which are its primary pair | chart6 | `secondary-axis` |
| `c:delete val="1"` on an axis — §4.4 keeps a deleted axis's scale | chart7's `c:dateAx` | (the opposite: `date-axis` **does** fire) |
| DrawingML inside a chart part — `a:solidFill`, a title's `a:t` | chart1, chart2 | anything |

Two of those are worth reading twice, because they are the ones where the honest answer is
*positive*: a per-point label deletion leaves the enclosing `c:dLbls` a live request, and a deleted
axis still has its scale computed. `F-CHT-data-labels` therefore has **two** locations and
`F-CHT-date-axis` one, and the counts are asserted rather than just the ids — a rule that ignored
both conditions would produce the same id set and a different count.

### `input.xlsx` also carries FS-01 §2.1's chart-sourced-image boundary

`xl/media/chartfill.bmp` is reached through `xl/charts/_rels/chart1.xml.rels` and embedded by
chart1's `c:chartSpace/c:spPr/a:blipFill` — a real picture fill, not an unreferenced relationship.
FS-01 §2.1 keeps it out of `F-IMG-*` ("an `image` part reached from a **chart** part belongs to FS-05
with the rest of the chart") and FS-05 §12's last paragraph is where it lands: the chart's own
sentence is the fill's, and the media part gets no second entry. Before §12 that was a **silence**.
Under §12's detection pass the sentence is chart1's W4021 and its per-construct entries; since §3.3's
pie landed, a **conversion** draws chart1, so §7's picture-fill rule runs and the sentence is
**W4015** on chart1's frame beside the pie's own entries. The package is what makes the hand-off
observable, and
`ChartFixtureTests.The_chart_sourced_picture_fill_is_left_to_FS_05_and_FS_05_speaks_for_it` asserts
every half — no `F-IMG-*` entry and no W4102/W4103 in either run, *and* the chart reported.

That test also asserts the non-vacuity leg: the media part really reaches the graph, its `Source`
really is `xl/charts/chart1.xml`, and `[Content_Types].xml` really declares it `image/bmp` — so the
silence is the filter doing its job and not the pass-through arm's.

### `malformed.xlsx` — §12's W4020 row

One chart part: a complete `c:pieChart` with a `c:ser`, then a `c:barChart` element that is never
closed. The complete plot in front of the break is the point, not padding — it is what makes the two
halves of §12's rule measurable in one file:

- **What was fully read stands.** `F-CHT-pie` and `F-CHT-series-colors` are reported, at
  `unsupported`, because they were in the file.
- **What the break cut off is not invented.** A `c:barChart` is `column-clustered` because its
  `c:barDir` and `c:grouping` were *absent*, and a truncation is not absence — so no family id is
  recorded for it. W4021's `{types}` still names it (`pieChart, barChart`): that field is what the
  file said, and it is a different claim from which §12 row was satisfied.

**W4020 is FS-05's code, not FS-01 §1.4's W1005.** The pass catches `XmlException` itself so that a
chart part that will not parse gets the sentence FS-05 published for it; the test asserts the absence
of W1004 and W1005 as well, because routing through `PartReader`'s optional arm would have produced
one of those instead and the report would read differently for the same file.

### `dialect.xlsx` — §12's chartEx row, without guessing a URI

One chart part whose root is `cx:chartSpace` in the namespace `urn:rendlio-tests:chart-dialect`. §12
decides `F-CHT-other` from **"the root is not ChartML"** rather than from the chartEx URI. When this
fixture was written no in-tree artefact stated that URI and CONTRIBUTING.md's hard rule forbids inferring
one, so FS-05 **Open 13** carried the question of which relationship type actually reaches a chartEx
part and what `[Content_Types].xml` calls it. RE-1240 settled it on the rig and committed the answer
as `CHT/chartex`, an Excel save that states both. **The decision here is unaffected and stands**: §12
keys `F-CHT-other` on the root, which is what makes it reach a dialect no registry knows as well as
the real thing. A `urn:` namespace rather than a plausible `http:` one so the fixture can never be
mistaken for a record of the real thing.

The dialect part carries a `c:pieChart` **inside** it, in the real ChartML namespace. That is
deliberate: a pass that kept walking a dialect it does not read would report a pie chart that is not
there, and `ChartPartsTests.A_root_outside_ChartML_is_the_other_families_row_and_stops_the_pass`
asserts the constructs are exactly `[Other]`.

## Provenance

Hand-authored OPC packages, **not produced by Excel**, generated by `ChartFixtures.Files` in
`tests/Rendlio.Ooxml.Tests/ChartFixtures.cs` — the same generator family, the same `ZipBuilder`, the
same fixed entry order and the same 1980-01-01 timestamps as the PARSE, IMG, STY, CF and LAY
fixtures. `FixtureRegeneration.The_committed_CHT_bytes_are_what_the_generator_produces` holds the
committed bytes to the generator, which is the half `spec/excel-verdicts.json`'s hash pin cannot
see: that pin catches the bytes moving, and this catches the generator moving while the bytes stay.

Deliberately **no `xl/styles.xml` and no `xl/theme/theme1.xml`**: neither is needed to anchor a chart,
and four of the tree's five hand-written themes turned out to be packages desktop Excel refuses
(`spec/fixtures/README.md` §3). The parts that are not the subject are the ones to leave out.

That absence is what a themed chart colour cannot be measured through, and it is not worked around by
adding a theme here: `tests/Rendlio.Engine.Tests/WorkbookLoadingTests.cs` assembles a copy of this
package **in a scratch directory** with a theme part and one themed series fill, to hold a claim only
an end-to-end run can make — that FS-01 §3.1's read runs before FS-05's chart read, so an
`a:schemeClr` has a theme to resolve against. The same class assembles a second copy, this one with
`xl/worksheets/sheet1.xml` replaced by markup that is not well-formed, for the ordering claim that
runs the other way: FS-05 **Open 14**'s property that §12's detection stays *ahead* of that read, so
a workbook whose sheets fail to parse still carries its chart rows. Neither assembled package is a
fixture: nothing but those tests reads them, so they need no `spec/excel-verdicts.json` row and these
bytes stay the bytes desktop Excel was asked about.

**Every chart part is written the way Excel writes one**, as far as `CT_*Ser` and `CT_*Ax` sequence
order goes: `c:tx` immediately after `c:order`, `c:cat`/`c:val` at the very end, `c:explosion`,
`c:marker` and `c:dLbls` in between, and every axis carrying its `c:axId`, `c:scaling`, `c:delete`,
`c:axPos` and `c:crossAx`. §12 reads none of that — it reads element names — and it is all there for
one reason: measured, desktop Excel refuses the whole workbook over a single out-of-order series
child, and an unopenable fixture is a fixture no oracle can corroborate. The first draft of
`input.xlsx` was refused for exactly that; the second, with the sequence corrected and the orphan
third axis replaced by a real combo plot, opens.

### Desktop Excel verdicts

`spec/excel-verdicts.json` records all three, at Excel 16.0.20326:

| workbook | verdict | why |
|---|---|---|
| `input.xlsx` | `opens` | an ordinary workbook with eight charts; nothing in it is meant to be refused |
| `malformed.xlsx` | `refuses-by-design` | the chart part is not well-formed XML — that IS the fixture |
| `dialect.xlsx` | `refuses-by-design` | the chart part is a dialect in a `urn:` namespace no consumer knows |

The two refusals are declared rather than tolerated: each is the construct its file exists to carry,
so an Excel that opened one would mean the fixture had stopped being that construct. This is the same
trade, and the same reason, as `spec/fixtures/CF/blanks-errors` — read `spec/fixtures/README.md` §2
for why Excel-openability is a declaration and not a requirement.

## Assertions

`tests/Rendlio.Charts.Tests/ChartFixtureTests.cs` — eight groups over the three packages:

1. The eight chart parts are reached from `xl/drawings/drawing1.xml` by **relationship**, never by
   name, and each arrives `PartReadMode.FullyParsed` — FS-01 §2.1's row as it reads after §1–§2's
   model read, which took it off `streamed` the way §12 had taken it off `recorded`.
2. **One W4021 per part**, each naming its own part and its own chart-type children, spelled out end
   to end. A stage that reported the union of every part's plots against every part would pass a
   count assertion and fail this one.
3. The whole `F-CHT-*` registry at `unsupported`, count ≥ 1, with a detail — and the run lands on
   `unsupported-content` and **exit 2**.
4. A feature entry's `locations` say which chart it came from, asserted per id.
5. The negative arms above, by **count** as well as by id.
6. FS-01 §2.1's chart-sourced-image boundary, with its non-vacuity leg.
7. `malformed.xlsx`: W4020 at severity `error` with a position for a detail, W4021 naming both plots,
   the pie rows standing and no bar family invented; no W1004 and no W1005.
8. `dialect.xlsx`: W4021 naming `chartSpace`, `F-CHT-other` alone, exit 2.

`tests/Rendlio.Charts.Tests/ChartPartsTests.cs` carries the row-by-row matrix over markup rather than
over packages — thirty positive rows and sixteen negative arms — and holds itself to FS-05 §12's
table by parsing it out of the document, in both directions.

`tests/Rendlio.Charts.Tests/ChartReaderTests.cs` reads the same three packages into FS-05 §1–§2's
model, part by part: chart1's title runs, legend position, explosion and cached values; chart2's
axis ids and crossings; chart4's plot-area manual layout, marker, smooth flag and deleted labels;
chart6's separate x and y caches; chart7's two plots in document order over four axes; chart8's
`doughnutChart` element name kept verbatim for W4002. `malformed.xlsx` yields **no model** and still
no W1005, and `dialect.xlsx` yields none either. What the package cannot carry is a themed colour —
see below — so the `a:schemeClr` rows are driven over markup with a theme supplied, and the
resolution itself is `tests/Rendlio.Ooxml.Tests/DrawingMlColorsTests.cs`'.

## Expectation at this milestone

**Met, and this fixture arrives with its implementation rather than ahead of it.** CONTRIBUTING.md's hard
rule puts fixtures before implementation and `spec/fixtures/CHT/` was empty for several milestones —
FS-05's fixture table named fifteen render fixtures and, when this package landed, not one of them was
on disk, because rendering charts was M1-stretch and none of it existed. (The table's other fifteen
rows are not render fixtures. Two are detection fixtures and both are on disk: this package, and
`CHT/chartex`, which RE-1240 added when the oracle rig measured the `chartEx` relationship type. The
other thirteen are RE-1163's six M4 measurement workbooks and RE-1246's seven M6 family probes, and
the paragraph below says why they are not render fixtures either.)
What did exist was a measured honest-flagging failure
(the unpublished corpus-intake record gap-batch-2-flagging.json: 214 chart file-tag pairs, every one
`absent`), which RUBRIC §8 calls "a release blocker at every gate, regardless of visual scores". This
package is the detection half of that, and it is still the whole of what a family that has not landed
gets.

RE-1163 has since added thirteen **measurement** fixtures beside this one. Six are M4 —
`CHT/data-labels-defaults`, `CHT/secondary-axis`, `CHT/date-axis`, `CHT/smooth-curves`,
`CHT/manual-layout`, `CHT/pie-explosion` — and seven are RE-1246's M6 family probes:
`CHT/stacked-groupings`, `CHT/doughnut-ofpie`, `CHT/radar`, `CHT/bubble`, `CHT/stock`,
`CHT/surface`, `CHT/view3d`. So `spec/fixtures/CHT/` is no longer this package alone. They are
Excel-authored workbooks carrying the behaviour FS-05's M4 and M6 sections were written from
(the unpublished oracle-probe record FS-05-m4-features and `FS-05-m6-families.md`), not render
fixtures: none of them asserts rendered output either, and the fifteen the sentence above counts are
unchanged. Twelve of those fifteen have since landed — see "What is still owed" below. The M4 six are
each registered on their own M4 `F-CHT-*` id **in addition to** this package; the M6 seven are
registered on `F-CHT-stacked` and `F-CHT-other`, which this package already reaches. So the 22-id
union asserted below is untouched by either set.

**The first families have landed, and the red this package promised was taken.** RE-1244 implemented
FS-05 §3.1's two clustered bar families over the §4 pipeline, so `xl/charts/chart2.xml` (column) and
`xl/charts/chart3.xml` (bar) are **drawn**: their frames carry geometry, they raise **no W4021**,
and the constructs in them are reported at the status the renderer decided rather than at §12's
`unsupported`.

**The second family took three more.** RE-1163 implemented §3.2's line family with §8's markers, and
three more parts left §12's sentence. **The third family then took `chart7`'s other half.** RE-1163's
§3.4 area family landed after the line family, and `chart7`'s `c:areaChart` is the first drawable plot
in the part, so the pair its own `c:axId`s name — **`444444444`, the `c:dateAx`, and `222222222`, the
first `c:valAx`** — is the pair that is drawn, and the area series is drawn on it. The **line** series
is the one on the second pair (`666666666`, a deleted `c:catAx`, and `555555555`, the second
`c:valAx`), so it is the series that is not rendered: the line family draws, but that pair is §5.1's
secondary group, which is M4, so the line plot is left out with **W4019** and `F-CHT-line`
`unsupported` rather than with W4002. Through `rendlio sheets convert` the package now reads:

| part | what `convert` does with it | what its report rows say |
|---|---|---|
| `chart1` (pie) | drawn, §3.3 — its slices, its title and its per-category legend | `F-CHT-pie-explosion` `approximated` with **W4007**, drawn unexploded; its live `c:dLbls` `approximated` with **W4013**; its picture-filled chart area **W4015** (above) |
| `chart2` (column) | drawn, §3.1 | nothing of its own: every construct `rendered` |
| `chart3` (bar) | drawn, §3.1's transposed half | nothing of its own |
| `chart4` (line with markers) | drawn, §3.2 and §8 — the line, its markers, its colours, both axes | `F-CHT-smooth` `approximated` with **W4004**, its smoothed series drawn straight; `F-CHT-manual-layout` `approximated` with **W4005**, §4.5's arm; its deleted labels request nothing |
| `chart5` (percent-stacked line) | planned as a stacked bar plot is: frame, axes and legend drawn, the series not | **W4003** and `F-CHT-stacked` `unsupported` — still M6 |
| `chart6` (scatter) | drawn, §3.5 — its line, without markers, on its own two value axes | `F-CHT-smooth` `approximated` with **W4004**, its `smoothMarker` style drawn straight; its live `c:dLbls` `approximated` with **W4013** |
| `chart7` (area + line) | the area half drawn, on the pair its `c:areaChart` names | the line half, on the second pair, left out with `F-CHT-line` `unsupported`; the second axis group **W4019** and `F-CHT-secondary-axis` `unsupported`; its `c:dateAx`, laid out as a category axis, **W4017** and `F-CHT-date-axis` `approximated` |
| `chart8` (doughnut) | nothing drawn — §12 | W4021 |

The package declares no theme, so every planned chart also carries `F-CHT-series-colors`
`approximated` — FS-05 `OPEN-32`(a)'s grey cycle. The doughnut waits for its own
milestone.

That split is a **per-part table** rather than one sentence, and it lives in
`ChartFixtureTests.Every_chart_but_the_doughnut_renders_and_the_doughnut_keeps_section_12s_sentence`,
which drives the package through a whole conversion. A count could not see two parts swapping sides.

**§12's own stage did not move, and that is why assertions 1–8 above did not either.** The detection
pass reports what a part *carries*; a family landing changes what a *conversion* draws. The two are
on opposite sides of the intake by design (**Open 14**), and RE-1244 split §12's read from §12's
sentence rather than moving either: the read stays ahead of the intake, and the sentence is written
after LAYOUT for the parts no plan consumed. So this package still produces, through
`ChartRun.Fixture`, exactly what it produced before — eight W4021s and the whole registry at
`unsupported` — and through `rendlio sheets convert` it produces one of the eight.

**Every one of FS-05's fifteen render fixtures has landed beside this package**, each with a golden IR:
`CHT/column-clustered-basic`, `CHT/bar-clustered-negative`, `CHT/axis-autoscale-matrix`,
`CHT/no-cache-detect`, `CHT/line-markers-gaps`, `CHT/series-color-cycle`, `CHT/area-basic`,
`CHT/pie-firstsliceang`, `CHT/scatter-styles` and the six cross-family ones, `CHT/axis-explicit`,
`CHT/category-label-skip`, `CHT/legend-positions`, `CHT/numfmt-sourcelinked`, `CHT/title-legend-text`
and `CHT/unsupported-detect`.

`CHT/unsupported-detect` is this package's render-time counterpart rather than a second copy of it:
where every part here is §12's, that one shows what a *conversion* reports for the constructs this
milestone does not draw — a doughnut beside a drawn column plot (W4002), a stacked bar (W4003), a
plot area with no drawable plot (§12's W4021, nothing painted), a secondary group (W4019) and a
dialect part.
