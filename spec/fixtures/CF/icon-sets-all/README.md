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
| 18 | `3Triangles` | an **x14 set name on a classic `@iconSet`**, where Excel does not know it: the traffic lights, and **W2508** |
| 19 | `3Stars` | |
| 20 | `5Boxes` | |
| 21 | `3TrafficLights1` | `@gte` **at its default** over a value equal to a threshold |
| 22 | `3TrafficLights1` | the same with `gte="0"` on both thresholds |
| 23 | `3Arrows` | `@reverse` |
| 24 | `3Flags` | `showValue="0"` |
| 25 | `3Signs` | `showValue="1"`, the control for row 24 |
| 26 | `3Symbols` | the value classes §5.10 gives no icon |
| 27 | `7Bogus` | an unknown set name — the traffic lights, and **W2508** |
| 28 | `4Rating` | three cfvos against four icons |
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

### Rows 18, 19, 20 and 27 — a name the classic element does not have

`3Triangles`, `3Stars` and `5Boxes` are the x14 element's, and `7Bogus` is nobody's; it is spelt like a set
rather than like a typo, because W2508's subject is a name a file could plausibly carry. Excel draws
`3TrafficLights1` for each. Row 20 states five thresholds, of which the two past the third light have no
effect.

### Row 28 — a threshold short

Three value objects against `4Rating`'s four icons. The position without one is taken above zero, whatever
the scale: one bar for the 0 in `A28`, four for every other cell. That is Excel's page for these bytes
(FS-04 §5.10).

### Row 29 — the custom-icon twin

The classic rule carries `extLst/ext[@uri="{B025F937-…}"]/x14:id`, and the sheet's own `extLst`
holds the x14 half: an `x14:cfRule` of the same id and `xm:sqref`, whose `x14:iconSet` states an
`x14:cfIcon`. Neither the icon list nor the `xm:f` cfvo beside it is on FS-04 §1's read list, so §1's
merge matches the twin and routes its unread content to §5.10 — **W2507**, `F-CF-icon-custom`
`approximated` — while the rule keeps rendering from its classic `@iconSet`. The flag changes what
the report says, not what is drawn: `A29..E29` draw `3Symbols2` at `0, 0, 1, 2, 2`.

## Ground truth

FS-04 §5.10, W2507's and W2508's rows in the Warning-codes table, and the `F-CF-icon-set` and
`F-CF-icon-custom` registry entries. The glyphs are `spec/icons/cf-icons.json`, whose `README.md` says how
they were made. Targeted assertions in `tests/Rendlio.Layout.Tests/IconSetsAllFixtureTests.cs`; the
semantics on their own in `CfIconSelectionTests` and the box in `CfIconBoxTests`.

**`expected.ir.json`** is the canonical IR of this workbook's pages, written by `CfPageTests` and compared
with them in three cultures.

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

## Expectation at this milestone

- Twenty-nine rules come back at priorities 1–29 in row order, and all of them are drawn.
- Each row's five cells select the `idx` its icon count's line of the table above gives, and the
  glyph id its set names at that position.
- Rows 21/22 answer `0, 1, 1, 2, 2` and `0, 0, 1, 1, 2`; row 23's glyphs are row 1's mirrored.
- Row 24's cells suppress the cell's text ops and row 25's do not.
- `C26`, `D26` and `E26` render no icon; `A26` and `B26` do.
- **W2508** (info) fires four times, for rows 18, 19, 20 and 27, each with the name the file states.
- Nothing is raised for row 28.
- **W2507** fires once, at `Icons!A29:E29`, naming `3Symbols2`; `F-CF-icon-custom` is recorded
  `approximated`, count 1; and row 29 still draws `3Symbols2`.
- `F-CF-icon-set` is recorded `rendered`, count **29**, with no detail.

## Against Excel's page

Measured on 2026-12-29 against Excel's export of these bytes (build 16.0.20625): structural similarity
of page 1, with Excel's own column widths and row heights put under this engine's page, because the
grid is another module's. The whole page: **0.960**. The box round everything on it that is not text —
fills, borders, bars, icons, sparklines: **0.944**. Every glyph is there, in its place, its shape and
its colours. Excel prints them as small pictures whose edges are soft, and here they are outlines with
sharp ones. With the text the box is 0.821: the letters are Carlito's and not Calibri's.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.
