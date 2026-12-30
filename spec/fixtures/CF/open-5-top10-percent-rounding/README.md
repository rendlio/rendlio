# CF/open-5-top10-percent-rounding

**This is an oracle-probe input, not a render fixture.** Nothing asserts what Rendlio draws for it.
Its job is to be opened by licensed desktop Excel so FS-04 open decision 5 can be settled by
measurement instead of inference, on the precedent `CF/data-bar-classic-defaults` set for open
decision 9.

**Registered under:** `F-CF-top10` (FS-04 — "top10 rank/percent/bottom").

## The question

FS-04's Open-decisions table, row 5, in its own words:

> top10 percent rounding (floor assumed) — fixture: 7 values, rank=10 percent; count highlighted.

## The FS's current documented fallback

FS-04 §5.5, which applies until this row is settled:

> `k = @rank` if `@percent=0`, else `k = floor(n × rank / 100)` (see Open 5). If k ≤ 0 → no matches;
> k ≥ n → all numeric cells match.

Nothing is blocked on the answer; the fallback is implementable as written.

## How ground truth is obtained

`Range.DisplayFormat.Interior` — Excel's own **resolved** formatting, conditional formatting
applied — read per cell by the committed driver:

```
pwsh -File tools/oracle-probe/fs04-open-1-8.ps1 -Verb display
```

Counting highlighted cells is the whole reading, and a per-cell fill is the only form of it that
also says *which* cells: a threshold rule that highlighted the wrong three would be
indistinguishable from the right three if only the count were recorded. Results, and the run that
produced them, are in
the unpublished oracle-probe record FS-04-open-1-8 §6.

**Excel verdict: opens.** Load-bearing rather than incidental — a file Excel refuses to open cannot
be an oracle input at all. These bytes are the ones measured (SHA-256
`feb4e7af7a5e77ef89d45fc1201b37ff852e7e2a708279328c063393192fa3bb`).

## Layout

**Two blocks, over two different scope sizes.** The narrow one asks the rounding question, which
n = 7 answers; the wide one asks what a stated `@rank="0"` means, which n = 7 cannot.

### The narrow block — nine columns, rows 2 to 8

Each holds the same seven values `10, 20, 30, 40, 50, 60, 70` (so n = 7) and carries one `top10`
rule.

| column | rule | `n × rank / 100` | floor | round | ceiling |
|---|---|---|---|---|---|
| A | `rank=10 percent` | 0.7 | 0 | 1 | 1 |
| B | `rank=30 percent` | 2.1 | 2 | 2 | 3 |
| C | `rank=50 percent` | 3.5 | 3 | 4 | 4 |
| D | `rank=3` *(not percent)* | — | 3 | 3 | 3 |
| E | `rank=80 percent` | 5.6 | 5 | 6 | 6 |
| F | `rank=1 percent` | 0.07 | 0 | 0 | 1 |
| G | `rank=100 percent` | 7 | 7 | 7 | 7 |
| H | `rank=0 percent` | 0 | 0 | 0 | 0 |
| I | `rank=0` *(not percent)* | — | 0 | 0 | 0 |

### The wide block — four columns, rows 2 to 21

Each holds the same twenty values `10, 20, … 200` (so n = 20). Two zero-rank rules and the two
explicit `rank=10` rules they are compared against.

| column | rule | substituted default predicts | zero taken literally predicts |
|---|---|---|---|
| J | `rank=0 percent` | 2 | 1 |
| K | `rank=0` *(not percent)* | 10 | 20 |
| L | `rank=10 percent` *(control)* | 2 | 2 |
| M | `rank=10` *(not percent, control)* | 10 | 10 |

### Why nine ranks and not the row's one

A single rank can **refute** floor without identifying what replaced it, and §5.5 has to state a
rule rather than a count. No two candidates agree across all six percent ranks: E separates
`max(1, floor)` from a round-half-down, which ranks 10, 30 and 50 alone cannot; F does the same from
the other end; G is §5.5's `k ≥ n` clause.

**H and I are the `k ≤ 0` clause**, which §5.5 writes once for both branches and which `@rank = 0`
is the only input that can reach. Column D is the plain-rank control: a rule form whose count the FS
does not leave open, so an empty percent column is distinguishable from a `top10` the read-out never
saw.

### Why a second block, and why twenty

H and I say the `k ≤ 0` clause is not what happens, but at n = 7 they cannot say what does. Two
models fit both counts: `@rank="0"` replaced by the attribute's default of 10 before either branch
runs, or the zero taken literally — the percent branch's own `max(1, floor)` giving H, and a plain
`k = 0` matching every numeric cell giving I. The two diverge once `floor(n × 10 / 100) ≥ 2`, so
twenty is the smallest round scope that separates them, and it separates them **on both branches at
once** rather than resting the answer on one column.

**L and M are why the reading is admissible.** They state `rank="10"` explicitly over the same
twenty cells, so they produce exactly the counts a substituted default predicts for J and K. Without
them, "J highlighted one cell" would be consistent with a column the driver mis-scoped; with them,
the same workbook and the same read-out path demonstrably produce 2 and 10 when the rank really is
10.

## Expectation at this milestone

None. This directory holds no `expected.ir.json` and asserts no rendering of its own: a probe
input is not a specimen of anything. `CfProbeFixtureTests` pins the
markup — the values, the rules and the ranges — because a probe input whose ranks drifted would
answer a different question than the record claims it answered.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.994**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.996**. With the text the box is 0.933: the letters are
Carlito's and not Calibri's.

## Rebuilding

Generated by `CfProbeFixtures` on the tracked deterministic packer (`tests/Rendlio.Harness/ZipBuilder.cs`)
— zip entries in fixed order, every entry timestamped 1980-01-01, and **stored rather than
deflated**, so repacking yields identical bytes on any runtime.

That last part is not decoration. Deflate output depends on the runtime that produced it: the same
5 782-byte `sheet1.xml` compresses to 1 004 bytes under net10.0 and 1 003 under net8.0, and this
project's test projects multi-target — so a deflated probe input above that size has **no** byte
sequence that satisfies `The_committed_bytes_still_match_the_generator` on both. Storing takes the
runtime out of the answer, which is what a file whose SHA-256 is quoted as evidence needs.

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```

**If these bytes change, the record's readings no longer describe them** — re-run the driver above
and update the write-up's hash and tables in the same commit.
