# LAY/paper-orientation

**Exercises:** FS-03 §5.1 (the paper-size table, its Letter default, the explicit-dimension
override, and the unknown-code substitution with `W3001`) and §5.2 (orientation and the landscape
swap). Two rules that produce *nothing* ride along and are asserted as silence: §5.5's four
"ignored silently" attributes, and §10's screen-only artefacts.

**Registered under:** `F-LAY-paper` (FS-03 — "Paper size, explicit paper dimensions, orientation").
`F-LAY-margins` has no fixture of its own: §5.4's whole surface is a unit conversion and a preset,
and its one genuinely undecided shape — a `pageMargins` present with an attribute absent, FS-03
**OPEN-18** — is markup Excel refuses outright, so it is pinned against the carrier rather than
against a workbook (see "What is deliberately absent" below).

## Intent

**Four sheets, four states of §5.1's decision.**

| sheet | markup | what it pins |
|---|---|---|
| `A4Landscape` | `paperSize="9" orientation="landscape"` | FS-03's own fixture row: pages are **841.89 × 595.28 pt**. Also carries every §10 artefact. |
| `UnknownCode` | `paperSize="99"`, no explicit dimensions | §5.1's substitution: **Letter + `W3001`**. Also carries all four of §5.5's silently-ignored attributes. |
| `ExplicitDimensions` | `paperSize="99" paperWidth="210mm" paperHeight="297mm"` | "both present … they override the code": A4 portrait, and **no** `W3001`. |
| `Default` | `<sheetData/>` only | `Sheet.Print` is null and §5's defaults stand: Letter portrait, 100%, the Normal margin preset. |

### Why the unknown code appears twice

`paperSize="99"` is in ST_PageSetup's lexical space (`xsd:unsignedInt`) and in no row of §5.1's
table. Stated alone it is the substitution branch; stated *with* both dimensions it must be
ignored entirely. A resolver that consulted the table before the attributes would substitute Letter
on the third sheet and warn — which is a page of the wrong size and a warning the file did not
earn, and neither is visible if the two cases are not in one workbook.

### The two silences, and why they are non-vacuous here

A test that asserts "this produced no report entry" says nothing unless the file is known to state
the thing. Both are therefore read out of the container's own bytes before the report is examined
(`LayoutFixtureTests`, `LayoutFixtureRun.Part`).

- **§5.5's silently-ignored row.** `UnknownCode` states `horizontalDpi="600"`, `verticalDpi="600"`,
  `copies="3"` and `usePrinterDefaults="0"`. §5.5: "no PDF semantics; PNG dpi comes from FS-10
  options; ignored silently". The sheet's whole §5 contribution has to be one `W3001` and the three
  per-sheet occurrences — no second warning, no fifth entry. (FS-03 spells the last attribute
  `@useprinterDefaults`; the schema spells it `usePrinterDefaults`, and the file uses the schema's
  spelling because it has to open.)
- **§10's screen-only artefacts.** `A4Landscape` carries `sheetPr/tabColor`, a frozen `pane` with a
  `selection`, `zoomScale`/`zoomScaleNormal`, `topLeftCell`, `view="pageBreakPreview"` and
  `showGridLines="0"`. §10: "a no-op is not a deviation, so these produce no feature occurrence and
  no warning". The sheet's report has to read exactly like a plain A4 landscape sheet's.
  `showGridLines="0"` is the sharp one: it is the *screen* toggle, and §7 governs printing solely
  through `printOptions/@gridLines`, so `PrintGridlines` must be false here for §7's reason and not
  for the screen's.

### What is deliberately absent

- **No `printerSettings*.bin`.** §10 names it, but its relationship type is one FS-01 §2.1 does not
  recognise, so the package would take `W1009` and this fixture's exit code would stop being about
  layout. `PARSE/print-settings` omits it for the same reason and leaves its `r:id` dangling; this
  one omits the `r:id` too, so the graph is clean.
- **No half-stated `pageMargins`.** Every sheet with the element states all six attributes.
  Each one is individually required — measured in
  the unpublished oracle-probe record FS-01-merged-overlap-and-print-settings-refusals §3, and it is
  the single cause of `PARSE/print-settings`' refusal — so OPEN-18's per-attribute fallback cannot
  be pinned by a workbook that opens, and is pinned against the carrier instead.
- **No theme part.** Nothing here references a theme colour or a scheme font, so a theme would be a
  part nothing reads. `spec/fixtures/README.md` §3 is the reason that matters: four of the tree's
  five hand-written themes were schema-incomplete and Excel refused every package carrying one.

### A floating-point fact this fixture makes visible

`A4Landscape` states the Normal preset's own inch values (`0.7`, `0.75`, `0.3`), and the resolved
margins are **not** bit-identical to the preset: `0.7 × 72` and `0.75 × 72` land exactly on 50.4 and
54, and `0.3 × 72` lands on 21.599999999999998, one representation step below the double nearest
21.6. Nothing renders differently — the gap is 1.8e-15 pt, far under FS-03's EPS — but it is why
§5.4's preset is held in **points** (`PageSetupResolver.NormalHeaderFooterPt`) rather than as
inches × 72: with the multiplication, two sheets stating the same margin would compare unequal.
The assertions here compare margins within EPS and pin the inequality itself.

## Ground truth

**Not an oracle fixture at this milestone, and it does not need to be.** Every number asserted is
stated by FS-03 §5.1's own table — the codes, the sizes and the two conversion constants — and §5.2
states the swap in words. The one claim about Excel's behaviour that this fixture *could* make and
does not is what Excel prints for an unknown `@paperSize`; §5.1 states the answer (Letter) as a
rule, and OPEN-16 carries the neighbouring question the section leaves open (a paper-dimension pair
that is half-stated or unreadable).

**`expected.ir.json` is here.** It was deliberately absent for two milestones — §5 resolves a
`ResolvedPageSetup` and emits no IR at all — and §12's page assembly (RE-657) is the thing that
produced a document for the canonical serializer to write. What the golden adds over the assertions
above is that the resolved sizes reach the *page*: four pages, whose `widthPt` × `heightPt` are
`841.8898 × 595.2756` (A4 landscape — the swap, in the page object), `612 × 792` (the unknown code
99 falling back to Letter), `595.2756 × 841.8898` (A4 portrait) and `612 × 792`. So §5.2's swap is
pinned as two numbers in the emitted document rather than only as two fields on a resolved record,
and the fallback sheet's page is Letter-sized beside the `W3001` that reports it. No row on any sheet
is grown by §3.2 (the run records no `F-LAY-row-auto` occurrence), so §3.2 step 4's provisional
padding (**OPEN-3**) cannot re-baseline it.

### Desktop Excel verdict

Declared in `spec/excel-verdicts.json` — see that row and `spec/fixtures/README.md` §3 for what the
verdict means and how it was obtained.

## Assertions

`tests/Rendlio.Layout.Tests/LayoutFixtureTests.cs`, one per sheet plus the two silences and a
workbook-level count, driven through `LayoutFixtureRun` — which parses the committed bytes with
`Rendlio.Ooxml` exactly as the engine will and then resolves each sheet through FS-03 §5 with a
**separate** report builder, so an assertion about what §5 contributed cannot be satisfied by an
entry FS-01 recorded for the same workbook.

The rules themselves are additionally pinned against hand-built carriers in
`PageSetupResolutionTests` and against FS-03's own markdown table in `PaperSizeTableTests`. What
this fixture adds is the round trip: a rule that is right in both modules and wrong at the seam
between them is invisible to either module's own tests.

## Provenance

Hand-authored OPC package, generated by `tests/Rendlio.Ooxml.Tests/LayoutFixtures.cs`
(`PaperOrientationSheets`) over `tests/Rendlio.Harness/ZipBuilder.cs`. Nine parts —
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

Exit **1**, and one warning: the `W3001` on `UnknownCode`. Everything else about this workbook is
faithful — three sheets resolve their paper size exactly as stated, all four take §5.4's margins,
and §5.3 step 1 leaves every scale at 100%.
