# IR/zorder-standard

**Exercises:** the FS-08 §5 z-order contract and the complete FS-08 §3.1 op table.
**Feature:** `F-PDF-ir-emit`.
**Owning FS section:** FS-08 §5 (z-order), §3.1 (op table), §6 (canonical serialization).

## Intent

One A4 page whose ops walk the z-order producers must append in, layer by layer:

| # | FS-08 §5 layer | ops in this fixture |
|---|---|---|
| 1 | page background | `fillRect` over the full page, `#ffffffff` — explicit, never assumed |
| 2 | printed gridlines | two `line` ops, 0.5 pt, `#d0d7deff` |
| 3 | cell fills, row-major | two `fillRect` ops, `#fff2ccff` |
| 4 | CF fills / data bars | one `fillRect` data bar over the cell fill |
| 5 | borders | two `line` ops, 1 pt, `#000000ff` |
| 6 | cell content + CF icons | one `text` run ("Total"), then one `fillPath` triangle icon |
| 7 | images, then charts | `save` → `clipRect` → `image` → `restore`, then a dashed `strokePath` chart series |
| 8 | headers/footers | one `text` run ("Page 1") in the 700-weight face |

It is also the op-table coverage fixture: all nine IR 1.0 ops appear, and the `strokePath` carries
every optional field (`dash`, `cap: "round"`, `join: "bevel"`) while the `line` ops carry none — so
the golden pins both halves of the FS-08 §6 optional-field rule.

## Files

| file | role |
|---|---|
| `expected.ir.json` | the golden. Generated once by the canonical serializer, then **reviewed line by line against FS-08 §6** before being committed; the op order and every value in it are asserted independently by the tests below, so a serializer regression cannot hide in it. |

There is **no `input.xlsx`**: the input of an IR fixture is an IR document, and at PR-1 no producer
exists that can turn a workbook into IR. See FS-08 OPEN-3.

## Provenance of the values

- Page size is A4 (210 × 297 mm) unrounded — `595.2755905511811 × 841.8897637795275` pt — so the
  golden also pins 1e-4 rounding on page sides (`595.2756`, `841.8898`).
- Geometry, colors and glyph metrics are synthetic but plausible: nothing was measured from Excel,
  and nothing here asserts fidelity. No shaping ran; the glyph ids and advances are invented.
- `fonts[*].sourceSha256` are the SHA-256 of the ASCII strings `Carlito-Regular` and `Carlito-Bold`
  — placeholders that are distinct and reproducible (`printf 'Carlito-Regular' | sha256sum`), because
  no font file is involved.
- `images[0]` is a **real** 69-byte 1 × 1 truecolor PNG (mid-grey), and `images[0].sha256` is the
  actual digest of those bytes, so a consumer that decodes the image gets a valid image.
- `engineVersion` is pinned to `0.0.0` so the golden does not churn on every release (FS-08 OPEN-4).

## Assertions

`tests/Rendlio.Ir.Tests`:

- `IrGoldenFixtureTests.ZOrderStandard_SerializesToItsGolden` — the built document serializes to
  these exact bytes.
- `IrGoldenFixtureTests.ZOrderStandard_OpOrderFollowsTheZOrderContract` — the op sequence read back
  from the golden equals the FS-08 §5 order above, op by op.
- `IrGoldenFixtureTests.ZOrderStandard_CoversEveryOpOfTheTable` — all nine ops of FS-08 §3.1 occur.
- `IrGoldenFixtureTests.ZOrderStandard_ImageBytesAreTheCommittedPixels` — the base64 decodes to the
  PNG and its digest matches `images[0].sha256`.
- `IrGoldenFixtureTests.Golden_IsItsOwnCanonicalForm` / `Golden_PassesValidation`.
- `IrJsonRoundTripTests.Read_PreservesEveryFieldOfTheZOrderFixture` — including `cap`, `join`,
  `dash` and the cubic path arguments.
