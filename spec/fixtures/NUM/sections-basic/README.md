# NUM/sections-basic

**Exercises:** FS-02 §6 step 2 (implicit section selection, by section count) and §3 (the positional
semantics, the empty section, and the removal of the text section from the positional list).

**Registered under:** `F-NUM-sections` (FS-02).

## Intent

Thirteen cells, one format code and one value per cell from `A1` down. Several codes appear over more
than one value, and that is deliberate: a routing rule is only falsifiable if the same code is seen
taking two different branches.

| cell | value | format code | expected | why it is here |
|---|---|---|---|---|
| `A1` | `-1234.5` | `#,##0.0;[Red](#,##0.0)` | `(1,234.5)` in `#FF0000FF` | §18 **row 10** — `k = 2`, the negative branch on \|v\| |
| `A2` | `-1234.5` | `#,##0.0` | `-1,234.5` | §6 step 2.1 — the same value, one section, so the minus is automatic |
| `A3` | `0` | `0.0;-0.0;"zero"` | `zero` | §18 **row 11** — `k = 3`, the zero section |
| `A4` | `0` | `0;;` | (empty string) | §18 **row 12** — an empty section hides the value |
| `A5` | `-5` | `0;;` | (empty string) | the same code's *negative* branch is empty too, so §3's rule is about the section and not about the zero |
| `A6` | `-5` | `0.0;0.0` | `5.0` | §6 step 2.2 — **no automatic minus**: neither section supplies a sign, so none is shown |
| `A7` | `-5` | `0.0;-0.0` | `-5.0` | the same shape with the section supplying `-` itself |
| `A8` | `5` | `0.0;-0.0` | `5.0` | `v ≥ 0` takes `S[0]`, so `A7`'s minus is `S[1]`'s literal and not the value's |
| `A9` | `5` | `"pos";"neg";"zero"` | `pos` | §6 step 2.3 — `v > 0` |
| `A10` | `-5` | `"pos";"neg";"zero"` | `neg` | `v < 0` |
| `A11` | `0` | `"pos";"neg";"zero"` | `zero` | `v = 0`, the branch a `k = 2` code does not have |
| `A12` | `-5` | `[Red]0.0;@` | `-5.0` in `#FF0000FF` | §3 — the `@` section is removed from the positional list, so `k = 1` and the minus is automatic |
| `A13` | `0` | `0.0;-0.0;"zero";@` | `zero` | §3's four-section table — the fourth section is the text one, so the numeric list is the first three |

**`A6` is the sharpest cell here.** §3's count table and §6 step 2.2 both say a two-section code
applies `S[1]` to \|v\| with *no automatic minus* — "the section must supply `-` or `()` itself". An
engine that negated and then also emitted §7 step 8's sign would print `-5.0`; one that emitted the
sign but did not negate would print it too. Only an engine that hands `S[1]` the absolute value and
lets the section speak for itself prints `5.0`. `A7` and `A8` are the two contrasts that make the
reading complete: the same code with a `-` in it, and the same code on a positive value.

**`A12` is the other one.** `[Red]0.0;@` has two sections in the file and one in §6's positional
list, because §3 removes text sections before selection runs. If the `@` section were counted, the
code would be `k = 2` and `-5` would render `5.0` through it. Rendering `-5.0` is what says the
removal happened.

## Ground truth

**FS-02 §18 rows 10, 11 and 12, which are normative and Excel-verified, plus §3's count table and
§6 step 2, which state the rest in full.** No oracle reading is involved and none would help: every
cell beyond the three §18 rows is a statement FS-02 makes about the engine — "applied to \|v\| — **no
automatic minus**", "an empty section … renders the empty string — the value is hidden", "Text
sections are removed from the numeric positional list" — checkable against the FS text alone.

The colour on `A1` and `A12` is §14's `[Red]` row, `#FF0000` opaque. Colour resolution itself is
`NUM/colors`' subject; here it rides along because §18 row 10 states it.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` per
distinct code, one `cellXfs` entry and one cell per row, each carrying its own value written
round-trip (`"R"`) in the invariant culture. `ExpectedStringsFixtureTests` cross-checks both the code
and the value per cell against the generator. ZIP entries are written in a fixed order with every
entry timestamped 1980-01-01, so the bytes are reproducible; `NumFixtureRegeneration` compares the
committed bytes against what the generator produces, and `spec/excel-verdicts.json` pins them by
SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Every code here is one Excel accepts — ordinary two-, three- and four-section custom formats. The
verdict is measured, not assumed: `spec/excel-verdicts.json` records it from a
`tools/fixture-verdicts probe` run against local desktop Excel, and the row names the build that
observed it. The probe answers only "does the file load"; the expected strings come from FS-02's text
as set out above.

## Expectation at this milestone

All thirteen cases run **render tier** through `ExpectedStringsFixtureTests`: each asserts the exact
segment list, and the three §18-row cases also assert the value class, the colour override and the
hash eligibility every Number rendering carries (§2, §17). Two more cases state the colour override:
`A12` for the `[Red]` section it selects, and `A2` as `null` for the code that is `A1`'s without the
modifier. The eight cases that state no `colorOverride` key leave it deliberately unasserted
(`ExpectedStringsExpectation.ColorOverrideStated`) — §6 step 2's branch is what they are for. All
thirteen assert an empty warning multiset — §6 step 2 owns no W21xx row, because selecting the
section the format code asks for is a faithful rendering and emits no diagnostic at all (§1). §6
step 1's conditional mode, and the one W-code §6 does own, are `NUM/conditions`.
