# NUM/fractions

**Exercises:** FS-02 §9 steps 1–6 — the integer split, the fixed-denominator rounding and its carry,
the continued-fraction search with its semiconvergent, the blanked fraction area, step 5's padding,
and step 6's improper mode.

**Registered under:** `F-NUM-fraction` (FS-02).

## Intent

Twelve cells, one format code and one value per cell from `A1` down. The first six are FS-02 §18's
own rows; the rest are shapes §9's numbered steps state and no §18 row reaches.

`·` marks a required space and `⌴(x)` an `OutSkip` of char x, as §18's own notation does.

| cell | value | format code | expected | why it is here |
|---|---|---|---|---|
| `A1` | `0.5` | `# ?/?` | `·1/2` | §18 **row 19** — exact convergent, integer part zero and dropped by `#` |
| `A2` | `2.5` | `# ?/?` | `2·1/2` | §18 **row 20** — the same fraction with an integer part |
| `A3` | `3.14159` | `# ??/??` | `3·14/99` | §18 **row 21** — the semiconvergent beats the convergent |
| `A4` | `0.26` | `# ?/16` | `·4/16` | §18 **row 22** — step 2's fixed denominator |
| `A5` | `5` | `# ?/?` | `5` + `⌴( )⌴(?)⌴(/)⌴(?)` | §18 **row 23** — step 4's blanked fraction area |
| `A6` | `5` | `# 0/0` | `5·0/1` | §18 **row 49** — `0` placeholders force the fraction instead |
| `A7` | `3.5` | `?/?` | `7/2` | step 6's improper mode — `a` itself is approximated |
| `A8` | `12.5` | `?/?` | `25/2` | …and the numerator is emitted in full past its budget |
| `A9` | `2.8` | `# 0/2` | `3·0/2` | step 2's `num = den` carry, with the fraction forced |
| `A10` | `2.8` | `# ?/2` | `3` + `⌴( )⌴(?)⌴(/)⌴(2)` | the same carry, blanked — the literal denominator skips too |
| `A11` | `-2.5` | `# ?/?` | `-2·1/2` | §7 step 8's minus before the integer digit |
| `A12` | `-0.5` | `# ?/?` | `·-1/2` | …and before the numerator when no integer digit shows |

`A3` is the discriminating case for step 3, and π is what makes it one. The convergents of
`0.14159` are `0/1`, `1/7`, `15/106` — and `106` is past `Dmax = 99`, so step 3.3 takes the largest
semiconvergent below the budget, `j = floor((99 − 1) / 7) = 14`, candidate `14/99`. Step 3.4 then
compares the two survivors by closeness: `|1/7 − f| ≈ 1.27e-3` against `|14/99 − f| ≈ 1.76e-4`, so
the semiconvergent wins. An implementation that stops at the last convergent renders `3 1/7`.

`A5` and `A10` are the two halves of step 4's blanking. The area it replaces runs from just after
the integer placeholders through the end of the denominator, which is why the leading `⌴( )` is the
literal space between `#` and the numerator: §18 row 23 spells that skip out, and it is what fixes
the span's left edge. `A10` shows the same span over a **fixed** denominator, where the characters
skipped are the literal's own digits.

`A9`/`A10` also pin step 2's carry: `0.8 × 2` rounds half-away to `2`, which equals the denominator,
so the numerator becomes 0 and the integer part becomes 3.

`A1`, `A2`, `A5`, `A11` and `A12` share the format code `# ?/?` and differ only in the value, which
is why `xl/styles.xml` carries one `numFmt` per **distinct** code with five `cellXfs` entries
pointing at it — the shape a real workbook has.

## Ground truth

**FS-02 §18 rows 19, 20, 21, 22, 23 and 49, which are normative and Excel-verified, plus §9's own
numbered steps.** No oracle reading is involved: every row above is either one of §18's (the FS
states the exact string, skip segments included) or a sentence §9 states in full — step 2's
`num = roundHalfAway(f × den)` and its carry, step 3's convergent/semiconvergent search, step 5's
"numerator `?` pads on the left, denominator `?` pads on the right", step 6's "the numerator may
exceed its digit budget and is emitted in full".

Four readings are worth naming, because the code takes one of each and the fixture pins it:

- **`A3` — OPEN-2 is not reached here, and that is deliberate.** Step 3.4's tie rule — "on an exact
  tie choose the smaller denominator" — ships as written and is cited at the comparison site in
  `FractionSectionRenderer`, but π's two candidates are not equidistant, so no case in this fixture
  depends on the tie. Constructing exact ties and measuring what Excel picks is what the OPEN-2
  probe does; `FractionSectionRenderingTests` asserts the shipped rule directly instead, so a
  change to it fails a test rather than passing quietly.
- **`A7`/`A8` — step 6's example is about the approximation target, not about padding.** §9 writes
  "3.5 under `??/??` → `7/2`" without §18's `·` notation, and step 5 is what supplies the pads; the
  cells here use `?/?`, where the budget leaves no pad to argue about, so the assertion is the
  fraction and nothing else. `FractionSectionRenderingTests` carries `# ??/??` for the padding.
- **`A7`/`A8` — improper mode does not carry.** Steps 2 and 3.5 carry into `i`, and step 6's mode
  has no integer placeholder for `i` to reach: `?/2` on 0.8 would lose the value outright. The
  carry is therefore skipped there, and `?/2` on 0.8 renders `2/2`. That is **OPEN-19** in FS-02's
  Open-decisions table; the probe measures what Excel prints, and if it prints something else the
  FS row moves and `FractionSectionRenderingTests` moves with it. No cell here reaches the shape —
  it needs a value that rounds to exactly 1 — so nothing in this fixture rests on it.
- **`A12` — the sign's site.** §7 step 8's main clause puts the minus "immediately before the first
  character of the numeric core"; its parenthetical names §7's own two sites ("first integer digit,
  or the decimal point when no integer digit"), and a fraction has a third — `# ?/?` on −0.5 shows
  nothing before the numerator. The numerator's first digit is the site, because dropping the minus
  for want of one the parenthetical names would be a wrong value with no W21xx code to report it,
  which FS-00 §3 forbids. **OPEN-16 owns the measurement** — it is the row for step 8's placement
  wherever the parenthetical does not reach, and its probe carries this shape beside §7's `?`-pad
  one — so `A12` is resolvable by the oracle rig rather than settled by argument. OPEN-16's shipped
  reading also still holds around it: a `?` pad keeps its place to the left of the sign.

`A6` and `A9` also record the reading of step 4 the code takes for `0` placeholders: `ZeroForced` is
set by a `0` anywhere in the numerator **or** the denominator, so `# 0/2` forces the fraction from
its numerator alone.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` per
distinct code, one `cellXfs` entry and one cell per row. Each cell carries **its own** value, written
round-trip (`"R"`) in the invariant culture, which is the grammar FS-01 §4.3 parses `c/v` with; so
the double a case names and the double the workbook holds are the same bits, and
`ExpectedStringsFixtureTests` cross-checks both the code and the value per cell. ZIP entries are
written in a fixed order with every entry timestamped 1980-01-01, so the bytes are reproducible;
`NumFixtureRegeneration` compares the committed bytes against what the generator produces, and
`spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Every code here is one Excel accepts, which is what distinguishes this fixture from
`NUM/invalid-formats`. The verdict is measured, not assumed: `spec/excel-verdicts.json` records it
from a `tools/fixture-verdicts probe` run against local desktop Excel, and the row names the build
that observed it.

What the probe does **not** establish is the rendered strings. It answers one question — does the
file load — and this fixture's expectations come from FS-02's text as set out above. Reading the
displayed strings back out of Excel is the later oracle tier (FS-13), and when it arrives the six
§18 rows here are the ones it can check against a published expectation.

## Expectation at this milestone

All twelve cases run **render tier** through `ExpectedStringsFixtureTests`, the shared driver for
every `spec/fixtures/NUM/*/expected-strings.json`: each asserts the exact segment list — for `A5`
and `A10` that is the exact skip sequence, character for character — and `A1` also asserts the value
class, the colour override and the hash eligibility that every Number rendering carries (§2, §17).
All twelve assert an empty warning multiset — §9 owns no W21xx row, because a faithful rendering
emits no diagnostic at all (§1).
