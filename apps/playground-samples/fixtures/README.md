# Public sample workbooks

The three inputs the FS-16 §3.3 gallery is built from. Each one exists to show **one thing** a
visitor can recognise, and each gallery title is a claim about its workbook — so those claims are
asserted by `FixtureIntegrityTests`, not merely described here. A fixture that rots into something
else keeps the pipeline green while the gallery shows something different, and that suite is what
stops it.

**Every one of these is ours.** Authored from the recipe below, with no clock, no random source and
no capture from a real Excel install: no third-party document, no corpus file, and nothing that could
not be published to a public-read container. The corpus is not redistributable and lives outside this
repository (FS-13), so **no corpus file is ever a sample** — that is a licensing constraint on the
gallery, not only a testing one.

These live outside `spec/fixtures/`, deliberately: `spec/` is engine surface and M1-only
(`apps/README.md`, rule 1). They are therefore **not** part of the engine's fixture taxonomy, need no
`spec/excel-verdicts.json` row, and are not swept by `tools/fixture-verdicts` (whose census walks
`spec/` only). Same reasoning as `apps/cli-conformance/fixtures/`.

| File | Gallery id | Title | The property the title depends on |
|---|---|---|---|
| `invoice-3p.xlsx` | `invoice-3p` | Invoice (3 pages) | forty line items and **two full-width manual row breaks** (`rowBreaks`, `man="1"`), so the page count is a property of the workbook rather than of one renderer's row-height arithmetic |
| `budget-charts.xlsx` | `budget-charts` | Budget with charts | a **real DrawingML chart part** (`xl/charts/chart1.xml`) with two series, anchored on the sheet through `xl/drawings/drawing1.xml` |
| `timesheet-wide.xlsx` | `timesheet-wide` | Wide timesheet | **fourteen columns** and a `pageSetup` that is `orientation="landscape"` with `fitToWidth="1"` |

None of the three carries `xl/vbaProject.bin`: a public sample ships no executable content, and a
macro part would also put the conversion on the FS-09 unsupported ladder (exit 2), which the
generator refuses.

## Reproducing them

The recipe is code, not prose — `SampleWorkbooks` in
`../src/Rendlio.Playground.Samples/SampleWorkbooks.cs` — and it is a verb you can run:

```bash
dotnet run --project apps/playground-samples/src/Rendlio.Playground.Samples -- fixtures
```

Each package holds a minimal but genuinely valid SpreadsheetML part set, written in this order:
`[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`, `xl/_rels/workbook.xml.rels`,
`xl/worksheets/sheet1.xml`, then — for the chart sample only —
`xl/worksheets/_rels/sheet1.xml.rels`, `xl/drawings/drawing1.xml`,
`xl/drawings/_rels/drawing1.xml.rels`, `xl/charts/chart1.xml`, and finally `xl/styles.xml` and
`xl/sharedStrings.xml`. Every entry is written at `CompressionLevel.Optimal` with
`LastWriteTime = 2026-08-27T00:00:00Z`: a ZIP's local header carries an MS-DOS timestamp, so a
package built from the current time differs byte-for-byte on every build and its `input.sha256` in
the report differs with it.

`docProps` is deliberately absent. Excel writes it, nothing requires it, and its `dcterms:created`
would be a clock in a fixture whose whole value is that it does not change.

**What "reproducible" is asserted to mean.** `FixtureIntegrityTests` rebuilds each package and
compares it to the committed file **entry by entry** — the same parts, in the same order, with the
same bytes and the same timestamp. It deliberately does not compare the whole file byte-for-byte:
the compressed stream is the runtime's deflate implementation, which is free to retune between .NET
versions, and a red row there would say nothing about the workbooks.

## Validity

These are checked structurally, and the bar is stated rather than implied: every part parses as XML,
every part is covered by a content type, every relationship resolves to a part that is in the
package, and `sharedStrings.xml` carries ECMA-376's two counts with their two meanings — `count` is
the number of string-cell **references**, `uniqueCount` the number of `si` entries. They are equal
only in a workbook that uses every string once (`budget-charts` is one), which is why the suite also
asserts that some workbook in the set distinguishes them: otherwise writing a single number into
both attributes would satisfy every row. That is what can be asserted without Excel — this project renders `.xlsx` without one, on
purpose — and it is what the assertions in `FixtureIntegrityTests` say. Anything beyond it (that
Excel opens the file, that it looks a particular way) is not claimed here and is not asserted
anywhere in this lane.
