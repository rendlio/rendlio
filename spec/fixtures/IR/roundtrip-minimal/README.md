# IR/roundtrip-minimal

**Exercises:** the canonical IR serializer — FS-08 §6.
**Feature:** `F-PDF-ir-emit`.
**Owning FS section:** FS-08 §6 (canonical serialization), §7 (validation).

## Intent

The smallest complete IR document: one page, one `fillRect`, one `text` run with one font and no
images. It is the canonicalization oracle — every rule of FS-08 §6 that can be shown with two ops is
shown here:

| Rule (FS-08 §6) | Where you see it |
|---|---|
| 2-space indent, LF endings, one trailing LF, no BOM | the whole file |
| key order = the order FS-08 §3 / §3.1 declare | `irVersion, meta, fonts, images, pages`; `fontId, sizePt, rgba, xPt, yBaselinePt, dir, unicode, glyphs` |
| point values rounded to 1e-4 | `advPt: 6.4172` (producer value `6.41723456`) |
| shortest round-trip, integral values bare | `widthPt: 200`, `sizePt: 11` |
| `-0` normalized to `0` | last glyph's `dyPt: 0` (producer value `-0.00001`) |
| colors as lowercase `#rrggbbaa` | `#ffffffff`, `#000000ff` |
| empty arrays inline | `"images": []` |
| nullable `title` written explicitly | `"title": null` |

## Files

| file | role |
|---|---|
| `expected.ir.json` | the golden. **Hand-authored from FS-08 §6**, not captured from the serializer — that is what makes it an oracle. |
| `input.noncanonical.ir.json` | the same document written non-canonically: members reordered, 4-space indent, single-line objects, uppercase color hex, unrounded doubles, `title` omitted. Reading it and writing it back must produce `expected.ir.json` byte for byte. |

There is **no `input.xlsx`**: the input of an IR fixture is an IR document, and at PR-1 no producer
exists that can turn a workbook into IR (FS-08's golden-file oracle deliberately lands before any
layout code). See FS-08 OPEN-3 for the registry/tooling consequence.

## Provenance of the values

Nothing here was measured from Excel, and nothing here needs to be — the fixture is about
serialization, not fidelity. Every value is synthetic, and the ones that look like measurements are
not:

- `meta.sourceSha256` and `fonts[0].sourceSha256` are the SHA-256 of the **empty** byte string
  (`e3b0c442…b855`) because this fixture has neither a workbook nor a font file. Reproduce with
  `printf '' | sha256sum`.
- The glyph ids and advances are plausible-looking but invented: no shaping ran. Do not treat them
  as Carlito metrics.
- `engineVersion` is pinned to `0.0.0` so the golden does not churn on every release (FS-08 OPEN-4).

## Assertions

`tests/Rendlio.Ir.Tests`:

- `IrGoldenFixtureTests.RoundtripMinimal_SerializesToItsGolden` — the built document serializes to
  these exact bytes.
- `IrGoldenFixtureTests.Golden_IsItsOwnCanonicalForm` — read → write reproduces the file.
- `IrGoldenFixtureTests.Golden_PassesValidation` — `IrValidator` reports nothing.
- `IrJsonRoundTripTests.NonCanonicalFixtureInput_CanonicalizesToTheGolden` — the non-canonical form
  canonicalizes to the golden.
- `IrCanonicalJsonTests.Write_TwoSerializationsOfTheSameDocument_AreByteIdentical` — the acceptance
  criterion of this fixture (two serializations are byte-identical).
