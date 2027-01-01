# LAY/unknown-preset

**Exercises:** FS-19 §2.1, a shape whose `a:prstGeom/@prst` is no name of `ST_ShapeType`.

**Registered under:** `F-LAY-shape-geometry-other`, `F-LAY-shape` and `F-LAY-textbox` (FS-19).

## Provenance

`python tools/oracle-probe/fs19-looks.py author <dir>` writes the workbook: 4 100 bytes, SHA-256
`1838cb9881c2ef9295e1c43c2f49143be4f57d546a2606ca214456ae2149a992`. Excel did not save it, and does not open it.

## The workbook

One sheet, `Unknown`, with two shapes: `No such preset`, whose preset is `noSuchShape`, with the text "Its text", and
`Rectangle`, a `rect`.

## Assertions

`tests/Rendlio.Layout.Tests/ShapeRenderFixtureTests.cs`: the text is printed and the rectangle is drawn, and nothing else is.
`tests/Rendlio.Engine.Tests/WorkbookInspectionTests.cs` and `tests/Rendlio.Cli.Tests/CliShapeGradingTests.cs`: both verbs report
the shape, with the name in the entry and in **W4201**.

## Expectation

`F-LAY-shape-geometry-other` and `F-LAY-shape` `unsupported` for the first shape, `F-LAY-textbox` `rendered`; `F-LAY-shape`
`rendered` for the second. Exit **2**.

## Excel verdict

`refuses-by-design`. `@prst` is an enumeration, and Excel 16.0.20625 does not open a workbook with a name it does not have
("Open method of Workbooks class failed", 2026-12-31). There is no page of Excel's to compare with: what Rendlio does with
the rest of such a file is its own decision, and the report says what is left out.
