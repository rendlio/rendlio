# NUM/subseconds

**Exercises:** FS-02 §10.6 — fractional seconds — and the §10.2 step 2 rounding they rest on.

**Registered under:** `F-NUM-subsecond`.

## Intent

Five cells at `A1`–`A5`, one per case in `expected-strings.json` and in the same order.

1. **FS-02 §18 row 34.** `0.00001` under `hh:mm:ss.00` prints `00:00:00.86`. The row is the whole
   point of §10.6's second sentence: the value is 0.864 s, so a renderer that rounded the *seconds*
   to an integer would print `00:00:01.86` — a second and a bit for a value under a second.
2. **§10.2 step 2's own example, both halves.** 1900-01-01 23:59:59.6 displayed at the minute rounds
   into the next day: `hh:mm` prints `00:00` and not `23:59`, and `yyyy-mm-dd hh:mm` beside it is
   where that becomes visible as a *calendar day* rather than as a time. This is the rounding the FS
   puts before the decomposition, and the two cells together are what tells it from a renderer that
   decomposed first and then rounded the minute.
3. **§10.6's flooring, isolated.** `0.00003125` days is 2.7 s exactly. `hh:mm:ss.0` prints
   `00:00:02.7`: the seconds field floors, so it is 2. Rounding it would print `00:00:03.7` — a whole
   second out — and rounding it and then re-deriving the fraction would print `00:00:03.0`.
4. **§10.6 on an elapsed section.** `[ss].00` over `0.75001` is 64 800.86 s, so the two-letter bracket
   form emits five digits through a two-digit pad (§10.5 rule 3) and the fraction beside it is row
   34's own `.86`. §10.2 step 1 gives the section one displayed unit whether the seconds are spelled
   `ss` or `[ss]`, and this is the cell that says so.

**No code here spells more than three subsecond digits, deliberately.** §4's clamp is W2107 and its
cell is `NUM/invalid-formats` `A6` (`s.0000`), where FS-02's Fixtures table puts it — and that is
also the fixture whose subject is Excel *refusing to load* such a code, which this one's cells must
not inherit. That case is asserted end to end there (three digits emitted, W2107 reported), and
`ElapsedRenderingTests` pins the clamp over a value whose digits are not all zeros.

## Ground truth

**FS-02 §18 row 34, §10.6's two sentences and §10.2's numbered steps, and nothing else.** No oracle
reading is involved and none is claimed: row 34 is §18's own "expected output" column, which is the
Excel-verified one, and the other four cells are derived from the numbered rules.

`0.00001`, `0.00003125` and `0.75001` are exact short decimals. `1.99999537037037` is 23:59:59.6 to
the fifteen significant digits `decimal15` keeps, which is what §10.2 step 2 rounds — the value is
the one FS-02 §10.2 step 2 names in its own sentence, and it is deliberately *not* exact, because a
value that landed exactly on the minute would not exercise the rounding at all.

**`yyyy-mm-dd hh:mm` on `A3` rounds the day rather than truncating it — OPEN-20.** The cell displays
minutes, so §10.2 step 1 makes the unit 60 s and step 2 rounds there; the day moves as a
*consequence* of the displayed minute rolling over, which is the composition step 2's stated
rationale is about. It is therefore not one of OPEN-20's sites — that row is about a **date-only**
code rounding its serial, which no cell here has.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs`, whose project deliberately
references no engine project: a fixture whose bytes followed the code under test could not falsify
it. ZIP entries are written in a fixed order with every entry timestamped 1980-01-01, so the bytes
are reproducible; `NumFixtureRegeneration` compares the committed bytes against what the generator
produces, and `spec/excel-verdicts.json` pins them by SHA-256.

`1.99999537037037` appears on two cells under two codes, which is what makes the pair a statement
about the code and not about the value.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

## Excel verdict: opens

Every code here is an ordinary Excel time format — three of them carry the fractional-second shape
FS-02 §16 pins `numFmtId` 47 to (`mm:ss.0`) — and every value is a plain number, so the workbook is a
plain readable one. `spec/excel-verdicts.json` records the observation and the Excel build that made
it.

That the file opens is **not** a claim that Excel renders these cells the way
`expected-strings.json` says. The expectations are FS-02's, per §"Ground truth" above; the verdict
says only that the bytes are a workbook.
