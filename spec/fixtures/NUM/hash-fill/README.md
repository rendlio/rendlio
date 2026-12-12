# NUM/hash-fill

**Exercises:** FS-02 §17's column-too-narrow rule — specifically **rule 1**, which decides *which*
cells layout may replace with `#` and which it must clip or spill instead. One cell per value kind
the rule rules on, plus the two renderings that already *are* a hash fill.

**Registered under:** `F-NUM-hash-fill` (FS-02).

## Intent

§17 rule 1 is a rule about the **value kind**, not about the format code:

> Applies only when `NumericHashEligible` (class Number or Date, and per §6/§10 the hash-fill
> cases). Text is never hashed — it clips or spills per FS-03. Booleans are never hashed; errors per
> OPEN-5 (M1: clip).

So this fixture varies the value the way `NUM/bool-error` does, and **four of its ten cells carry the
same `0.00` on purpose**: an expectation that changed the code as well as the kind could not tell
"text is never hashed" from "that code does not hash". The styles part carries one `numFmt` and one
`cellXfs` entry per *distinct* code, shared by every cell naming it, so four codes cover ten cells.

Ten cells, one per row from `A1` down:

| cell | value | format code | class | eligible | what it reaches |
|---|---|---|---|---|---|
| `A1` | `1234.567` (number) | `0.00` | `Number` | **true** | rule 1's Number half — an ordinary rendering layout may replace |
| `A2` | `44927` (number) | `m/d/yyyy` | `Date` | **true** | rule 1's Date half, via §2's biconditional |
| `A3` | `abc` (text) | `0.00` | `Text` | false | "text is never hashed", on §12 rule 1's verbatim route |
| `A4` | `abc` (text) | `@` | `Text` | false | the same, on §12 rule 2's selected-text-section route |
| `A5` | `1234.567` (number) | `@` | `Text` | false | §12 rule 4 — a *number* through a text-only code is class Text, so not even it is hashed |
| `A6` | `TRUE` (boolean) | `0.00` | `Boolean` | false | §13 — "never hash-filled", under the code `A1` hashes |
| `A7` | `#DIV/0!` (error) | `0.00` | `Error` | false | §13 and **OPEN-5**'s M1 default: clip, never hash |
| `A8` | (blank) | `0.00` | `Blank` | false | §13 — no content, so nothing for rule 4 to replace |
| `A9` | `12` (number) | `[<5]"low";[<10]"mid"` | `Number` | **true** | rule 1's parenthetical, §6 step 1.4 — W2105 |
| `A10` | `-1` (number) | `m/d/yyyy` | `Date` | **true** | rule 1's parenthetical, §10.1 rule 1 — W2106 |

`A1`/`A6`/`A7`/`A8` are the set that makes rule 1 falsifiable: one code, four value kinds, and the
eligibility flag flips on the kind alone. `A9`/`A10` are the other direction — renderings whose
*output* is already a `#` fill, which stay eligible so rule 4 may still narrow them further.

**The column is deliberately narrow** — `cols/col/@width="3"`, about three characters of the normal
font's maximum digit width. Nothing this fixture asserts today reads it (see *Expectation* below):
the engine returns an unhashed rendering plus a flag, and §17 rules 2–4 run in layout. Three
characters hold none of what these cells render — `1234.57` is seven, `1/1/2023` eight, `#DIV/0!`
seven — so when the FS-03/FS-06 tier arrives, the numeric and date cells are its too-narrow case and
the text cells are its clip-or-spill case, side by side under one width.

**Every error literal here is one desktop Excel loads.** `#DIV/0!` rather than one of the six
dynamic-array literals, which the unpublished oracle-probe record FS-02-num-fixture-load §9.2 measured
as refusals from a cached `t="e"` cell. §13's full fifteen-kind list is `NUM/bool-error`'s subject and
is why *that* fixture is `refuses-by-design`; §17 rule 1 needs one error and not fifteen, so this
workbook stays loadable.

## Ground truth

**FS-02 §17 rule 1, §2's class table and §13, all normative.** No row of §18 lands here — §18's rows
are display strings and rule 1 is about a flag — so unlike `NUM/fill-skip` this fixture cites no
Excel-verified row, and it claims none.

**OPEN-5 is open and this fixture must not be read as closing it.** *"Error values in too-narrow
columns: hash, clip, or shrink"* is unmeasured. What ships is §13's own sentence — "narrow-column
behaviour is OPEN-5 (M1 default: clip, never hash)" — and `A7`'s `numericHashEligible: false` is the
whole of how this module expresses it. If the probe finds Excel hashing an error cell, §13 moves and
`A7` moves with it. The same holds, more weakly, for `A5`: **OPEN-6** asks "numeric value through `@`
section: hash on overflow?", and §12 rule 4's "class Text" plus §17 rule 1 is the shipped answer, not
a measured one.

**OPEN-3** owns the *count* on `A9`'s path — "no-match conditional display: exact fill character and
count vs literal `#####` behaviour on print" — and no case here asserts a count. `A9` and `A10`
assert `fill(#)`, the unresolved segment §6 step 1.4 and §10.1 rule 1 produce; what a column resolves
it to is layout's, and what Excel prints for it is the probe's.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` (`HashFillCells`) — six OPC parts,
one `numFmt` and one `cellXfs` entry per *distinct* code, one cell per case naming the entry its code
landed on, and a `cols` element declaring column A's width. Text cells are `t="inlineStr"` so the
case's text sits in the cell a reader is looking at rather than behind an index into a seventh part;
FS-02 §2 treats `s`, `str` and `inlineStr` as one kind, so the choice is invisible to what this
fixture asserts. ZIP entries are written in a fixed order with every entry timestamped 1980-01-01, so
the bytes are reproducible; `NumFixtureRegeneration` compares the committed bytes against what the
generator produces, and `spec/excel-verdicts.json` pins them by SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

**No new fuzz seed is owed.** All four codes here already have one —
`two-fraction-digits.fmt` (`0.00`), `date-us.fmt` (`m/d/yyyy`), `text-at-alone.fmt` (`@`) and
`two-conditions-literal-sections.fmt` (`[<5]"low";[<10]"mid"`) — because rule 1 is a rule about the
value kind and this fixture reuses codes the corpus has seen.
`Every_format_code_in_the_NUM_fixtures_has_a_seed` discovers the fixtures rather than listing them,
so that reuse is checked rather than assumed.

## Excel verdict: opens

**Desktop Excel loads this workbook.** Measured, not assumed —
the unpublished oracle-probe record FS-02-num-fixture-load §10 records the run
(`dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/NUM/hash-fill/input.xlsx`,
FS-13 §2.2 settings) against §3's controls. Every code it carries is one §4 recognises and another
NUM fixture already opens with; the one construct §2's package shape did not have before is the
`cols` element, and §10 of that probe record isolates it.

That verdict is a **load** verdict and nothing more. Nothing in the run read a rendered cell, so it
is no evidence about what Excel *prints* in a three-character column — which is exactly what OPEN-5
and OPEN-3 above are about.

## Expectation at this milestone

All ten cases are **render tier**: each asserts the exact segment list, the value class, the colour
override and hash eligibility, plus the exact multiset of W21xx codes — empty for eight of them,
`[W2105]` for `A9` and `[W2106]` for `A10`. They run through `ExpectedStringsFixtureTests`, the shared
driver for every `spec/fixtures/NUM/*/expected-strings.json`, and through
`NumberFormatCultureInvarianceTests.Every_fixture_case_produces_the_same_result_under_a_hostile_ambient_culture`.

**What is asserted here is rule 1 only.** Rules 2, 3 and 4 need the cell's content width `A` and the
cell font's advances, neither of which FS-02 may compute (§1 keeps the module font-free), so:

- the **arithmetic** of rules 2–4 is asserted over a *stub* advance function in
  `tests/Rendlio.NumberFormats.Tests/SegmentFillResolverTests.cs` — `SegmentFillResolver.HashFill`
  and rule 4's `max(1, floor(A / advance('#')))` across boundary widths, including `A` below one
  glyph, where the `max` gives exactly one `#`;
- the **ledger** — every value kind's class and eligibility, read together against rule 1 and §2's
  class table rather than one kind at a time — is
  `tests/Rendlio.NumberFormats.Tests/HashEligibilityAuditTests.cs`;
- the **real-font, narrow-column, rendered tier** belongs to FS-03/FS-06 and rides on this workbook's
  own `cols` width once their metrics exist. That is a cross-front note and **not** a dependency
  edge: nothing here waits on it, and no case above changes when it lands.
