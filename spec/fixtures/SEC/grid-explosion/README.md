# SEC/grid-explosion

**Exercises:** FS-12 §5 — the workbook grid-entry cap (`RENDLIO_MAX_GRID_ENTRIES`, default 10,000,000),
spent by FS-03 §6.3's pagination before a sheet's first grid is built. Threat **T18** (grid explosion).

**Registered under:** `F-SEC-limits` (FS-12 — "quantitative resource-limit registry").

**Expected outcome:** **W8114** at `error` severity, `result.status = "resource-limit"`, **exit 4**, no
output. The refusal is asserted against the real parse of the real package and the real layout engine;
see *Enforcement* below for the half that still waits on the CLI.

**Generated, not committed.** FS-12 §Fixtures marks this row "(generated)", and the hostility is two
parameters — one attribute and one reference repeated 2,500 times — which `gen.json` puts in front of
a reader. See *Why generated* below.

## Intent

A structurally sound OPC package whose only worksheet holds **one cell** and states
`sheetFormatPr/@zeroHeight="1"`, with a sheet-scoped `_xlnm.Print_Area` that is a **union of 2,500
full-height areas** — the same whole column, listed 2,500 times:

```xml
<sheetFormatPr defaultRowHeight="15" zeroHeight="1"/>
…
<definedNames>
  <definedName name="_xlnm.Print_Area" localSheetId="0">Sheet1!$A:$A,Sheet1!$A:$A,…</definedName>
</definedNames>
```

Three FS-03 rules make it hostile, and none of them is wrong on its own:

- §4.1: a print area "may be a comma-separated union", "each range is paginated separately, in the
  order listed", and "explicit print areas are not trimmed". FS-01 §4.6 reads `$A:$A` as rows 1 to
  1,048,576 of column A.
- §3.1: with `zeroHeight="1"`, "rows without an explicit `row` entry have height 0". Row 1 is stated
  (the cell), so it is 15 pt; rows 2–1,048,576 are not, so each is 0 pt.
- §6.3 step 1 paginates "including width-0 (hidden) columns, which simply add 0", and rows the same
  way: `used + 0 > avail` is never true, so the band never closes. One column is one strip. **Each
  member is exactly one page.**

The grid behind that one page is not one record. §2 and §3 materialise one `RowMetric` per row and
one `ColMetric` per column of the area (§13's `SheetGrid` is two lists), so a member costs 1,048,577
heap records and as many `F-LAY-row-hidden` report calls — and the union asks for that 2,500 times:

| quantity | value | why |
|---|---|---|
| members in the union | 2,500 | `Sheet1!$A:$A,` is 13 characters; 2,500 of them are 32,499 characters, under `RENDLIO_MAX_STRING_LENGTH`'s 32,767 — the one cap the name's text is subject to, and so the one thing that bounds a union's member count |
| rows per member | 1,048,576 | `$A:$A` is a column range: FS-01 §4.6 reads it as rows 1 to 1,048,576 |
| columns per member | 1 | column A |
| grid entries per member | 1,048,577 | one `RowMetric` per row plus one `ColMetric` per column |
| pages per member | 1 | row 1 is 15 pt and every other row is 0 pt, so §6.3 cuts one band; one column is one strip |
| **pages in total** | **2,500** | under `RENDLIO_MAX_PAGES`'s 10,000 — the page cap never fires |
| **grid entries in total** | **2,621,442,500** | 2,500 × 1,048,577; past `int.MaxValue`, and refused at 10,000,000 |

At the forty-odd bytes a `RowMetric` occupies, the union is on the order of 100 GB of records, all of
one sheet and therefore all retained at once (`SheetPages` holds every area's grid of a sheet until
that sheet's pages are built) — asked of a file of a few kilobytes. Nothing else in FS-12 §5 sees it:
`RENDLIO_MAX_PAGES` counts 2,500, `RENDLIO_MAX_CELLS` counts one, `RENDLIO_MAX_MEMORY` is unset by
default and not consulted inside the layout stage, and `RENDLIO_TIMEOUT` reaches it only as §8's
process-termination backstop, by which time tens of gigabytes are committed. That is the whole threat,
and it is T17's shape reached by a different door: a tiny file asking for an enormous amount of work,
with the cap that closed T17's door standing open.

**The row height is the file's.** `defaultRowHeight="15"` is stated so that a member's page count is
derived from the workbook and FS-03's own defaults, not from a font metric. **No `cols`, no
`pageSetup`, no `dimension`:** the column width is §2.3's default, the paper is §5.1's default, and
FS-01 §3 ignores `dimension` anyway. Everything else — five declared parts, `Stored` throughout (like
every generated fixture, so the bytes are a function of their content and not of the runtime that
packed them), depth-5 XML — is ordinary. A workbook hostile in a second way would be refused for the
other reason, and the assertion would be about the wrong guard. In particular the union is sized to
stay **under** the page cap, because the page cap is the guard this workbook walks past.

## Why generated

At under 40 KB this input would fit in the tree. Two reasons it is generated anyway, both of them
`SEC/page-explosion`'s:

1. **FS-12 §Fixtures marks the row "(generated)".** The FS text is the requirement.
2. **The hostility *is* the parameters.** `zeroHeight="1"` and `Sheet1!$A:$A` × 2,500 are the
   fixture — a reader checks one attribute and one count against FS-03 §3.1 and §4.1, which is what
   `gen.json` puts in front of them. A committed workbook would bury the attribute and a 32 KB defined
   name inside a ZIP container and freeze them there, and would also owe `spec/excel-verdicts.json` a
   row probed against a real Excel (`spec/fixtures/README.md` §3), which a fixture whose subject is an
   allocation count has no use for.

## Provenance

Generated by `tests/Rendlio.Layout.Tests/GridExplosionFixture.cs` over `tests/Rendlio.Harness/ZipBuilder.cs`
(`BuildStored`, fixed 1980-01-01 entry timestamps). It lives beside the layout tests rather than in
`Rendlio.Harness.HostileFileFactory` because the refusal it exists to assert is reachable only from the
assembly that can drive the layout stage — the split `SEC/page-explosion` and `spec/fixtures/CF/cap-*`
make. The parameters come from `gen.json`, which `GridExplosionFixtureTests` pins to the generator's
constants and to `ResourceLimitRegistry` — neither can move without the other.

Nothing writes this fixture into the tree. Rebuild the bytes to look at them:

```
dotnet test tests/Rendlio.Layout.Tests --filter FullyQualifiedName~GridExplosionFixtureTests
```

## Assertions

`tests/Rendlio.Layout.Tests/GridExplosionFixtureTests.cs`:

- `The_fixture_directory_carries_the_generated_shape` — `README.md` + `gen.json`, and no `input.xlsx`.
- `The_gen_json_describes_the_fixture_the_generator_writes` — `gen.json`'s generator, limit, warning
  code, parameters and abort contract against `ResourceLimitRegistry`, `SecurityWarnings` and the
  generator's own constants; the member's extent is ECMA-376's (`CellRef.MaxRow`); and the union's text
  fits `RENDLIO_MAX_STRING_LENGTH`.
- `The_generated_workbook_parses_clean_and_its_print_area_is_the_union` — through the real FS-01 front
  and the real FS-12 guards: no warning of any severity, one cell, `zeroHeight` read, and the defined
  name resolved to 2,500 column ranges from `A1` to `A1048576`. Hostile in exactly one way.
- `One_member_alone_is_one_page_so_the_page_cap_admits_the_whole_union` — the premise, measured: the
  parsed workbook with the union cut to its first member lays out to **one page** with 1,048,575
  hidden rows behind it, so 2,500 members are inside `RENDLIO_MAX_PAGES`.
- `The_fixture_is_refused_with_W8114_at_exit_4_before_a_grid_exists` — the trip itself, through
  `LayoutEngine` at the published cap: `ResourceLimitException` with `LimitKind.GridEntries`, **W8114**
  at error severity, `resource-limit`, exit 4, and a message quoting **2,621,442,500** — derived in the
  test from the generator's constants, not read back from the engine — the 10,000,000 cap and
  `RENDLIO_MAX_GRID_ENTRIES` (§10.4). And *when* it stopped: FS-03 §4's `F-LAY-print-area` occurrence is
  on the record 2,500 times and §3's `F-LAY-row-hidden` and §6's `F-LAY-pagination` / `F-LAY-page-order`
  are not, so the union was decided and no grid of it was ever built.
- `The_report_an_operator_reads_names_the_code_the_count_and_the_knob` — the fault recorded into a
  report and serialised: `"code": "W8114"`, `"status": "resource-limit"`, `"exitCode": 4`, the message.
- `A_raised_cap_the_fixture_still_breaches_is_the_cap_the_message_names` — the override path: the meter
  reads the record the engine was built over.
- `The_generator_is_deterministic_small_and_packs_stored` — the same bytes twice, under 64 kilobytes,
  every entry stored.
- `FS_12_and_FS_03_publish_the_row_this_fixture_exercises` — the T18 row, the registry row, the W8114
  row, this fixture's row, and the pointers in FS-03 §4.1 and §6.3.

`tests/Rendlio.Layout.Tests/GridCapTests.cs` drives the same cap over hand-built models — the one-page,
million-record premise; the union refused before any grid; the charge being the sheet's whole sum, so a
three-member union against a two-member cap builds nothing; a workbook total across sheets; exactly at
the cap accepted; title bands charged because the grid is built over them; a sheet that breaches both
caps refused for its grid first; hidden sheets and chartsheets spending nothing — and
`GridBudgetTests.cs` the budget on its own, including the 2.6 × 10⁹ sum the arithmetic must not
overflow.

## Enforcement — owned by FS-03, and landed

FS-12 owns the *limit* (§5) and the *fixture*; the call site that charges a sheet's print areas
against the workbook total and throws `ResourceLimitException` belongs to FS-03 §6.3's pagination pass.
**It exists now** — `GridBudget`, created once per `LayoutEngine.Layout` call and spent by
`SheetPaginator` the moment §4 has decided a sheet's rectangles and §6.1 its titles, **before the
sheet's first grid is built** and with the whole sheet's sum at once. That ordering is what makes the
refusal free: this workbook's 2,500 members are refused as one number computed from 2,500 rectangles,
and not one `RowMetric` is allocated. The test finishes in milliseconds where the allocation it refuses
is on the order of 100 GB.

Why per sheet rather than per area, which is how the page cap is charged: an area's page count is
known only once §6.3 has cut it, but every area's grid range is known before any is built, and the
retention that makes this a memory bound is per sheet. A per-area charge would have built nine
full-height grids of this workbook — half a gigabyte — before refusing the tenth.

The layout stage is not yet wired into FS-10's convert path, so FS-12 §10's *output* half — no output
file and no `.rendlio-partial` — cannot be asserted end to end from any assembly yet. It is written out
below rather than silently dropped; the exception is the same `ResourceLimitException` every parse-time
cap throws, and `OutputProtocol.Run` already turns that into the report entry and the exit code.

## Expectation once the pipeline lands

The fixture becomes end-to-end: build the workbook at test run, convert it, assert W8114, exit 4,
`result.status = "resource-limit"`, and an output directory holding neither the document nor a
`.rendlio-partial`. The number the report quotes stays 2,621,442,500 for as long as FS-01 §4.2's
addressable sheet has 1,048,576 rows and the generator lists 2,500 members; the test derives it from
those two constants so a change to either moves the expectation and the README together.
