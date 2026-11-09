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
   about id 5 specifically rather than about the run: the workbook also names §16's aliased ids, and
   those do warn. Id 5 is deliberately one of §16.3's machine-composed ids, so this also carries
   that section's suppression rule — the file said what it wanted, so nothing was composed from a
   machine and no W2112 is owed.
3. `The_reserved_number_ids_resolve_to_General_and_are_reported_approximated` — ids 23–26 →
   `General`, each with its own W2103.
4. `The_reserved_date_ids_resolve_to_the_East_Asian_fallback_and_are_reported_approximated` — the
   two groups inside 27–36, which §16.2 aliases onto **different** ids: 27–31 and 36 → id 14's
   `m/d/yyyy`, and **32–35 → id 21's `h:mm:ss`**, the long *time* id. Each with its own W2103, and
   each with a W2112 as well, because ids 14 and 21 are both machine-composed and an alias carries
   that with it. The split is the assertion — this block read as one date range until RE-34 read
   Excel's own writer renumbering 32–35 onto id 21. (§16's other reserved block, 50–58, is outside
   this workbook's 0–49 range and is pinned by `BuiltInFormatCodesTests`.)
5. `The_accounting_ids_resolve_to_the_codes_section_16_now_pins_for_them` — ids 41–44 against the
   four accounting codes §16 pins, **not** against `General`, and with no W2103 at all. This is the
   assertion FS-02 **OPEN-12** said would flip, flipped: §16 printed no row for these four and
   forbade inventing one, and now pins all four from the `numFmt` elements Excel's own writer
   materialises on save. Only **42 and 44** report a W2112 — they embed the machine's currency
   symbol and 41 and 43 do not, which is the finest-grained consequence of §16.3 in this fixture.
6. `The_pinned_accounting_and_elapsed_ids_resolve_to_the_codes_section_16_prints` — ids 37–40 and 47
   against §16's strings verbatim: `#,##0_);(#,##0)`, `#,##0_);[Red](#,##0)`, `#,##0.00_);(#,##0.00)`,
   `#,##0.00_);[Red](#,##0.00)`, `mm:ss.0`. All four of 37–40 end section 1 with the `_)` skip and
   none carries a literal space; §16.1 records that these five rows pin Excel's spelling against
   ECMA-376 §18.8.30's, because both differences print. None of the five warns, and none is
   machine-composed — which is exactly why §16.1 treats their disagreement with the standard as a
   transcription question rather than a locale one.
7. `The_fallback_ids_are_reported_once_each_and_graded_against_FS_02s_feature` — the **exact set** of
   fourteen W2103 messages (23–36, one each, wording and severity from FS-02's own row) *and* the
   exact set of twenty-two W2112 messages, one `approximated` occurrence of `F-NUM-builtin` carrying
   both deviation sentences, no `rendered` occurrence of it, and exit 1. This is §16's cardinality
   rule, "emit W2103 once per id", §16.3's identical rule for W2112, and §5's carrier row placing
   both emitters at this resolution rather than inside `Compile`. Ten ids are in both sets — 27–36,
   aliased and machine-composed at once — which is how the fixture holds §16.3's "one id can owe
   both". Id 5 is the control on the other side: machine-composed, but overridden by the workbook's
   own `numFmt`, so it reports nothing.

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
