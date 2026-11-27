# LAY/scale-clamp

**Exercises:** FS-03 §5.3 **step 1** — the fixed-scale branch: `s = clamp(pageSetup/@scale default
100, 10, 400)`, with `W3002` when the clamp moves the value. And the branch step 1 is *not* taken
on: a sheet whose `sheetPr/pageSetUpPr/@fitToPage` is set, where `@scale` has no meaning at all.

**Registered under:** `F-LAY-scale` (FS-03 — "fixed scale 10–400"). `F-LAY-fit` is a different
feature and a different child: steps 2–7 search against §6.3's strip and band counters, which need
the grid and the print area that pagination owns. This fixture's `FitMode` sheet is what that child
will read; here it pins only that step 1 stays out of its way.

## Intent

**Four sheets, both sides of every bound.**

| sheet | markup | what it pins |
|---|---|---|
| `TooLarge` | `scale="500"` | FS-03's own fixture row: **400 + `W3002`**. |
| `TooSmall` | `scale="5"` | the other bound: **10 + `W3002`**. |
| `InRange` | `scale="250"` | the control arm — 250, and **no** warning. |
| `FitMode` | `pageSetUpPr/@fitToPage="1"` with `scale="500" fitToWidth="2" fitToHeight="0"` | step 1 skipped entirely: no clamp, no `W3002`, no `F-LAY-scale` occurrence. |

### Why `InRange` exists

A clamp is only observable next to a value it must not touch. Without the control arm, a resolver
that warned on *every* stated scale — or that clamped 250 to 100 — would pass a fixture made only of
out-of-range sheets. The inclusive bounds themselves (10 and 400 exactly) are pinned in
`PageSetupResolutionTests` rather than here, because a workbook stating them adds two more sheets
and no new rule.

### Why `FitMode` states a scale it does not want

The sheet's file says `scale="500"` — the same value that clamps on the three sheets before it — and
`fitToPage="1"`. §5.3 step 1 is the **only** step that reads `@scale`, so this sheet must neither
clamp nor warn, and a resolver that clamped first and branched afterwards would emit a third
`W3002` here. `fitToHeight="0"` is stated for the same reason: §5.3 step 2's default is **1**, and
`0` means that axis is unconstrained, so a resolver that read an absent target as `0` — or a `0` as
"absent" — would be wrong in one direction or the other and the two shapes have to be
distinguishable in one workbook.

### The seam this fixture measures

`ResolvedPageSetup.ScalePercent` is **final if and only if `FitToWidth` is `null`**. On the three
fixed-scale sheets it is the clamped answer; on `FitMode` it is 100, which is not a placeholder —
it is what §5.3's own search yields before any axis constrains it (step 5 gives `sX = 100` for
`fw = 0`, step 6 the same for `fh = 0`, and step 2 makes `s = 100` when both are zero). The
fit-mode child narrows it with a `with` expression and reshapes nothing.

### What is deliberately absent

- **No manual page breaks.** §5.3 step 3 ignores them in fit mode and raises `W3005`, which is that
  child's rule and not step 1's. Stating breaks here would put a warning in this fixture's expected
  report that nothing in it implements.
- **No theme part**, for the reason `spec/fixtures/README.md` §3 gives.

## Ground truth

**Not an oracle fixture.** The clamp range, the default and the warning are all stated by FS-03
§5.3 step 1 in so many words; nothing here is a measurement of Excel.

**`scale="500"` is out of contract for Excel's own UI**, which offers 10–400 — that range is exactly
what §5.3 clamps to — while `CT_PageSetup/@scale` is an `xsd:unsignedInt` with **no facets**, so the
bytes stay schema-valid. Probed: Excel 16.0.20326 **opens** this package with no repair prompt, so
the range is an application constraint and not a schema one. The clamp has to be implemented
regardless — a producer that is not Excel can write the attribute, and FS-03 states the rule for it —
but it is worth writing down that authoring the case cost nothing: the fixture is an ordinary
workbook, not one of `spec/fixtures/README.md` §1's refused-by-design category.

What Excel *prints* for such a file is a separate question this fixture does not answer and §5.3
does not leave open: the section states the clamp outright, so there is no OPEN row here.

**`expected.ir.json` is here.** It was deliberately absent for two milestones — §5 resolves a
`ResolvedPageSetup` and emits no IR at all — and §12's page assembly (RE-657) backfilled it. What
the golden adds is that the clamped scale reaches the ink: §5.3's factor multiplies every block-space
offset once (`PagePlacement.ScaleFactor`), so the clamp is visible in each page's drawn coordinates
rather than only in a resolved field, and a clamp that let 500 through would move every `xPt` and
`yBaselinePt` on the affected sheets. Four pages, all `612 × 792`. No row is grown by §3.2 (the run
records no `F-LAY-row-auto` occurrence), so **OPEN-3** cannot re-baseline it.

### Desktop Excel verdict

Declared in `spec/excel-verdicts.json` — see that row and `spec/fixtures/README.md` §3 for what the
verdict means and how it was obtained.

## Assertions

`tests/Rendlio.Layout.Tests/LayoutFixtureTests.cs`, one per sheet plus a workbook-level count
("exactly two `W3002` across all four sheets") and the two shared theories every LAY fixture takes:
a double-run determinism diff, and the rule that every warning names the sheet that caused it.

The clamp is additionally pinned against hand-built carriers in `PageSetupResolutionTests`,
including the inclusive bounds and the `fitToPage="0"` / absent-`pageSetUpPr` shapes that must take
the fixed branch. What this fixture adds is the round trip through FS-01's parse.

## Provenance

Hand-authored OPC package, generated by `tests/Rendlio.Ooxml.Tests/LayoutFixtures.cs`
(`ScaleClampSheets`) over `tests/Rendlio.Harness/ZipBuilder.cs`. Nine parts —
`[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`, `xl/_rels/workbook.xml.rels`, four
worksheets and `xl/styles.xml`. Well under CONTRIBUTING.md's 200 KB limit.

Zip entries are written in a fixed order with every entry timestamped 1980-01-01, so repacking twice
yields identical bytes.

Rebuild the bytes to look at them:

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration.Rewrites_the_LAY
```

then review the diff and commit. Changing the bytes without refreshing
`spec/excel-verdicts.json` fails the ledger gate with `XLV032`.

## Expectation at this milestone

Exit **1**, and two warnings: one `W3002` on `TooLarge` and one on `TooSmall`, both `info` per
FS-03's own severity column. **The 1 is the `F-LAY-scale` `approximated` occurrence's, not the
warnings'** — measured through the CLI on 2026-11-27: since RE-1148 FS-09 §4 has a floor at `warn`
and neither `info` entry reaches the verdict, while `approximated` is §4's other disjunct and is
untouched by the floor. Before RE-1148 the warnings would have earned the same 1 on their own, so
the exit code stopped being attributable to them and started being attributable to the occurrence;
the number did not move. `InRange` and `FitMode` contribute nothing.
