# IMG/embedded-objects

**Exercises:** FS-01 §4.13, which reads the shapes of a legacy drawing, and FS-03 §14.3, which draws an embedded
object, an ActiveX control or a picture of the old kind; FS-03 §14.4, a check box that only the legacy drawing
states; FS-19 §7.3, a formula in a text box.

**Registered under:** `F-PARSE-embedded-objects`, `F-IMG-metafile` (FS-01), `F-LAY-form-control` (FS-03) and
`F-LAY-textbox` (FS-19).

## Sheets

| sheet | holds |
|---|---|
| `Objects` | 23 places, three side by side, each with its name in the cell above: one object, control or picture, and one thing about its box, its picture, its place or whether it prints |
| `Order` | shapes of the drawing part, the stand-ins of two objects among them, and a text box with a formula |
| `Places` | an object in a group, between two shapes; two objects that no legacy shape shows, one with a stand-in and one without, as Apache POI writes them; two legacy shapes with one id; and a text box with a formula of an exponent in an exponent, a number before a fraction, an accent, two rows in brackets and a part that is not shown |

The object behind every place is the same: a workbook with one empty sheet. Nothing opens it.

## Ground truth

Excel 16.0.20625, `en-US`, printed on 2026-12-30, and `Places` on 2026-12-31, the places and colours read out of
its PDF.

- Every fill, line and picture of `Objects` is where ours is, to three quarters of a point, and has the same colour.
- `check box` shows an empty check box in a white box with a black line, there as here (FS-03 §14.4).
- **Otherwise in Excel**, and in our report: `gradient and dashes` has both, and `in a group` is drawn. The metafile
  of `metafile in a box` and `metafile` is an empty one, so nothing is missing from those two here; the report says
  that it is, because no metafile is opened.
- `not printed`, `hidden`, `shape without a type`, `object without a shape` and `button` are not there in Excel either.
- On `Order` the seven boxes lie over one another in the same order, and `Hidden stand-in` is not there.
- On `Places` every box and every picture is where ours is, in the same order: the object of the group over the one
  shape and under the other, and the one without a stand-in above everything.
- The formulas are one line in Excel too, but their fractions have a bar and their letters are Cambria Math.

The tables in `tests/Rendlio.Engine.Tests/EmbeddedObjectsConversionTests.cs` say what comes of each place here. The
same file writes the workbook, and `ImgGoldenTests` the golden:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Engine.Tests -f net10.0 --filter "FullyQualifiedName~EmbeddedObjectsConversionTests.Rewrites|FullyQualifiedName~ImgGoldenTests.Rewrites"
```

## Excel verdict: opens

Observed with `tools/fixture-verdicts probe`; `spec/excel-verdicts.json` names the build.
