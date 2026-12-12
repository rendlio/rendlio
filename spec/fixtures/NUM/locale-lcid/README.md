# NUM/locale-lcid

**Exercises:** FS-02 §15 — the `[$` currency-literal `-` LCID-hex `]` modifier: the literal emitted
verbatim at the modifier's position, the LCID selecting the **section culture**, and all four
numbered rules (high-bit strip → W2103, the two system formats → W2110, the snapshot miss → W2104,
and §15.4's 26-culture set).

**Registered under:** `F-NUM-locale` (FS-02).

## Intent

Thirteen cells, one format code and one value per cell from `A1` down. Two values across the
thirteen, both borrowed from §18 — `1234.5` for every numeric cell (rows 43–44's own value) and
serial `44927` for every date one (row 27's) — so a difference between two cells is attributable to
the modifier and nothing else. `A11` is the one exception: `44927.75` is the same day at 18:00, and a
system *time* format has to have a time to show.

| cell | value | format code | expected | W-codes | why it is here |
|---|---|---|---|---|---|
| `A1` | `44927` | `[$-407]dddd, d. mmmm yyyy` | `Sonntag, 1. Januar 2023` | — | §18 **row 27** |
| `A2` | `1234.5` | `[$€-407]#,##0.00` | `€1.234,50` | — | §18 **row 43** |
| `A3` | `1234.5` | `[$-409]#,##0.00` | `1,234.50` | — | §18 **row 44**, and the empty currency literal |
| `A4` | `1234.5` | `[$USD -409]#,##0.00` | `USD 1,234.50` | — | §15's "possibly multi-char, e.g. `USD `", at the modifier's position |
| `A5` | `1234.5` | `$#,##0.00` | `$1,234.50` | — | §15's "a bare `$` outside a modifier is always a literal" |
| `A6` | `1234.5` | `[$-41F]#,##0.00` | `1.234,50` | — | rule 4 at §15.4's **twenty-sixth** row, tr-TR |
| `A7` | `1234.5` | `[$-0463]#,##0.00` | `1,234.50` | W2104 | rule 3 — an LCID outside the 26, engine culture |
| `A8` | `1234.5` | `[$-04010409]#,##0.00` | `1,234.50` | W2103 | rule 1 onto an LCID rule 4 **resolves** |
| `A9` | `1234.5` | `[$-04010463]#,##0.00` | `1,234.50` | W2103, W2104 | rule 1 onto an LCID rule 3 **misses** |
| `A10` | `44927` | `[$-F800]` | `Sunday, January 01, 2023` | W2110 | rule 2's system long date, in the **engine** culture |
| `A11` | `44927.75` | `[$-F400]` | `6:00:00 PM` | W2110 | rule 2's system time |
| `A12` | `44927` | `[$-1F800]` | `Sunday, January 01, 2023` | W2103, W2110 | rule 1 composed with rule 2 |
| `A13` | `44927` | `[$-F800]dddd, mmmm dd, yyyy` | `Sunday, January 01, 2023Sunday, January 01, 2023` | W2110 | **OPEN-9** — the spelling Excel itself writes |

**The rules compose in the order §15 numbers them, and that is what `A8`, `A9` and `A12` pin.** Rule
1 is not a fourth branch beside rules 2–4; it decides *which* LCID they read. `[$-04010409]` is
therefore a strip onto `0409` — reported W2103, `F-NUM-locale` `approximated` — and then rule 4's
ordinary en-US hit, not a rule-3 miss on a value no snapshot could carry. `A9` and `A12` are the same
composition landing on rule 3 and rule 2 instead, so no single reading of rule 1 explains all three.

**Row 27 proves the §15.4 snapshot end to end.** Its German month and day names can only come from
`CultureData.g.cs`'s de-DE row, reached through the `[$-407]` modifier — nothing else in the pipeline
holds them, and the engine culture stays en-US throughout. `A2` is the same claim through the number
path instead: de-DE's separators are the mirror image of en-US's, so `€1.234,50` and `1,234.50` on
the same value differ only by the modifier. `A6` closes the set at §15.4's last row.

**`A7` is the twenty-seventh culture.** `0463` (ps-AF) is a real LCID and is deliberately not in
§15.4's 26, so it takes rule 3: the engine culture, and a W2104 that names it. Adding a
twenty-seventh row is an FS-02 §15.4 edit and a regeneration of `CultureData.g.cs`, never a change to
this fixture — `ExpectedStrings.Culture` refuses to resolve a tag the engine cannot. The stronger
half of the 26-boundary claim is a sweep rather than a cell:
`CultureSnapshotRenderingTests.Exactly_26_LCIDs_resolve_anywhere_in_the_16_bit_space` walks the whole
16-bit LCID space and finds exactly 26 keys over 26 distinct rows.

**`A13` is the one cell whose expectation is a documented fallback rather than a settled rule, and
it is here to be visible.** §15 rule 2 pins one fixed pattern per system format and says it renders
in the engine culture; it does not say *where* the pattern goes. Rendlio splices it in at the
modifier's position, because replacing the tokens a workbook wrote would be a fidelity loss with no
W-code to report it (FS-00 §3). Excel writes `[$-F800]` *beside* its own pattern, so under the splice
reading the long date prints twice — which is what `A13` states. **FS-02 OPEN-9** now carries both
halves of the question (the per-culture pattern and the placement) and names this cell's group as
what its probe re-points. Both readings emit W2110 and grade `approximated`, so nothing is silent
either way.

## Ground truth

**FS-02 §18 rows 27, 43 and 44 — normative and Excel-verified — plus §15's four numbered rules and
§15.4's committed culture snapshot.** The three §18 cases carry a `row` field, and
`Fs02WorkedExamplesTests` reads §18's table out of `docs/FS/FS-02-number-formats.md` and checks the
value, the format code and the expected string against it in both directions, so the FS document is
the oracle for those three and this README is not a second copy that can drift.

Everything else is §15's own text against the snapshot: the separators, month names and designators
come from `src/Rendlio.NumberFormats/CultureData.g.cs`, which `tools/gen-cultures` wrote from .NET's
culture database and which is **committed and is the source of truth** (FS-02 §1,
the unpublished culture-snapshot note). **There is no oracle for the two system formats.** What desktop
Excel expands `[$-F800]`/`[$-F400]` to, per culture and per placement, is FS-02 **OPEN-9**; the
patterns this fixture asserts are the ones §15 rule 2 prints, shipped as the documented fallback and
reported W2110 + `approximated` at the expansion site
(`FormatSectionScanner.SystemLongDatePattern`, `.SystemTimePattern`, `.ExpandSystemFormat`).

**W2103's wording is §16's, and this path fills its two holes with its own facts.** FS-02's
Warning-codes table gives the code one template — `Built-in numFmtId {id} approximated with '{code}'`
— and assigns it to two unrelated paths. For §15 rule 1 the arguments are the LCID the modifier wrote
and the modifier spelling of the LCID actually used (`[$-0409]`), which is what was asked for and
what it was approximated with. `LocaleModifierTests` pins both.

## Deferrals recorded

- **The end-to-end tier — reading the code out of `input.xlsx`.** Every case carries a `cell`
  binding and the workbook carries the codes for exactly this, but the chain that resolves
  `cellXfs/@numFmtId` → `numFmt/@formatCode` is FS-01 §6.3's, and no call site joins it to this
  engine until FS-03 wires layout. Until then `ExpectedStringsFixtureTests` states the code and the
  value in JSON and cross-checks both against the generator, which is double entry rather than an
  oracle.
- **The report tier — W2103/W2104/W2110 as published warnings and `F-NUM-locale` statuses.** FS-02 §1
  keeps `Rendlio.Report` out of this leaf module: the engine returns `FormatDiagnostic`s and the
  FS-03 adapter maps them onto `ReportBuilder.Warn` / `.Add`. What this fixture asserts is the exact
  multiset of W-codes each cell produces **and the `F-NUM-locale` occurrences they carry** — the
  `features` array of the six cells whose diagnostics have a status (`A8`–`A13`; `A7`'s W2104 carries
  none, per §1's index). That the adapter reports them once per distinct cache key is §5's rule and
  is pinned by `CompiledFormatCacheTests`. W2110's published template **is** a valid composite
  format string: FS-02 spells its either/or `[$-{{F800\|F400}}]`, doubled braces being
  `string.Format`'s escape, so it renders as `[$-{F800|F400}]` with no hole to fill. The
  single-brace spelling FS-02 published first threw on this fixture's own W2110 cells and was
  repaired in FS-02's table (a maintainer decision); `NumberFormatWarningsTests` now pins every published row
  as formattable. The emitter here passes no message argument, which is what the escaped wording
  declares.
- **`ar-SA` digit shaping.** §15.4 keeps ar-SA numerals Latin in M1, which is the snapshot's
  contract; no cell here is about it, and nothing in this fixture adds shaping.

## Provenance

`input.xlsx` is written by `tests/Rendlio.Harness/NumFixtures.cs` — six OPC parts, one `numFmt` per
distinct code, one `cellXfs` entry and one cell per row, each carrying its own value written
round-trip (`"R"`) in the invariant culture. `ExpectedStringsFixtureTests` cross-checks the code and
the value of every case against the generator, and `Every_code_a_fully_asserted_fixture_carries_is_
reached_by_a_case` checks the other direction. ZIP entries are written in a fixed order with every
entry timestamped 1980-01-01, so the bytes are reproducible; `NumFixtureRegeneration` compares the
committed bytes against what the generator produces, and `spec/excel-verdicts.json` pins them by
SHA-256.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.NumberFormats.Tests --filter FullyQualifiedName~NumFixtureRegeneration
```

Then review the diff, re-probe the workbook and refresh `spec/excel-verdicts.json`.

## Excel verdict: opens

Measured, not assumed: `spec/excel-verdicts.json` records it from a `tools/fixture-verdicts probe`
run against local desktop Excel, and the row names the build that observed it. The run settles more
than the load, because six of these thirteen codes are spellings a reader would reasonably doubt:

- **A high-bit LCID loads** — `[$-04010409]`, `[$-04010463]` and `[$-1F800]` are all in this
  workbook, so §15 rule 1's input is not a code Excel refuses to open.
- **An LCID outside §15.4's snapshot loads** — `[$-0463]` opens, so rule 3 is reached from a
  workbook Excel accepts rather than only from a hand-written code.
- **Both system formats load, alone and beside a pattern** — `[$-F800]`, `[$-F400]` and
  `[$-F800]dddd, mmmm dd, yyyy` all open.

The probe answers only "does the file load". What Excel *prints* for the two system formats is a
different question and is FS-02 **OPEN-9**; nothing in this fixture claims an answer to it.

## Expectation at this milestone

All thirteen cases run **render tier** through `ExpectedStringsFixtureTests`: each asserts the exact
segment list and the exact multiset of W-codes. The three §18 cases additionally assert the value
class, the colour override (none) and the hash eligibility every Number and Date rendering carries
(§2, §17), and are re-asserted independently by `Fs02WorkedExamplesTests` against the FS document.
`A1`–`A6` assert an empty warning multiset — a resolved locale modifier is a faithful rendering and
emits no diagnostic at all (§1).
