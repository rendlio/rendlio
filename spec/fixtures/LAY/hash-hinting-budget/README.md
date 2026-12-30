# LAY/hash-hinting-budget: a column Excel fitted to its dates

**Exercises:** FS-03 **§8.1**, over FS-02 §17 rule 4.

**Registered under:** `F-NUM-hash-fill` (FS-02).

**Expectations are targeted assertions, not a golden** (FS-03 §Fixtures marks the row *(assertions)*).

## Provenance: these bytes are `CHT/date-axis`'s, copied

`spec/fixtures/LAY/hash-hinting-budget/input.xlsx` and `spec/fixtures/CHT/date-axis/input.xlsx` are
**byte-for-byte the same file** — both hash to
`6ac449f4cc0977ef5d2483e5ba48c8afb5e147febb42af2f272ce929ae40fa83`, and `spec/excel-verdicts.json`
carries a row for each pointing at that one hash. The original was **authored by desktop Excel**
through its own object model and saved by Excel, by `tools/oracle-probe/fs05-charts.ps1 -Verb m4`,
Excel 16.0.20326.20144, 2026-11-29 (RE-1163).

**Copied rather than re-authored, deliberately.** What FS-03 §8.1 needs from this workbook is the one
thing no generator in this repository can produce: a `cols/col` width **Excel itself chose** by
AutoFit, written with `@bestFit="1"`. Re-packing the package — through the harness's `ZipBuilder`,
through a trimmed-down copy, through anything but Excel — would replace that width with one this
project computed, and the fixture would then be measuring its own arithmetic against itself. Copying
the bytes also means no second Excel observation is claimed for them: the probe that settled the
`CHT/date-axis` row is a probe of exactly these bytes.

**Do not re-pack this file**, for the same reason `CHT/date-axis`'s README gives, and do not "fix"
the duplication by making one of the two a link: a fixture directory is the unit FS-03's Fixtures
table and `LayGoldenTests` enumerate.

## Intent

Three sheets — `gap-days`, `gap-days-auto`, `months` — each with a `Date` column Excel auto-fitted to
its six `yyyy\-mm\-dd` cells:

```xml
<cols><col min="1" max="1" width="10.07421875" bestFit="1" customWidth="1"/></cols>
```

Excel fits a column so that its widest number just prints. So all eighteen dates print here, and an engine whose
columns or whose text come out a pixel or two away from Excel's shows `##########` instead. This one did, until
its columns were measured on paper; the name of the directory is that of the rule that helped out meanwhile.

## Assertions

`tests/Rendlio.Layout.Tests/NumberRoomTests.cs`, `A_column_Excel_fitted_to_its_dates_shows_them`: every one of
the eighteen dates is on the page and there is no `#`.

## Both verbs

These are `CHT/date-axis`'s bytes, and the two verbs part over them as that fixture's README states:
`rendlio sheets diagnose` answers **exit 2** where a conversion answers **exit 1** (FS-09 §5). The conversion
draws the three line charts, with the date axis as a category axis (W4017). A diagnose lays nothing out, so each
chart keeps **W4021** and FS-05 §12's constructs are reported `unsupported`, three times each.

`tests/Rendlio.Engine.Tests/DiagnoseConvertRungTests.cs` holds the difference.
