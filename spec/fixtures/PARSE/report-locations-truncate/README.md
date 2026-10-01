# PARSE/report-locations-truncate

**Exercises:** FS-09 §2 and §6 — a feature entry caps its `locations` array at 20 and sets
`locationsTruncated`, while `count` keeps counting every occurrence.

**Registered under:** `F-PARSE-report-emit` (FS-09 — "report emitted for every run").

## Intent

One workbook, one sheet (`Truncate`), 25 occurrences of a single feature at 25 distinct
locations — five more than the cap. A correct report says `count: 25`,
`locations.length: 20`, `locationsTruncated: true`. Getting this wrong is a quiet honesty
bug: a report that silently dropped the count would understate how much of the workbook was
affected, which is exactly what FS-09 exists to prevent.

## Provenance

Hand-authored OPC package (not produced by Excel), built by the script recorded in the PR
that added this fixture. Five parts: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`. Cells `A1:A25` each carry
`<f>ROW()*2</f>` with **no** cached `<v>` — the FS-11 `F-REC-missing-cache` construct, chosen
because its treatment is specified (formula cell without a cached result renders empty,
status `skipped`) rather than inferred. Zip entries use a fixed 1980-01-01 timestamp so the
bytes are reproducible.

## Expectation at this milestone

The parser does not exist yet (FS-01 / PR-3), so the executable expectation is the
report-level one, in
`tests/Rendlio.Report.Tests/LocationsTruncateFixtureTests.cs`: 25 occurrences recorded
through `ReportBuilder` against the 25 locations this workbook declares, asserted against
the numbers above and against the published schema's `maxItems: 20`.

## Expectation once parsing lands

Flip to end-to-end: run the workbook through `convert`/`diagnose` and assert the emitted
report contains one `F-REC-missing-cache` entry with `count: 25`, 20 locations
(`Truncate!A1`…, ordinal-ordered) and `locationsTruncated: true`. Add `expected.ir.json` at
that point if the IR is also worth pinning here; the truncation assertion stays report-level
either way.
