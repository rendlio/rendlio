# CF/sparkline-line

**Exercises:** FS-04 §9's **line** branch — §9.4's vertices at slot centres and its linear value-to-y
mapping, §9.5's marker family and colour ladder, §9.4's x axis over data that spans zero, and the
`gap`/`span` pair of §9.3 over the *same* data, which is the only way to see that the two arms differ.
Plus §9.1's "the group's attributes and colours are shared by every sparkline in it" at golden level:
the last group holds two.

**Registered under:** `F-CF-sparkline-line` (FS-04 — "line sparklines (x14 sparklineGroup, default
type)").

**Assertions:** `tests/Rendlio.Layout.Tests/SparklineFixtureTests.cs` and
`tests/Rendlio.Ooxml.Tests/SparklineReaderTests.cs`.

## The four groups

One sheet, `Line`. Every source row is `A..F`, every host is in column **H** — four columns clear of
the widest range, so a host is never mistaken for a data cell in a screenshot. Column H is 24
characters wide and every row is 48 pt tall, both stated, so a golden assertion is about §9.4's
arithmetic and not about a default nobody wrote down.

| host | source | group states | what it turns on |
|---|---|---|---|
| H1 | `A1:F1` = −40, 10, 55, 100, 25, −15 | `lineWeight="1.75"`, `markers`, `high`, `low`, `first`, `last`, `negative`, `displayXAxis`, all eight colours | §9.5's **whole ladder at once** — A1 is the first point *and* negative, F1 is the last point *and* negative, D1 is the high point — and §9.4's axis at a zero that is neither edge of the plot area |
| H2 | `A2:F2` = 10, _, 30, 40, _, 60 | `displayEmptyCellsAs="gap"` | the polyline **broken** at B2 and E2: three subpaths, not one |
| H3 | `A3:F3` = the same six cells | `displayEmptyCellsAs="span"` | the polyline **joined** across them: one subpath of four vertices |
| H4, H5 | `A4:F4`, `A5:F5` | `markers="1"`, all eight colours, **no `@type`** | one group, two sparklines: §9.6 owes **two** occurrences, and §9.1's measured default — an absent `@type` is `line` |

## Why H2 and H3 hold the same numbers

`gap` and `span` differ in exactly one thing: whether the pen is lifted at an empty point. Two rows
with different data could not show it — a reader would be comparing two pictures rather than one
difference. With identical data the two hosts' op lists differ in their `M`/`L` commands and in
nothing else, which is what `SparklineFixtureTests` asserts.

## Blank means an absent `<c>`

B2, E2, B3 and E3 carry no `<c>` element at all rather than an empty one. FS-01 §4.1 makes the two
the same thing, and the absent spelling is what a producer writes.

## Excel verdict

**opens.** Probed with `tools/fixture-verdicts -- probe` on the committed bytes against desktop Excel
16.0.20326; Excel opened it without a repair prompt. Nothing in it is meant to be refused: every
element and attribute is one Excel's own writer emits
(the unpublished oracle-probe record FS-04-sparklines §3), the one construct measured to make Excel
refuse a package — an `xm:f` that is a function — is deliberately in no fixture (§7 of that record,
and `CF/sparkline-unsupported`'s README), and a group that states no `@type` is the shape Excel
itself writes for a line group.
