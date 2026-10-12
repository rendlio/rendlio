# NUM/elapsed

**Exercises:** FS-02 §10.5 — the elapsed tokens' absorb/modulo/zero-pad math and the sign rule, over
the 1900 date system.

**Registered under:** `F-NUM-elapsed`.

## Intent

Ten cells at `A1`–`A10`, one per case in `expected-strings.json` and in the same order. Each carries
its own format code and its own cached value, because an elapsed fixture with one value could not
show the same count at two displayed units, which is half of what §10.5 is about.

The cases fall into four groups.

1. **FS-02 §18's elapsed rows — 32, 33 and 36.** Row 36's code (`hh:mm`) is a *date* section, not an
   elapsed one; it is here because FS-02's Fixtures table puts it here, beside the elapsed sign rule
   it shares. `A10` is the same rule reached from an elapsed section, which is the half row 36
   cannot show.
2. **Rules 1 and 2, one value through the whole chain.** `1.3628125` days is 117 747 s = 32:42:27, so
   `[h]:mm:ss` pins the absorbing hour count *and* both modulo fields at once: the hours are not
   `32 mod 24`, the minutes are `1962 mod 60` and the seconds `117 747 mod 60`. `A5` is the same
   value one unit coarser (`[h]"h "mm"m"`, no seconds displayed), which is §10.2 step 1 deciding the
   rounding unit from the display alone — and it also pins that a quoted literal renders between the
   fields.
3. **Rule 3's zero-pad, against its own contrast.** `A6` and `A7` are one value (`0.25` = 6 h) under
   `[hh]:mm` and `[h]:mm`, so the only difference between `06:00` and `6:00` is the run length. Row
   32 is the other half of the rule — 36 is wider than the pad and emits in full — and row 33 is the
   widest, four digits under a two-letter form.
4. **Rule 1 at its other two units.** `[m]` on `1.5` is `floor(t × 1440)` and `[s]` on `0.75` is
   `floor(t × 86400)`, each on its own so a renderer that always absorbed into hours fails loudly.

## Ground truth

**FS-02 §18's rows and §10.5's numbered rules, and nothing else.** No oracle reading is involved and
none is claimed: rows 32, 33 and 36 are §18's own "expected output" column, which is the
Excel-verified one, and the other seven cells are derived from rules 1–4 as printed.

The values are all exact short decimals — `0.25`, `0.75`, `1.5` are quarter days and `1.3628125` is
32:42:27 to the second — so no expectation here rests on a value that only nearly lands on the second
it claims.

Two readings this fixture deliberately does **not** exercise, because they are readings rather than
§10.5 text, and their site is `ElapsedRenderingTests`:

- **Which token absorbs when the section spells more than one bracket form** (`[mm]:[h]`), and what a
  plain hour or a designator does beside an elapsed one. §10.5 rule 5 states what ships; **OPEN-22**
  owns what Excel does.
- **What bounds an elapsed section.** §10.5 rule 7: §10.1 rule 6's 9999-12-31 bound is not reached
  from here, because rule 6 words a serial with no *calendar date* and rule 6's own rejection leaves
  an elapsed section with no calendar field to want one. What bounds it instead is `|v| < 10⁷`, the
  magnitude §10.2 step 2's arithmetic is exact over — a bound of this module and not a measured Excel
  ceiling. Also **OPEN-22**, whose probe row carries both edges.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, whose project deliberately
references no engine project: a fixture whose bytes followed the code under test could not falsify
it. ZIP entries are written in a fixed order with every entry timestamped 1980-01-01, so the bytes
are reproducible; `NumFixtureRegeneration` compares the committed bytes against what the generator
produces, and `spec/excel-verdicts.json` pins them by SHA-256.

`[h]:mm` appears on three cells over three values (`1.5`, `0.25`, `-1.5`). The styles part declares
every distinct code once and points each cell's `xf` at the right one, which is what a real workbook
does.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

## Excel verdict: opens

Every code here is an ordinary Excel elapsed-time format and every value is a plain number, so the
workbook is a plain readable one — unlike `NUM/invalid-formats` and `NUM/cache-determinism`, whose
refusal is their subject. `spec/excel-verdicts.json` records the observation and the Excel build that
made it.

That the file opens is **not** a claim that Excel renders these cells the way
`expected-strings.json` says. The expectations are FS-02's, per §"Ground truth" above; the verdict
says only that the bytes are a workbook.
