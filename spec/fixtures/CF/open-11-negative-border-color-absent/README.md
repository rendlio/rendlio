# CF/open-11-negative-border-color-absent

**This is an oracle-probe input, not a render fixture.** Nothing asserts what Rendlio draws for it.

**Answered on 2026-12-29** (Excel 16.0.20625, `tools/oracle-probe/fs04-cf-paint-author.py`): the colours of a twin are taken by position, and what is
left without one is white. FS-04 §1 states it. The sections below are the question as it was put.

**Registered under:** `F-CF-data-bar` (FS-04 — "data bars incl. x14 attributes").

## The question

FS-04's Open-decisions table, row 11, in its own words:

> §1 states no default for `x14:negativeBorderColor`. §5.9 draws a negative bar's outline from
> `NegativeBorderColor` whenever `NegativeBorderSameAsPositive` is 0, and that colour may simply be
> absent: `negativeBarBorderColorSameAsPositive="0"` with no `x14:negativeBorderColor` is a shape a
> producer can write.

## The FS's current documented fallback

FS-04 §5.9's Border bullet, which applies until this row is settled:

> A negative bar's outline is that same `BorderColor` when `NegativeBorderSameAsPositive` is set (its
> default, §1); otherwise it is `NegativeBorderColor`, and null there → **the negative bar's own
> fill colour** from the bullet above — this rule's own "null → the fill colour", applied to the
> fill a negative bar actually uses.

`NegativeBorderColor` reaches `DataBarSpec` as of RE-151, so the parse front already carries the
null this row is about; the fallback itself is §5.9's and waits on the render front. Nothing is
blocked on the answer.

## Why this is queued rather than measured here

**The row's own discovery task names the rig**: "Export to PDF on the FS-13 rig and read the
negative bar's outline off the rectangle." A negative bar's outline is a 0.75 pt stroke, and the
open-decision-6 export in the same run measured Excel snapping data-bar geometry to whole device
pixels — so an outline's colour and extent are exactly the class of reading a pinned rig exists for,
and the RE-34 precedent is that a pinned-provenance question is not settled ad-hoc on a dev box.

## How ground truth will be obtained

**Queued to the FS-13 oracle rig (RE-12 family).** A README names a front, not an owner, and nothing
dispatches on it — the queue is real only through the follow-up work item filed with this spike,
which carries a `depends_on` edge onto the rig child so that the rig landing dispatches the probe
instead of leaving it in this file.

What the rig run has to do: export these bytes to PDF under FS-13 §2.2 settings, inflate the page
content stream, and read the **stroke** colour and rectangle of the negative bars' outlines in each
of the two columns. `tools/oracle-probe/fs04-open-1-8.ps1` is the driver family to extend — its
`export` verb already inflates page streams and prints painted rectangles in points with the CTM
applied, and it deliberately excludes this workbook.

**Excel verdict: opens.** Observed at Excel 16.0.20326.20100 by that driver's `verdicts` verb, which
is a file-level statement about these bytes and **not** an answer to the open decision. These are
the bytes the rig must run (SHA-256
`a398bbd72ebf986594f9d4eb403ea7ea7d13e92486694411b03a2c6f97cec378`).

## Layout

The row's stated probe input, verbatim, plus its control. Two columns, rows 2 to 6, values
`−100, −50, 0, 50, 100` — data spanning zero, which is the only shape that draws a negative bar at
all. Each is a classic `dataBar` with an x14 twin matched on both halves of FS-04 §1's twin key, and
each x14 half states `border="1"` and `negativeBarBorderColorSameAsPositive="0"`.

| column | `x14:borderColor` | `x14:negativeFillColor` | `x14:negativeBorderColor` |
|---|---|---|---|
| A | green | magenta | **absent** — the question |
| B | green | magenta | amber — the control |

**Column B is what makes A's answer a colour rather than an impression.** A's answer *is* a colour,
and a colour reading is only admissible if the same read-out path reproduces a colour the file
actually states.

The four candidates are four distinct sRGB triples, so no two can be confused in a page's operands:

| candidate | colour | where it comes from |
|---|---|---|
| the negative bar's own fill | magenta | §5.9's documented fallback |
| the positive border | green | `x14:borderColor`, the other plausible inheritance |
| the positive fill | blue | the bar's own `<color>` |
| sRGB(255,0,0) | red | §5.9's hard fallback for a negative *fill* |

`gradient="0"` on both, for the same reason as `CF/open-6-data-bar-automatic-axis`: a solid bar is
one rectangle in the exported page, so an outline stroke is not competing with sixteen shading
bands.

## Expectation at this milestone

None. This directory holds no `expected.ir.json` and asserts no rendering of its own: a probe
input is not a specimen of anything. `CfProbeFixtureTests` pins the
markup — and here it pins one thing above all: that column A's `x14:dataBar` states
`negativeBarBorderColorSameAsPositive="0"` and **no `x14:negativeBorderColor`**. That absence *is*
the fixture, the same way `CF/data-bar-classic-defaults`' absent `extLst` is; a colour creeping in
would make the rig's eventual reading vacuous.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.998**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.997**. With the text the box is 0.934: the letters are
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
