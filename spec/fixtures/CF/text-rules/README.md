# CF/text-rules

## Intent

FS-04 §5.2 — `containsText`, `notContainsText`, `beginsWith`, `endsWith` — in four blocks, one per
question the section asks.

### A: the fold and the needle's position

`A1:A13`, all four types at priorities 1–4, needle `AL`, and **none of them carries `stopIfTrue`** —
so every cell runs the whole list and its matched set answers all four questions at once. That is
what makes "`notContainsText` is the exact negation of `containsText`" a property the fixture can
falsify rather than two assertions that happen to agree. Same shape, and the same reason, as
`CF/blanks-errors`.

| cell | value | S (§5.2) | contains | beginsWith | endsWith |
|---|---|---|---|---|---|
| `A1` | absent | `""` | — | — | — |
| `A2` | `AL` | `AL` | ✓ | ✓ | ✓ |
| `A3` | `al` | `al` | ✓ | ✓ | ✓ |
| `A4` | `ALPHA` | `ALPHA` | ✓ | ✓ | — |
| `A5` | `REAL` | `REAL` | ✓ | — | ✓ |
| `A6` | `hALo` | `hALo` | ✓ | — | — |
| `A7` | `A L` | `A L` | — | — | — |
| `A8` | `""` (empty inline string) | `""` | — | — | — |
| `A9` | `12` | `12` | — | — | — |
| `A10` | `FALSE` | `FALSE` | ✓ | — | — |
| `A11` | `TRUE` | `TRUE` | — | — | — |
| `A12` | `#VALUE!` | `#VALUE!` | ✓ | — | — |
| `A13` | `#DIV/0!` | `#DIV/0!` | — | — | — |

`A3` is the whole of the case fold: it differs from `A2` in nothing else. `A4`/`A5`/`A6` put the
needle at the start, at the end and in the middle, so `beginsWith` and `endsWith` are separable from
`containsText` in both directions; `A7` is the near miss that keeps the comparison ordinal.

The needle is two characters and is **`AL` rather than something only a text cell could hold**, so
every value class §5.2's table names reaches a verdict on it: `FALSE` holds it and `TRUE` does not,
`#VALUE!` holds it and `#DIV/0!` does not. A needle no boolean and no error could match would leave
those two rows of the table asserted only by cells that answer "no".

### B: the Number row, which §5.2 derives rather than reads

`B1:B6`, `containsText "2024"` at priority 10 and `containsText "4.5"` at priority 11.

| cell | value | S | `"2024"` | `"4.5"` |
|---|---|---|---|---|
| `B1` | `2024` | `2024` | ✓ | — |
| `B2` | `20241` | `20241` | ✓ | — |
| `B3` | `12024` | `12024` | ✓ | — |
| `B4` | `2023` | `2023` | — | — |
| `B5` | `45292`, under a short-date `cellXf` | `45292` | — | — |
| `B6` | `2024.5` | `2024.5` | ✓ | ✓ |

**`B5` is FS-04 Open 3's own cell.** The serial is 1 January 2024, and the `cellXf` at index 1
applies built-in `numFmtId` 14 — so the cell *displays* a 2024 date while its General rendering is
`45292`. §5.2 says the cell text of a number is "the cached value formatted with the General format,
invariant locale", which is the row's documented fallback, so at this milestone `B5` does **not**
match. Open 3's discovery task is to open this workbook in Excel and look at that one cell; whichever
way it goes, the answer is read off `B5` alone.

**`B6` and the `"4.5"` rule are the "invariant locale" half.** Only `B6` can match that needle, and
only while the decimal separator is a point: under any comma-decimal culture General writes
`2024,5` and the match disappears. It is in the fixture rather than only in a unit test because
"invariant" is a claim about the shipped derivation, not about a constructor argument.

### C: the empty needle

`C1:C4`, all four types again at priorities 20–23, each with `text=""`. §5.2 gives this its own
sentence — "empty T: contains/beginsWith/endsWith match every cell including Blank; notContainsText
matches none" — so the block holds a blank (`C1`, absent), a text (`C2`), a number (`C3`) and an
error (`C4`), and the expectation is the same for all four cells.

### D: the absent needle — FS-04 Open 23

`D1:D4`, the same four types at priorities 30–33 with **no `@text` attribute at all**, over the same
four values column C holds. The attribute is optional in ECMA-376's `CT_CfRule` but Excel writes it
for every text rule it authors, so the shape only exists in a hand-authored file — which is why the
row's discovery task asked for one and why this block is it.

§5.2 defines `T = @text` and then says only what an *empty* `T` does. Reading absent as empty is not
a small inference: it would make three of these four rules match **every** cell of `D1:D4`. So the
documented fallback refuses the rule — it matches nothing, `notContainsText` included — and says so,
counting `F-CF-text-match` `unsupported` once per rule.

**C and D are deliberately identical but for the attribute**, which is what makes the open row
answerable by inspection rather than by authoring a new workbook: whatever Excel highlights in one
and not the other *is* the difference between an absent needle and an empty one.

## Ground truth

FS-04 §5.2, and FS-02 §11/§13 for the cell text of a number, a boolean and an error. Targeted
assertions in `tests/Rendlio.Layout.Tests/TextRulesFixtureTests.cs`; no golden IR, because this front
produces resolved facets rather than display-list ops.

The fold itself is `Rendlio.Layout.CfTextFold`, whose pinned divergence set is FS-04 OPEN-12; this
fixture uses only ASCII, so none of the five code points in that row is reachable here.

## Provenance

Hand-authored bytes, generated by `tests/Rendlio.Ooxml.Tests/CfFixtures.cs`
(`CfFixtures.TextRules`). No theme part, for the reason `spec/fixtures/README.md` §3 gives.

No `<formula>` child on any rule, though Excel writes a derived one
(`NOT(ISERROR(SEARCH("AL",A1)))`) beside every text rule it authors. FS-04 §5 ignores those children
for every type but `cellIs` and `expression`, so their absence changes nothing asserted here — and
their presence would make the file's semantics turn on a child §5 says is not read.

## Excel verdict: opens

Observed, not assumed: the unpublished oracle-probe record FS-04-cf-evaluation-fixture-load §7 records
the run at **Excel 16.0.20326** with FS-13 §2.2's settings. Nothing in this workbook is meant to be
refused. Three constructs in it are new to the `CF/` fixtures and all three load: a second `cellXf`
applying built-in `numFmtId` 14, `cfRule/@text=""` (block C), and a text rule with no `@text` at all
(block D).

That run answers only whether Excel *loads* these bytes. Whether Excel *matches* the same cells is
FS-04 Open 3, Open 12 and Open 23, and all three are still open.

## Expectation at this milestone

- Column A's matched set is the table above, with `notContainsText` matching exactly the cells
  `containsText` does not.
- `B1`, `B2`, `B3` and `B6` match `containsText "2024"`; `B4` and `B5` do not.
- `B6` alone matches `containsText "4.5"`.
- Every cell of `C1:C4` matches `containsText`, `beginsWith` and `endsWith`, and none matches
  `notContainsText`.
- No cell of `D1:D4` matches anything.
- Evaluating the sheet raises no warning and reports `F-CF-text-match` twice over: `rendered` ten
  times, once per rule that states a needle, and `unsupported` four times, once per rule in block D.
  The count is the number of *rules*, not of the cells they matched.

## Rebuilding

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

Then re-probe the ledger row — changing the bytes fails `fixture-verdicts check` with `XLV032` until
a human confirms the verdict still holds.
