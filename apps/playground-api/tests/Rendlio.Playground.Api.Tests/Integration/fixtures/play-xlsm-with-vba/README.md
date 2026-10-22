# FS-16 §13 fixture `play-xlsm-with-vba`

## What FS-16 §13 says

> | .xlsm containing vbaProject.bin | accepted; report lists VBA feature as `unsupported`; exit 2 path → `done` |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

A macro-enabled workbook carrying `xl/vbaProject.bin`, composed in
`StubCliBinary.MacroWorkbook()`.

**The feature-status expectation is one named constant**, `PlayXlsmWithVbaTests.ExpectedVbaStatus`,
and that is deliberate. FS-16 §13 expects the VBA feature as `unsupported` — which the FS-09 §4 ladder
turns into exit 2 — while FS-09 §3 classifies a VBA project as `skipped`, which would not. That
conflict is `docs/rfc/0001-vba-status-fs16-vs-fs09.md` and CONFORMANCE.md's OPEN-A, and it is not
this suite's to settle. The row follows FS-16's current wording; the day the RFC lands, this is a
one-line edit rather than a search.

What holds whichever way it goes, and what the row is really about for the WORKER, is `done`: a
macro-bearing workbook is converted and the caller gets a document, rather than being refused for
carrying macros. That is asserted separately from the feature status, so the two cannot fail as one.

## Where

`../../EngineOutcomeRows.cs` — `PlayXlsmWithVbaTests`, carrying
`[Trait("Fixture", "play-xlsm-with-vba")]` and `[Trait("Suite", "integration")]`.
