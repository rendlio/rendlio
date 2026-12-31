# CF/sparkline-unsupported

**Exercises:** FS-04 §9.6's **`unsupported`** status — two references that this engine can see and does not
resolve — with three groups beside them that are drawn as in Excel, so a test can assert that the refusals
are per-sparkline and not per-sheet.

**Registered under:** all three of `F-CF-sparkline-line`, `F-CF-sparkline-column` and
`F-CF-sparkline-winloss` carry this fixture: §9.6 keys the occurrence on the *group's* `@type`.

**Assertions:** `tests/Rendlio.Layout.Tests/SparklineLayerTests.cs`.

## The five groups

One sheet, `Refused`; one source row `A1:F1` = 1 … 6, shared by every group, so the only thing that
differs between two hosts is the thing under test.

| host | group states | §9.6 |
|---|---|---|
| H1 | nothing at all — `xm:f` is `Refused!A1:F1` | **`approximated`**, drawn. The control |
| H2 | `xm:f` is `SparkRange`, a **defined name** | `unsupported` — §9.1's grammar admits one optionally sheet-qualified rectangle and nothing else |
| H3 | `xm:f` is `Absent!A1:F1`, a rectangle on a sheet **this workbook does not hold** | `unsupported` — §9.3's own refusal, and a *different* one: the text is a reference, and it resolves to nothing |
| H4 | `rightToLeft="1"` | `approximated`, drawn: the line falls (FS-04 §9.4) |
| H5 | `type="column" dateAxis="1" minAxisType="custom" manualMin="0"` | `approximated`, and nothing on the page, as in Excel: it asks for dates and names no range of them (FS-04 §9.4). A **column** group, so the occurrence lands under `F-CF-sparkline-column` |

H2's and H3's refusals look alike and are not. `SparkRange` is text §9.1's grammar never accepts;
`Absent!A1:F1` is text it *does* accept, which then names cells no sheet holds. A reader that treated
the second as an empty range would draw an empty sparkline for a reference nothing in the file
supports, which is why §9.3 states it separately.

## What is deliberately NOT here: an `xm:f` that is a function

§9.1's refusal list opens with "a function", and this fixture states none. That is **measured, not an
oversight**: desktop Excel refuses to load a package whose `xm:f` is `SUM(Refused!A1:F1)`, on its own,
with every other group in this file removed — the bisect is
the unpublished oracle-probe record FS-04-sparklines
§7, which also records that every other construct above opens.

A workbook committed under `spec/` declares an expected Excel verdict (FS-00 §11), and the only
declaration available for a file Excel refuses is `refuses-by-design` — a claim about *this fixture's*
intent that would be false here. This fixture is about **Rendlio's** refusal, not Excel's, and a
fixture whose ledger row says the opposite is worse than no fixture. So that arm is pinned by
`SparklineFormulaTests` over the formula text alone, which is where a grammar belongs anyway, and by
the probe record that measured the refusal.

## Excel verdict

**opens.** Probed with `tools/fixture-verdicts -- probe` on the committed bytes against desktop Excel
16.0.20326; Excel opened it without a repair prompt — measured after the function-formula group was
removed, and each remaining group was separately shown to open on its own in the same bisect.
Nothing left in the package is meant to be refused *by Excel*: a defined name, a reference to an
absent sheet, `rightToLeft`, `dateAxis` and `manualMin` are all ordinary markup that Excel loads.

## Against Excel's page

Compared on 31 December 2026 with Excel's own export of these bytes (build 16.0.20625). H1 and H4 are the
same, and H2 and H5 are empty on both pages. H3 is the difference: Excel reads the cells of a sheet that is
not there as errors, which count as zero, and draws a level line through the middle of the cell. Here the
cell stays empty and the report says that the sparkline is not drawn.
