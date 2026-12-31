# IMG/embedded-objects

**Exercises:** FS-01 §4.13, which reads the shapes of a legacy drawing, and FS-03 §14.3, which draws an embedded
object, an ActiveX control or a picture of the old kind; FS-19 §7.3, a formula in a text box.

**Registered under:** `F-PARSE-embedded-objects`, `F-IMG-metafile` (FS-01), `F-LAY-form-control` (FS-03) and
`F-LAY-textbox` (FS-19).

## Sheets

| sheet | holds |
|---|---|
| `Objects` | 23 places, three side by side, each with its name in the cell above: one object, control or picture, and one thing about its box, its picture, its place or whether it prints |
| `Order` | shapes of the drawing part, the stand-ins of two objects among them, and a text box with a formula |

The object behind every place is the same: a workbook with one empty sheet. Nothing opens it.

## Ground truth

Excel 16.0.20625, `en-US`, printed on 2026-12-30, the places and colours read out of its PDF.

- Every fill, line and picture of `Objects` is where ours is, to three quarters of a point, and has the same colour.
- **Otherwise in Excel**, and in our report: `gradient and dashes` has both, `in a group` is drawn, and `check box`
  shows a check box. The metafile of `metafile in a box` and `metafile` is an empty one, so nothing is missing from
  those two here; the report says that it is, because no metafile is opened.
- `not printed`, `hidden`, `shape without a type`, `object without a shape` and `button` are not there in Excel either.
- On `Order` the seven boxes lie over one another in the same order, and `Hidden stand-in` is not there.
- The formula is one line in Excel too, but its fraction has a bar and its letters are Cambria Math.

The tables in `tests/Rendlio.Engine.Tests/EmbeddedObjectsConversionTests.cs` say what comes of each place here. The
same file writes the workbook, and `ImgGoldenTests` the golden:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Engine.Tests -f net10.0 --filter "FullyQualifiedName~EmbeddedObjectsConversionTests.Rewrites|FullyQualifiedName~ImgGoldenTests.Rewrites"
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.
