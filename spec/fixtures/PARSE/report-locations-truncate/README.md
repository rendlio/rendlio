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

## Expectation — end to end

Parsing has landed (FS-01 §4.3–§4.5 and FS-11 §2.2), so the fixture is read as a workbook.
`tests/Rendlio.Ooxml.Tests/ReportLocationsTruncateFixtureTests.cs` runs the committed bytes
through the parse and off-mode reporting and asserts the emitted report holds:

- one `F-REC-missing-cache` entry, status `skipped`, `count: 25`;
- 20 locations, `Truncate!A1`… **ordinal-ordered** — `A1`, `A10`…`A19`, `A2`, `A20`;
- `locationsTruncated: true`;
- `formulas` = `{ cellsTotal: 25, cachedMissing: 25, recalcMode: "off" }`;
- **one** W6001 for the sheet, quoting the count 25 (FS-11 §2.2 step 4) — not 25 warnings;
- **one** W6002, because this workbook's `calcPr` also carries `@fullCalcOnLoad="1"`
  (FS-11 §2.3 condition 1), and two independent findings are still one warning each;
- exit 1 — §2.2's "this condition alone never raises the exit code above 1", however many
  cells it affects.

The report-level half stays where it was, in
`tests/Rendlio.Report.Tests/LocationsTruncateFixtureTests.cs`: it feeds the same 25 locations
into a `ReportBuilder` directly and validates the serialized output against the published
schema's `maxItems: 20`. That is the schema contract rather than the pipeline's, so it does not
move. No `expected.ir.json`: this fixture's subject is the report, and the IR of 25 empty cells
would pin nothing the truncation assertion does not.
