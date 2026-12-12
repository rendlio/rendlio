# STY/pattern-fills-all

**Exercises:** FS-01 §6.5 — all 19 `ST_PatternType` values, the M1 coverage blend, and the
`W2003` count that follows from it.

**Registered under:** `F-STY-fills-pattern` (FS-01 — "pattern fills — coverage blend").

## Intent

One workbook, one sheet, **19 `fills/fill` records — one per `ST_PatternType` value — and one
`cellXfs` entry and one cell each**, so no cell shares a fill record with another and a wrong
blend is attributable to exactly one patternType.

The one `cellXfs` entry per fill is load-bearing, not tidiness. FS-01 **OPEN-29 (k)** raises
W2003 only for a fill some `cellXfs`/`cellStyleXfs` entry names, because a `fills` slot nothing
can select paints nothing — and Excel writes a bare unreferenced `gray125` at `fillId` 1 into
every workbook it authors. Giving all nineteen fills an `xf` and a cell (`A1:A19`) is what makes
the count below **17 under either reading** of what an occurrence is, which is why it is a safe
number for the WI to state as an acceptance criterion. `FillFixtureTests` asserts the
`cellXfs` → `fillId` mapping so the count cannot silently drop to zero if that ever changes.

Two things are being pinned at once:

1. **The blend bytes.** §6.5's rule is `out = fg×c + bg×(1−c)` per sRGB channel, rounded half
   away from zero, alpha forced `FF`. The table below is the expected result for every
   patternType, computed from §6.5's coverage column by hand and **not** read back from Rendlio.
2. **The report arithmetic.** `none` and `solid` are rendered faithfully; the other 17 are
   approximated. So the part raises exactly **17 `W2003`** and records
   `F-STY-fills-pattern` as 17 `approximated` occurrences plus 2 `rendered` ones.

## Layout

Fills 0 and 1 are `none` and `gray125` **carrying no colour elements**, which is what fills 0
and 1 of an Excel-written workbook are. That is deliberate, not decoration: bare `gray125` is
this fixture's **OPEN-7** case — its blend can only come from §6.5's omitted-colour defaults
(`fgColor` = opaque black `FF000000`, `bgColor` = opaque white `FFFFFFFF`), and `#DFDFDF` is the
only value those produce. Anything else means the defaults are wrong.

The remaining 17 follow §6.5's own table order and each declares

```xml
<fgColor rgb="FFFF8000"/><bgColor rgb="FF0040FF"/>
```

— orange (255, 128, 0) over azure (0, 64, 255). The pair is chosen so that

- the two colours are far apart in every channel, so a reader that swapped foreground for
  background produces a wildly different colour rather than a nearly identical one; and
- the `c = 0.5` patterns land on an exact `x.5` in the **red and blue** channels
  (`127.5`), which is the only way "rounded half away from zero" is falsifiable from a fixture
  at all — banker's rounding would give `128` here too, but `127.5 → 128` is what the rule says
  and the model tests pin the ties where the two rules disagree.

## Expected M1 blend (independently computed)

`fg` = `FF8000`, `bg` = `0040FF`, except where the row says "bare", which is black over white.

| fillId | patternType | `c` | expected M1 colour | W2003 |
|---|---|---|---|---|
| 0 | `none` | 0 | *no fill* — both colours ignored | no |
| 1 | `gray125` (bare) | 0.125 | `DFDFDF` | yes |
| 2 | `solid` | 1 | `FF8000` (`bgColor` ignored) | no |
| 3 | `gray0625` | 0.0625 | `1044EF` | yes |
| 4 | `lightGray` | 0.25 | `4050BF` | yes |
| 5 | `mediumGray` | 0.5 | `806080` | yes |
| 6 | `darkGray` | 0.75 | `BF7040` | yes |
| 7 | `lightHorizontal` | 0.25 | `4050BF` | yes |
| 8 | `lightVertical` | 0.25 | `4050BF` | yes |
| 9 | `lightDown` | 0.25 | `4050BF` | yes |
| 10 | `lightUp` | 0.25 | `4050BF` | yes |
| 11 | `lightGrid` | 0.4375 | `705C8F` | yes |
| 12 | `lightTrellis` | 0.4375 | `705C8F` | yes |
| 13 | `darkHorizontal` | 0.5 | `806080` | yes |
| 14 | `darkVertical` | 0.5 | `806080` | yes |
| 15 | `darkDown` | 0.5 | `806080` | yes |
| 16 | `darkUp` | 0.5 | `806080` | yes |
| 17 | `darkGrid` | 0.75 | `BF7040` | yes |
| 18 | `darkTrellis` | 0.75 | `BF7040` | yes |

Worked example, `lightGrid` (`c` = 0.4375 = 7/16):

```
R = round(255×7/16 + 0×9/16)   = round(111.5625) = 112 = 0x70
G = round(128×7/16 + 64×9/16)  = round(92.0)     =  92 = 0x5C
B = round(  0×7/16 + 255×9/16) = round(143.4375) = 143 = 0x8F
```

## Assertions

1. `StyleTable.Fills` has 19 entries, in document order, and `FillCount` is 19.
2. Each entry is a `Fill.Pattern` whose `Type` is the `PatternType` for the row's spelling — all
   19 values, each exactly once.
3. Each entry's `M1Solid` is the table's colour, byte-exact, alpha `FF`; `none`'s is `null`.
4. Fill 1's foreground is `FF000000` and its background is `FFFFFFFF` (**OPEN-7**), and its
   blend is `DFDFDF`.
5. Fill 2 (`solid`) resolves to its `fgColor`, and its parsed `Background` is still the declared
   `0040FF` — §6.5 ignores it when painting, it is not discarded from the model.
6. `W2003` fires exactly **17** times, once per non-`none`/non-`solid` fill, each quoting its own
   patternType verbatim — and every one of the 19 fills is named by a `cellXfs` entry, so
   OPEN-29 (k) suppresses none of them.
7. `F-STY-fills-pattern` records 17 `approximated` occurrences and 2 `rendered` ones.
8. No `W2002` and no `W2010`: every colour is a literal `@rgb` and every `@patternType` is one of
   §6.5's 19 spellings.
9. `F-STY-fills-pattern-exact` and `F-STY-fills-gradient` are **not** recorded — the exact tiling
   is M4 and this workbook declares no gradient.

## Provenance

Hand-authored OPC package, generated by `StyleFixtures.BuildPatternFillsAll` in
`tests/Rendlio.Ooxml.Tests` (regenerate with
`RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration`).
Six parts: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/styles.xml`, `xl/worksheets/sheet1.xml`. Zip entries are
written in a fixed order with every entry timestamped 1980-01-01, so repacking twice yields an
identical SHA-256. The committed bytes hash to
`51cdf124317f7e68ea59cbd5699ec2ffd3f4b920596bfb5a1f5633fe02895f9d`, and
`FillFixtureTests` asserts both that hash and that the committed bytes are byte-identical
to what the generator produces — so the fixture cannot drift away from this README while the
tests stay green.

**Not produced by Excel**, and it does not need to be: every value asserted here is arithmetic
FS-01 §6.5 states, not behaviour that had to be measured. What *did* have to be measured is the
coverage column itself — see below.

**Desktop Excel opens it.** Probed on Excel **16.0.20326** and recorded in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json), pinned to the SHA-256 above: this is an
ordinary valid workbook and nothing in it is meant to be refused, so a repair prompt from it would be
a defect in the fixture rather than the fixture working. `spec/fixtures/README.md` §1 explains why
that expectation is declared here rather than assumed.


## Not resolved here — OPEN-2

§6.5's `c` column is **not yet confirmed**, and §6.5 says so in a block quote: decoding the
oracle's 8 × 8 tiles measured `c` directly for six patternTypes and **four disagreed** —
`gray125` measured 0.0625, `lightGray` 0.125, `mediumGray` 0.25 and `darkGrid` 0.5, as if the
gray family were shifted by one row. `lightHorizontal` (0.25) and `darkVertical` (0.5) matched.
Only 6 of 19 were measured, and the canonical bitmaps plus these constants are **OPEN-2**'s
deliverable; §6.5 currently reads "Do not ship the blend without closing OPEN-2".

This fixture pins §6.5's table **as written**, because the FS text is the requirement and
half-correcting a 19-row table from a six-value sample would be the guess the project forbids.
Closing OPEN-2 is therefore expected to change four rows of the table above, the same four rows
of `PatternFills.Coverage`, and §6.5 — in one PR. Nothing else reads a coverage constant, so
there is no third place to keep in step. Evidence:
the unpublished oracle-probe record FS-01-open-1-6-7-9 §5.
