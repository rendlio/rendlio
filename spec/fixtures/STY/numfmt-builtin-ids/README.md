# STY/numfmt-builtin-ids

**Exercises:** FS-01 §6.3 — the effective number-format resolution: the workbook's own `numFmts`
table, the collision rule that lets a custom entry redefine a built-in id with no warning, and the
id → code step against FS-02 §16's table, including the fallback ids it raises **W2103** for.

**Registered under:** `F-STY-numfmt-table` (FS-01 — "built-in + custom numFmt id mapping") and
`F-NUM-builtin` (FS-02 — "built-in numFmtId 0–58 table incl. reserved fallback"), whose
`approximated` path assertion 7 below is the pin for. FS-02 §16 names this fixture as the carrier of
"the rendered half of FS-01's `STY/numfmt-builtin-ids`"; `NUM/builtins` is the other carrier and
covers what those codes print.

## Intent

One workbook with fifty `cellXfs` entries, one per built-in `numFmtId` **0–49** — FS-02 §16's
implicit range — and one cell per entry, plus a `numFmts` table declaring exactly one entry:

```xml
<numFmts count="1"><numFmt numFmtId="5" formatCode="&quot;OVERRIDE&quot;0.000"/></numFmts>
```

Id 5 is a built-in (`$#,##0_);($#,##0)` per FS-02 §16), so the workbook is redefining one. §6.3
makes that valid and silent: "Custom `numFmts/numFmt` entries map id → code and **override** the
built-in table on collision (valid per ECMA-376; no warning)." The redefined code is deliberately
nothing like the built-in one, so a reader that fell back to FS-02's table could not accidentally
agree with it.

The two things this fixture is built to catch:

- **A spurious W2001.** §6.3's ladder is "custom table first, then the FS-02 §16 built-in table,
  else W2001 + General". Every id here resolves on one of the first two steps, so **no** id may take
  the third. A reader that only knew ids 0–22/37–40/45–49 — the rows §16 prints a code for — would
  raise W2001 for the reserved block 23–36 and for 41–44, which §16's prose ("ids 0–49 are
  implicit") and its feature row ("Built-in numFmtId **0–58** table") both include. Those eighteen
  ids do warn, but with FS-02's **W2103** and about the code substituted — a different claim from
  "this id names nothing", and the one §16 asks for.
- **A lost override.** If the custom entry did not win, id 5 would resolve to FS-02 §16's code and
  the cell would render as currency instead of `OVERRIDE`.

## Ground truth

**FS-01 §6.3 and FS-02 §16, which are normative.** No oracle reading is involved: §6.3 states the
resolution order and the silence of the collision, §16 states which ids are built-in and prints the
code for 32 of them, and its two fallback paragraphs account for the other 27 in the 0–58 space. The
*rendered output* of a cell — what a code prints for a value — is FS-02's `NUM/builtins`, not this
fixture: §6.3 owns the id → code step and stops there.

## Assertions

`tests/Rendlio.Ooxml.Tests/XfResolutionFixtureTests.cs`, all against these committed bytes:

1. `Every_built_in_id_the_numfmt_fixture_uses_resolves_without_a_W2001` — no **W2001** anywhere,
   `F-STY-numfmt-table` is `rendered`, and each `cellXfs[i]` carries `numFmtId = i` and is known to
   `StyleTable.IsKnownNumberFormatId`.
2. `The_custom_entry_wins_over_the_built_in_id_it_collides_with` — `StyleTable.NumberFormats` holds
   exactly id 5, its code is the workbook's, and §6.3's ladder answers `Custom` for it. Asserted
   about id 5 specifically rather than about the run: the workbook also names §16's fallback ids, and
   those do warn.
3. `The_reserved_number_ids_resolve_to_General_and_are_reported_approximated` — ids 23–26 →
   `General`, each with its own W2103.
4. `The_reserved_date_ids_resolve_to_the_East_Asian_fallback_and_are_reported_approximated` — ids
   27–36 → `m/d/yyyy`, each with its own W2103. (§16's other reserved date block, 50–58, is outside
   this workbook's 0–49 range and is pinned by `BuiltInFormatCodesTests`.)
5. `The_unpinned_ids_take_the_reserved_blocks_fallback_and_assert_no_code_string` — ids 41–44 →
   `General` + W2103, and **no code string is asserted for them**. §16 prints no row for these four
   and forbids inventing one; FS-02 **OPEN-12** carries the ECMA-376 §18.8.30 transcription, and
   asserting a code here is the error that open decision exists to prevent. When it lands, this is
   the assertion that flips.
6. `The_pinned_accounting_and_elapsed_ids_resolve_to_the_codes_section_16_prints` — ids 37–40 and 47
   against §16's strings verbatim: `#,##0 ;(#,##0)`, `#,##0 ;[Red](#,##0)`, `#,##0.00;(#,##0.00)`,
   `#,##0.00;[Red](#,##0.00)`, `mmss.0`. Note that only **37 and 38** carry the literal space before
   `;` — FS-01's fixture-table shorthand once called all four "the literal-space forms", which §16's
   own text does not bear out, and §17 reads a literal space as content. None of the five warns.
7. `The_fallback_ids_are_reported_once_each_and_graded_against_FS_02s_feature` — the **exact set** of
   eighteen W2103 messages (23–36 and 41–44, one each, wording and severity from FS-02's own row),
   one `approximated` occurrence of `F-NUM-builtin`, no `rendered` occurrence of it, and exit 1. This
   is §16's cardinality rule, "emit W2103 once per id", and §5's carrier row placing the emitter at
   this resolution rather than inside `Compile`.

The id list and the override's code live in `StyleFixtures.BuiltInNumberFormatIds`,
`StyleFixtures.OverriddenBuiltInId` and `StyleFixtures.OverriddenFormatCode`, which are also what
the generator writes the styles part from — so an assertion cannot outrun the workbook. The code
strings themselves are asserted against FS-02 §16 *the document* by
`tests/Rendlio.NumberFormats.Tests/BuiltInFormatCodesTests.cs`, which reads the section rather than
transcribing it a second time.

## Provenance

Hand-authored OPC package (not produced by Excel), generated by `StyleFixtures` in
`tests/Rendlio.Ooxml.Tests`. Six parts: `[Content_Types].xml`, `_rels/.rels`, `xl/workbook.xml`,
`xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml` and `xl/styles.xml`. ZIP entries are
written in a fixed order with every entry timestamped 1980-01-01, so the bytes are reproducible;
`StyleFixtureTests` compares the committed parts against what the generator produces, part by part.
~3 KB.

Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FixtureRegeneration
```

## Expectation at this milestone

All seven assertions run today. No `expected.ir.json`: the IR of these cells is what the layout
stage produces once it formats values through the codes resolved here, and this fixture's subject is
the resolution, not the rendering.
