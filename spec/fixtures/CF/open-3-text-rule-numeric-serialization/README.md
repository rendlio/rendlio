# CF/open-3-text-rule-numeric-serialization

**This is an oracle-probe input, not a render fixture.** Nothing asserts what Rendlio draws for it.

**This one has not been run, and must not be run ad-hoc.** It is **authored and queued to the FS-13
oracle rig (RE-12 family)** — see "Why this is queued" below. Until rig results land, FS-04 §5.2's
documented fallback stands unchanged.

**Registered under:** `F-CF-text-match` (FS-04 — "containsText/notContainsText/beginsWith/endsWith").

## The question

FS-04's Open-decisions table, row 3, in its own words:

> Text-rule serialization of numeric cells: General vs formatted display — fixture: date-formatted
> serial + containsText "2024"; observe; fix §5.2.

## The FS's current documented fallback

FS-04 §5.2, which applies until this row is settled:

> Cell text S: Text → the string; **Number → the cached value formatted with the General format,
> invariant locale, via the FS-02 engine (see Open 3)**; Boolean → `TRUE`/`FALSE`; Error → its
> literal; Blank → "".

On that rule none of this workbook's three rules matches anything: the date serial's General text is
`45366`, which contains no `2024`; `1234.5`'s is `1234.5`, which contains no group separator; and
`0.25`'s is `0.25`, which contains no `%`. Nothing is blocked on the answer.

## Why this is queued rather than measured here

Two reasons, either sufficient. The RE-34 precedent is that a locale-variant question is never
settled ad-hoc on one dev box in one locale.

1. **Both candidate answers carry a locale surface.** The formatted display of `1234.5` under
   `#,##0.00` is `1,234.50` in one locale and `1.234,50` in another; `0%` renders the percent sign
   in a locale-dependent position; and the "General, invariant locale" side is only invariant
   because §5.2 *says* so — what Excel does is the thing in question. A reading taken in one locale
   cannot distinguish "Excel uses the display text" from "Excel uses the display text of THIS
   locale".
2. **The derived formula is a confound this workbook cannot remove.** Each rule carries the
   `<formula>NOT(ISERROR(SEARCH(…)))</formula>` Excel's own writer emits for a text rule — a text
   rule Excel authored always has one, and a workbook without it is not the shape Excel evaluates.
   But `SEARCH` coerces its second argument through a serialization of its own, so a highlight is
   consistent with *either* the CF engine using display text or the CF engine deferring to that
   formula. Separating them takes a controlled matrix on the rig, not a single reading.

FS-04 §5 is explicit that formulas on non-`cellIs` rules are ignored by Rendlio, so the formula's
presence changes nothing that Rendlio reads.

## How ground truth will be obtained

**Queued to the FS-13 oracle rig (RE-12 family).** A README names a front, not an owner, and nothing
dispatches on it — the queue is real only through the follow-up work item filed with this spike,
which carries a `depends_on` edge onto the rig child so that the rig landing dispatches the probe
instead of leaving it in this file.

What the rig run has to do: open these bytes under FS-13 §2.2 settings in **more than one locale**,
read `Range.DisplayFormat.Interior` per cell, and repeat with the derived `<formula>` children
stripped so the confound above is measured rather than argued. The driver to extend is
`tools/oracle-probe/fs04-open-1-8.ps1`, which already opens this workbook for its `verdicts` verb
and deliberately excludes it from `display`.

**Excel verdict: opens.** Observed at Excel 16.0.20326.20100 by that `verdicts` verb, which is a
file-level statement about these bytes and **not** an answer to the open decision. These are the
bytes the rig must run (SHA-256
`8a812a2670c5acd00d66faf20ea45cfd188d6d17de74a1a51d34463390c01e70`).

## Layout

Three columns, each holding the same three numeric cells with the same three display formats, and
each carrying one rule.

| row | cached value | `numFmt` | display | General text |
|---|---|---|---|---|
| 2 | `45366` | `yyyy\-mm\-dd` | `2024-03-15` | `45366` |
| 3 | `1234.5` | `#,##0.00` | `1,234.50` | `1234.5` |
| 4 | `0.25` | `0%` | `25%` | `0.25` |

| column | rule | dxf fill | fires only if |
|---|---|---|---|
| A | `containsText "2024"` | red | row 2 is serialized as its display |
| B | `containsText "1234.5"` | green | row 3 is serialized as General |
| C | `containsText "%"` | blue | row 4 is serialized as its display |

The three formats differ from their General text in three different ways — a whole substitution, a
group separator, a trailing sign — so no single answer explains all three by accident.

## Expectation at this milestone

None. This directory holds no `expected.ir.json` and asserts no rendering of its own: a probe
input is not a specimen of anything. `CfProbeFixtureTests` pins the
markup — the values, the formats, the rules and the ranges — because a queued probe input that
drifted before its rig run would answer a different question than this file describes.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.994**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.998**. With the text the box is 0.698: the letters are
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
