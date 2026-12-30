# CF/open-13-x14-cfvo-twin

**This is an oracle-probe input, not a render fixture.** Nothing asserts what Rendlio draws for it.

**Answered on 2026-12-29** (Excel 16.0.20625, `tools/oracle-probe/fs04-cf-paint-author.py`): `autoMin` over a classic `min` and `autoMax` over a classic
`max` count, and no other threshold of a twin does. FS-04 §1 states it. The sections below are the
question as it was put.

**Registered under:** `F-CF-cfvo-formula` (FS-04 — "formula-typed cfvo thresholds (external
engine)"), which is the assignment FS-04's own *"Which fixtures `spec/features.yaml` lists, and
when"* paragraph makes. The rule this workbook is about is a data bar, but the question is a
`cfvo`'s, and the `Fx` sheet's is a **formula** cfvo's.

## The question

FS-04's Open-decisions table, row 13, in its own words:

> **§1's twin-merge bullet states no rule for the twin's `x14:cfvo` children.** It states the
> override for the x14 *attributes* and for the ten members with no classic source, and names
> neither the two `x14:cfvo` elements nor what they do to `DataBarSpec.Min`/`Max`. … So either the
> twin's pair replaces the classic pair, or §4's `autoMin`/`autoMax` rows are unreachable and §1's
> read list means only "not content to refuse".

## The FS's current documented fallback

> Documented fallback, implemented: **the classic cfvos stand**, and the twin's are carried unread
> on `CfDataBarExtension.Cfvos`. … **Amended: the gap is now reported.** … where a twin states
> `formula`, `autoMin` or `autoMax` cfvos, the bar renders from the classic pair and the rule counts
> one `approximated` occurrence naming this row.

## What this workbook states, and one thing the row's own task gets wrong

The row's discovery task asks for

> a classic `dataBar` with `cfvo type="min"`/`type="max"` over data **spanning zero**, twinned to an
> `x14:dataBar` stating `autoMin`/`autoMax`

and its very next sentence says

> §4 makes the two readings differ **whenever `min(V) > 0` or `max(V) < 0`** — `autoMin` is
> `min(0, min(V))`.

**Those two sentences do not agree, and the second is the right one.** Over data spanning zero,
`autoMin = min(0, min(V)) = min(V)` and `autoMax = max(0, max(V)) = max(V)`: the classic pair and
the twin's resolve to the same two numbers, both candidate readings draw the same bar, and an export
of that column answers nothing. A workbook carrying only the shape the task's first sentence names
would therefore be an input that cannot settle the row it was authored for.

So this one carries **both**, and says which is which rather than leaving a rig operator to notice:

| block | data | `min`/`max` | `autoMin`/`autoMax` | readings |
|---|---|---|---|---|
| `A2:A6` | `20, 40, 60, 80, 100` | 20 and 100 | **0** and 100 | **differ** — `min(V) > 0` |
| `B2:B6` | `-100, -50, 0, 50, 100` | −100 and 100 | −100 and 100 | **coincide** — the row's own words, kept as the **control** |
| `C2:C6` | `-100, -80, -60, -40, -20` | −100 and −20 | −100 and **0** | **differ** — `max(V) < 0` |

`A` and `C` are the two arms the row's own condition names. `B` is the control, and it is not
decoration: "the bars look the same" is what *both* readings predict for it, so it is the column
that separates "the reading is X" from "the export did not reproduce the rule at all" — the same
role the control column plays in the Open 2 and Open 4 probes.

**Every bar is `axisPosition="automatic"`, solid, `minLength="0" maxLength="100"`.** §5.9's
`automatic` bullet is the only branch whose geometry is a function of where zero falls between
barMin and barMax, so it is the branch on which the two candidate resolutions are visible in a
content stream at all: under `none` both readings draw `[0, p(v)]` from the leading edge, while
under `automatic` a `min(V) > 0` column either anchors every bar at `p(barMin)` or drops the anchor
to `p(0)` and draws an axis line there. Solid rather than gradient because a solid bar is one
rectangle in the exported page where a gradient is an axial shading — the same choice the Open 6 and
Open 11 inputs make.

## The second sheet — the same row's `xm:f` arm

Sheet **`Fx`** carries the other shape the row's amendment names: a classic `dataBar` whose twin
states its thresholds through `xm:f` rather than through `@type`.

```xml
<x14:cfvo type="formula"><xm:f>$B$1</xm:f></x14:cfvo>
<x14:cfvo type="formula"><xm:f>$B$1*2</xm:f></x14:cfvo>
```

That element shape is **desktop Excel's own**, measured on Excel 16.0 build 20326: driving a data
bar's `MinPoint.Modify` at `xlConditionValueFormula` makes Excel write the threshold **twice** — a
classic `<cfvo type="formula" val="$B$1"/>` and the `x14:cfvo`/`xm:f` pair above, with no leading
`=` in either carrier.

**The two carriers here disagree on purpose, and Excel's own output does not.** Excel writes the
classic pair and the `xm:f` pair stating the *same* two thresholds, which is a file no reading of
this row can be taken from: both answers draw the same bar. That agreeing shape is
`spec/fixtures/CF/cfvo-formula`'s block `C`, where it belongs. Here the classic pair is
`min`/`max` — 20 and 100 over `A2:A6` — and the twin's `xm:f` pair resolves to `$B$1` = 30 and
`$B$1*2` = 60, so the bars' lengths say which pair was read. `B1` holds 30 and sits outside the
rule's `@sqref`, so it takes no part in the rule's own statistics.

## How ground truth will be obtained

**Queued to the FS-13 oracle rig** (registered 2026-11-27, `docs/ops/oracle-rig.md` §1, pinned build
16.0.20326.20144-CC). A README names a front, not an owner, and nothing dispatches on it.

What the rig run has to do: open these bytes under FS-13 §2.2's settings, export to PDF, and read
each bar's **zero anchor and length** off the content stream — not off a screenshot, for the reason
the Open 6 run records: the anchor is the minimum value's own bar width, which does not depend on
how the axis line is rendered. Then, per sheet:

- **`Probe`** — a family of bars anchored at `p(barMin)` across `A` means the classic pair stands; an
  anchor at `p(0)` with an axis line at the leading edge means the twin's `autoMin` replaced it. `C`
  must answer the same way at the other end, and `B` must look identical under either.
- **`Fx`** — bar lengths consistent with thresholds 20/100 mean the classic pair stands; lengths
  consistent with 30/60 mean the `xm:f` pair replaced it.

Encode the answer in §1's twin-merge bullet, extend the override in `CfTwinMerge.Override`, and
delete the row. If the answer is "the twin's pair replaces the classic pair", §4's `autoMin`/`autoMax`
rows become reachable and the interim `approximated` occurrence this module counts today goes with
them.

The driver to extend is `tools/oracle-probe/fs04-open-1-8.ps1`, which already opens these workbooks
for its `verdicts` verb.

**Row 13's discovery task asked for the zero-spanning block alone until this directory was authored,
and it no longer does.** The correction is the row's own — its next sentence already stated the
condition that makes that block inert — so it was made in FS-04 on RE-1179 rather than left as a
difference between what the FS describes and what this directory holds. Nothing normative moved:
the reading, the documented fallback and the interim `approximated` occurrence are untouched, and
the row stays open.

## Excel verdict: opens

Observed on Excel 16.0 build 20326 by opening the committed bytes read-only: the package loads
without a repair prompt, both sheets are present, and Excel resolves three conditional-formatting
rules on `Probe` and one on `Fx`. That is a file-level statement about these bytes and **not** an
answer to the open decision. See `spec/excel-verdicts.json`.

These are the bytes the rig must run (SHA-256
`97355362ce92a0f5558db7df53a7dc423ab1e075391e8301411e14cee5e98f4b`). Regenerate them and every
document that quotes that hash is vouching for a file that no longer exists, which is what
`Fs04ProbeEvidenceTests` fails the build over.

## Expectation at this milestone

None. This directory holds no `expected.ir.json` and asserts no rendering: a probe input is not a
specimen of anything. `CfProbeFixtureTests` pins the markup — the values, the cfvo types, the twin
ids and the ranges — because a queued probe input that drifted before its rig run would answer a
different question than this file describes.

## Provenance

Generated by `tests/Rendlio.Ooxml.Tests/CfProbeFixtures.cs` (`CfProbeFixtures.X14CfvoTwin`) on the
tracked deterministic packer — zip entries in fixed order, every entry timestamped 1980-01-01, and
**stored rather than deflated**, so repacking yields identical bytes on any runtime
(`spec/fixtures/README.md` §4). No theme part, and every colour an explicit `@rgb`, for the reason
`spec/fixtures/README.md` §3 gives.

It is the only probe input in the `CF/open-*` family with two sheets. It has to be: the row names
two twin shapes, and putting them on one sheet would make every bar on it answer two questions at
once.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.997**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.998**. With the text the box is 0.939: the letters are
Carlito's and not Calibri's.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```
