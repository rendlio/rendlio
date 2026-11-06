# STY/gradient-m1

**Exercises:** FS-01 §6.5 — `gradientFill` parsed in full, and painted at M1 as the midpoint
solid with `W2004`.

**Registered under:** `F-STY-fills-gradient` (FS-01 — "gradient fills (banded)", milestone M4).
The feature id is M4 because *banded* rendering is M4; the M1 midpoint is reported under the same
id with status `approximated`, so one construct stays on one id and the two readings are told
apart by status.

## Intent

One workbook, one sheet, **7 `gradientFill` records** after the two conventional pattern fills,
one `cellXfs` entry and one cell each. Two claims are being pinned:

1. **The full gradient survives the parse.** §6.5 asks for `@type`, `@degree`,
   `@left/@right/@top/@bottom` and every `stop` (`@position` + resolved colour). None of it is
   read at M1 — the midpoint needs no geometry — and all of it must be in the model anyway, so
   the M4 banding front never has to re-read `styles.xml`.
2. **The M1 colour.** §6.5: "render solid using the sRGB linear interpolation of the two stops
   surrounding position 0.5". Every record is one `approximated` occurrence with one `W2004`.

## Layout and expectations (independently computed)

Fills 0 and 1 are the bare `none` and `gray125` every Excel-written workbook opens with, and
**no `cellXfs` entry names either of them** — the seven cells name fills 2–8. That makes this
fixture the end-to-end pin for FS-01 **OPEN-29 (k)**: a `fills` slot no format can select paints
nothing, so it is not an occurrence, and the `gray125` at `fillId` 1 — a pattern §6.5 *does*
approximate — raises **no `W2003` at all**. Reporting per table slot instead would put an
`approximated` deviation and exit 1 on every faithful conversion of a real workbook, since 15 of
the 16 workbooks under `spec/fixtures` carry exactly this shape.

Fill 0 is the other half of (k), visible side by side: `cellStyleXfs[0]` names it and nothing
else does, and a named-style reference *is* enough to make a slot selectable — so fill 0 reports
`rendered` and is the only `F-STY-fills-pattern` entry in the whole part.

| fillId | cell | `gradientFill` | stops (document order) | expected M1 colour | why |
|---|---|---|---|---|---|
| 2 | A1 | *no attributes at all* | 0 → `0000FF`, 1 → `FFFF00` | `808080` | §6.5's `linear` default for an absent `@type`; interpolation at t = 0.5 |
| 3 | A2 | `type="linear" degree="90"` | 0 → `112233`, **0.5 → `44AA66`**, 1 → `998877` | `44AA66` | a stop sitting exactly on 0.5 is the answer outright, not an interpolation of itself |
| 4 | A3 | `type="path" left="0.25" right="0.5" top="0.75" bottom="0.125"` | 0.25 → `102030`, 0.75 → `90B0D0` | `506880` | `path` is parsed and reported like `linear` at M1; all four insets are kept |
| 5 | A4 | `type="linear"` | 0 → `FF0000`, 0.25 → `00FF00` | `00FF00` | every stop is strictly below 0.5, so the nearest end stop is the whole colour |
| 6 | A5 | `type="linear"` | 0.625 → `0000FF`, 1 → `FFFFFF` | `0000FF` | every stop is at or above 0.5, same rule from the other side |
| 7 | A6 | `type="linear"` | **0.875 → `FF00FF`, then 0.125 → `00FFFF`** | `8080FF` | stops written in descending order must give the same colour as ascending — §6.5 declares no order for the children |
| 8 | A7 | `type="linear"` | *none* | *no fill* | a gradient with no usable stop names no colour (**OPEN-29**) |

Worked example, fill 7 — sorted ascending the stops are 0.125 → `00FFFF` and 0.875 → `FF00FF`,
so `t = (0.5 − 0.125) / (0.875 − 0.125) = 0.375 / 0.75 = 0.5`:

```
R = round(  0 + (255 −   0)×0.5) = round(127.5) = 128 = 0x80
G = round(255 + (  0 − 255)×0.5) = round(127.5) = 128 = 0x80
B = round(255 + (255 − 255)×0.5) = 255                = 0xFF
```

**Every stop position is a multiple of 1/8, deliberately.** A position like `0.1` is not exactly
representable as a `double`, so `(0.5 − 0.1) / (0.9 − 0.1)` evaluates to `0.49999999999999994`
and a channel that should land on `127.5` lands just below it — the fixture would then be pinning
a rounding artefact of its own positions instead of §6.5's rule. With dyadic positions the
interpolation fraction is exact and a tie is a real tie. The two `127.5` channels above are
exactly that: they distinguish "half away from zero" from truncation.

## Assertions

1. `StyleTable.Fills` has 9 entries; 0 and 1 are `Fill.Pattern`, 2–8 are `Fill.Gradient`, in
   document order.
2. Each gradient's `Type`, `Degree`, `Left`, `Right`, `Top` and `Bottom` are exactly the values
   the table's third column declares, and `0` for every attribute a row omits.
3. Each gradient's `Stops` are the row's stops **in document order** (fill 7 keeps `0.875` first),
   with each colour resolved to opaque sRGB.
4. Each gradient's `M1Solid` is the row's expected colour, byte-exact, alpha `FF`; fill 8's is
   `null`.
5. `W2004` fires exactly **7** times — once per `gradientFill`, including the one with no stops,
   because the file asked for a gradient and M1 renders none either way.
6. `F-STY-fills-gradient` records 7 `approximated` occurrences and **no** `rendered` one.
7. `W2003` fires **not at all**, and `F-STY-fills-pattern` records exactly one `rendered`
   occurrence (fill 0, `none`, reachable through `cellStyleXfs[0]`) and no `approximated` one —
   fill 1's `gray125` is a slot nothing can select (**OPEN-29 (k)**).
8. No `W2002` and no `W2010`: every stop colour is a literal `@rgb`, every `@type` is one of the
   two spellings, and every numeric attribute is a readable `xsd:double`.

## Provenance

Hand-authored OPC package, generated by `StyleFixtures.BuildGradientM1` in
`tests/Rendlio.Ooxml.Tests` (regenerate with
`RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration`).
Six parts: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/styles.xml`, `xl/worksheets/sheet1.xml`. Zip entries are
written in a fixed order with every entry timestamped 1980-01-01, so repacking twice yields an
identical SHA-256. The committed bytes hash to
`cbcab17daf545df5ccdedfe9d05989ee2bb7f5268bca56bef07b82456c827eac`, and `FillFixtureTests`
asserts both that hash and that the committed bytes are byte-identical to what the generator
produces.

**Not produced by Excel**, and it does not need to be: every value asserted here is arithmetic
FS-01 §6.5 states, not behaviour that had to be measured. What §6.5 does *not* state — the
ordering of the `stop` children, which stop wins when one sits exactly on 0.5, what a gradient
with no usable stop paints, and the defaults for the five numeric attributes — is **OPEN-29**,
whose implemented readings rows 3, 5, 6, 7 and 8 above are exactly the fixtures for.

**Desktop Excel opens it.** Probed on Excel **16.0.20326** and recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json), pinned to the SHA-256 above: this is an
ordinary valid workbook and nothing in it is meant to be refused, so a repair prompt from it would be
a defect in the fixture rather than the fixture working. `spec/fixtures/README.md` §1 explains why
that expectation is declared here rather than assumed.


## Not exercised here

The 32-band rendering (§6.5's M4 rule, and FS-08 §3.2's ≤32-strip banding budget) has no
fixture yet: at M1 there is nothing to render it into. When it lands it extends this directory
rather than replacing it — the seven records already carry every input it needs.
