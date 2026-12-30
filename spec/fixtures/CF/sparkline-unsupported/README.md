# CF/sparkline-unsupported

**Exercises:** FS-04 §9.6's **`unsupported`** status — the three ways a sparkline this engine can see
is one it will not draw — with an ordinary sparkline beside them as the control, so a test can assert
that the refusals are per-sparkline and not per-sheet.

**Registered under:** all three of `F-CF-sparkline-line`, `F-CF-sparkline-column` and
`F-CF-sparkline-winloss` carry this fixture, because §9.6 keys the occurrence on the *group's*
`@type` and the refusals here are spread across two of them.

**Assertions:** `tests/Rendlio.Layout.Tests/SparklineLayerTests.cs`.

## The five groups

One sheet, `Refused`; one source row `A1:F1` = 1 … 6, shared by every group, so the only thing that
differs between two hosts is the thing under test.

| host | group states | §9.6 |
|---|---|---|
| H1 | nothing at all — `xm:f` is `Refused!A1:F1` | **`approximated`**, drawn. The control |
| H2 | `xm:f` is `SparkRange`, a **defined name** | `unsupported` — §9.1's grammar admits one optionally sheet-qualified rectangle and nothing else |
| H3 | `xm:f` is `Absent!A1:F1`, a rectangle on a sheet **this workbook does not hold** | `unsupported` — §9.3's own refusal, and a *different* one: the text is a reference, and it resolves to nothing |
| H4 | `rightToLeft="1"` | `unsupported` — §9.1's unread family, FS-04 Open 37 |
| H5 | `type="column" dateAxis="1" minAxisType="custom" manualMin="0"` | `unsupported` — three unread families at once, Opens 35 and 36, and on a **column** group so the occurrence lands under `F-CF-sparkline-column` |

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
absent sheet, `rightToLeft`, `dateAxis` and `manualMin` are all ordinary markup that Excel loads; what
refuses them is FS-04 §9.1, and that is the point of the fixture.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.997**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.885**. What is missing is the two sparklines this fixture
is about: Excel draws the one from right to left and the one with its own axis, and here both are
reported as not drawn (FS-04 §9.6). With the text the box is 0.957: the letters are Carlito's and not
Calibri's.
