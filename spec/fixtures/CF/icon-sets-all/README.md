# CF/icon-sets-all

## Intent

FS-04 §5.10 end to end: every row of its built-in table, the threshold walk over each of them, the
two flags an `iconSet` rule carries, the value classes the section gives no icon, and the three rule
shapes it does not apply.

One sheet, `Icons`. Twenty-nine `conditionalFormatting` blocks, one per row, each stating a single
`iconSet` rule at a `@priority` equal to its row and covering that row's five cells `A..E` and
nothing else. So a rule, the cells it answers for and its priority are all the same number, and
nothing here depends on FS-04 §3 step 5's one-per-kind claiming — that is `CF/priority-stop`'s
subject, and a fixture asserting glyph ids should not also be asserting which of two rules produced
them.

## The values, and why they are the same on almost every row

Every row holds `0, 25, 50, 75, 100` in `A..E`, except the two `@gte` rows (below) and row 26. §4
computes a rule's statistics over its own range union, which here is that row alone, so **`min = 0`
and `max = 100` for all of them** — and a `percent p` threshold resolves to exactly `p`. That is
what lets the table below give an expected `idx` per row from the thresholds alone.

The thresholds are chosen so the five values reach **every** position of the row's set:

| icons | thresholds | idx across `A..E` |
|---|---|---|
| 3 | `percent 33`, `percent 67` | 0, 0, 1, 2, 2 |
| 4 | `percent 25`, `percent 50`, `percent 75` | 0, 1, 2, 3, 3 |
| 5 | `percent 20`, `percent 40`, `percent 60`, `percent 80` | 0, 1, 2, 3, 4 |

A set whose top or bottom glyph no cell selected would leave that position of §5.10's table asserted
by nothing.

Every rule states `n` cfvos for its `n` icons, and **the first is `percent 0`** — §5.10's convention,
which the walk never reads because its `i == 0` clause answers true on its own.

## The rules

| row | `@iconSet` | what the row is for |
|---|---|---|
| 1 | `3Arrows` | §5.10's table, three-icon sets |
| 2 | `3ArrowsGray` | |
| 3 | `3Flags` | |
| 4 | *absent* | §1's `@iconSet` default, `3TrafficLights1` — the only place in the tree where it decides what is drawn |
| 5 | `3TrafficLights2` | |
| 6 | `3Signs` | |
| 7 | `3Symbols` | |
| 8 | `3Symbols2` | |
| 9 | `4Arrows` | four-icon sets |
| 10 | `4ArrowsGray` | |
| 11 | `4RedToBlack` | |
| 12 | `4Rating` | the correct-count control for row 28 |
| 13 | `4TrafficLights` | |
| 14 | `5Arrows` | five-icon sets |
| 15 | `5ArrowsGray` | |
| 16 | `5Rating` | |
| 17 | `5Quarters` | |
| 18 | `3Triangles` | an **x14 set name on a classic `@iconSet`** — §5.10's table "is the resolver domain" and lists all three, so these resolve and render like any other row rather than reaching W2508 |
| 19 | `3Stars` | |
| 20 | `5Boxes` | |
| 21 | `3TrafficLights1` | `@gte` **at its default** over a value equal to a threshold |
| 22 | `3TrafficLights1` | the same with `gte="0"` on both thresholds |
| 23 | `3Arrows` | `@reverse` |
| 24 | `3Flags` | `showValue="0"` |
| 25 | `3Signs` | `showValue="1"`, the control for row 24 |
| 26 | `3Symbols` | the value classes §5.10 gives no icon |
| 27 | `7Bogus` | an unknown set name — **W2508**, rule not applied |
| 28 | `4Rating` | three cfvos against four icons — **Open 32**, rule not applied, no warning code |
| 29 | `3Symbols2` | an `x14:cfIcon` twin — **W2507**, `F-CF-icon-custom` approximated, classic set still rendered |

### Rows 21 and 22 — the `gte` boundary

Both hold `0, 33, 50, 67, 100` and state their thresholds as **`num 33` and `num 67`**, not
`percent`. `v = t` at both thresholds at once is the whole subject of these two rows and it is the
one reading `@gte` changes; a `percent` threshold would put §4's `min + p/100 × (max − min)`
arithmetic between the test and its subject.

Row 21 omits `@gte` (FS-04 §1 defaults it set) and answers `0, 1, 1, 2, 2`. Row 22 clears it on both
cfvos and answers `0, 0, 1, 1, 2` — the two cells sitting exactly on a threshold step back a
position and the other three do not move.

### Row 23 — `reverse`

Row 1's set, values and thresholds with `@reverse="1"`. §5.10: "glyph = icons[n−1−idx] (thresholds
unchanged)", so `idx` is row 1's answer cell for cell — `0, 0, 1, 2, 2` — and only the glyph is
mirrored: `arrow-up-green, arrow-up-green, arrow-side-yellow, arrow-down-red, arrow-down-red`. A
reading that reversed the thresholds instead would draw the same five glyphs against different
indices, which is why the assertions state both.

### Row 26 — the value classes

`A26` and `B26` hold `0` and `100`, so the row's statistics are every other row's. `C26` is the
**text** `50`, `D26` is `TRUE` and `E26` is `#N/A`. §5.10: "Non-numeric cells get no icon" — those
three resolve to no icon plan at all, while the same rule draws over `A` and `B`. The text is spelt
as a number on purpose: a cell a reader sees as 50 still carries no numeric value.

### Rows 27 and 28 — the two shapes §5.10 declines

`7Bogus` is spelt like a set rather than like a typo. W2508's subject is a name a file could
plausibly carry — a set from a later Excel, or a producer's own — and a name no schema would admit
would suggest the code is about malformed markup rather than about an unknown member of a known
vocabulary.

Row 28 states three value objects against `4Rating`'s four icons. §5.10 requires `n` cfvos for `n`
icons and says nothing about a rule that writes a different number, so its `idx` walk has an index
it can neither bound nor dereference. **FS-04 Open 32's documented fallback** is that the rule is
not applied, counted `unsupported` against `F-CF-icon-set` with a detail naming both counts, and
that **no warning code is raised** — FS-04's Warning-codes table has no row for the shape and §5's
ban on inventing a W25xx is absolute. Row 12 is the same set with the right number of cfvos, which
is what makes row 28 about the count.

### Row 29 — the custom-icon twin

The classic rule carries `extLst/ext[@uri="{B025F937-…}"]/x14:id`, and the sheet's own `extLst`
holds the x14 half: an `x14:cfRule` of the same id and `xm:sqref`, whose `x14:iconSet` states an
`x14:cfIcon`. Neither the icon list nor the `xm:f` cfvo beside it is on FS-04 §1's read list, so §1's
merge matches the twin and routes its unread content to §5.10 — **W2507**, `F-CF-icon-custom`
`approximated` — while the rule keeps rendering from its classic `@iconSet`. The flag changes what
the report says, not what is drawn: `A29..E29` draw `3Symbols2` at `0, 0, 1, 2, 2`.

## Ground truth

FS-04 §5.10 — its built-in table, its semantics paragraph, its rendering paragraph — together with
W2507's and W2508's rows in the Warning-codes table, Open 32, and the `F-CF-icon-set` and
`F-CF-icon-custom` registry entries. The glyph geometry behind each id is
`spec/icons/cf-icons.json`, whose provenance is `spec/icons/README.md`: original artwork, a faithful
reading of each id's plain meaning rather than a copy of Excel's, with the calibration of shape and
colour against the oracle rig recorded as FS-04 **Open 15**.

Targeted assertions in `tests/Rendlio.Layout.Tests/IconSetsAllFixtureTests.cs`; the semantics on
their own in `CfIconSelectionTests` and the rendering constants in `CfIconBoxTests`. No golden IR:
§5.10's box is a function of the cell rectangle, which FS-03 owns, so what this fixture pins is the
resolved plan and the report.

**RE-665 assembled §7's pipeline and still could not draw the page.** That child landed
`CfSheetEvaluation`, the interval index, W2509 and `CfCellPaint` — which does place this fixture's
glyphs, against a cell rectangle it is handed — but §7 iterates `sheet.RenderedCells`, which FS-03 §4
and §6 decide, and FS-03's pagination has not landed: nothing in the tree can say which cells are on
a printed page, so no rectangle exists to hand it. What RE-665 pins here instead is
`CfSheetEvaluationTests.Two_pipelines_over_one_fixture_emit_and_report_identically`, and, in
`CfCellPaintTests`, that a glyph is placed against the cell box rather than the interior and follows
the cell's own `@vertical` — §5.10's two placement facts, checked in page coordinates for the first
time.

## Provenance

Hand-authored bytes, generated by `tests/Rendlio.Ooxml.Tests/CfFixtures.cs`
(`CfFixtures.IconSetsAll`). **Stored, not deflated** — as every generated fixture in this tree now
is, through `ZipBuilder.BuildStored`; `spec/fixtures/README.md` §"A generated fixture is packed
**stored**, never deflated" carries the invariant and the reason. This sheet is where it was
noticed first: it is past the size where .NET 8's and .NET 10's deflate implementations disagree,
and the generating assembly multi-targets, so a deflated file could not satisfy
`The_committed_CF_bytes_are_what_the_generator_produces` under both runtimes at once. Storing keeps
the SHA-256 below a fact about the fixture rather than about whichever runtime last packed it. No theme part, for the reason `spec/fixtures/README.md` §3 gives — no
rule here names a theme colour, and every glyph colour comes from the asset. No `@dxfId` anywhere
either: an `iconSet` rule claims no facet in FS-04 §6, so a dxf on one would be markup nothing
reads, and the fixture would then need the `dxfs` record that
the unpublished oracle-probe record cf-blocks-parse-refusal §4.2 measured desktop Excel refusing a
package for missing.

## Excel verdict: opens

Observed, not assumed — the ledger row in `spec/excel-verdicts.json` records the build. Three of
this workbook's `@iconSet` values are outside the classic `ST_IconSetType` enumeration (`3Triangles`,
`3Stars`, `5Boxes` are the x14 extension's, and `7Bogus` is nobody's) and row 28's cfvo count is not
its set's, so the open is worth having recorded: desktop Excel loads the package without repairing
it.

That the file **loads** is all this verdict claims. What Excel *draws* for rows 18–20, 27 and 28 is
not measured here and is not what this fixture asserts — Open 32's discovery task is the run that
would answer it for row 28.

## Expectation at this milestone

- Twenty-nine rules come back at priorities 1–29 in row order.
- Each row's five cells select the `idx` its icon count's line of the table above gives, and the
  glyph id its set names at that position.
- Rows 21/22 answer `0, 1, 1, 2, 2` and `0, 0, 1, 1, 2`; row 23's glyphs are row 1's mirrored.
- Row 24's cells suppress the cell's text ops and row 25's do not.
- `C26`, `D26` and `E26` render no icon; `A26` and `B26` do.
- **W2508** fires once, at `Icons!A27:E27`, with FS-04's own wording and `7Bogus` in its `{name}`
  hole; row 27's cells match no rule.
- Row 28's cells match no rule and **nothing at all is raised** for it — the sheet carries exactly
  two warnings, W2507 and W2508.
- **W2507** fires once, at `Icons!A29:E29`, naming `3Symbols2`; `F-CF-icon-custom` is recorded
  `approximated`, count 1; and row 29 still draws `3Symbols2`.
- `F-CF-icon-set` is recorded `rendered`, count **27**, with no detail, and `unsupported`, count
  **2**, with a detail naming FS-04 §5.10.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.
