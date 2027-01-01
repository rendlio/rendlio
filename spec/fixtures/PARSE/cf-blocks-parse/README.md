# PARSE/cf-blocks-parse

**Exercises:** FS-04 §1 (source model) and §2 (data structures) — the conditional-formatting
XML → `CfBlock`/`CfRule`/`Cfvo`/spec-record mapping — reached through FS-01 §3's
`conditionalFormatting*` and `extLst` rows and landing on FS-01 §4.1's
`Sheet.ConditionalFormatting`.

**Registered under:** `F-PARSE-worksheet` (FS-01 — "streamed worksheet parse: rows, cells, cols,
sheetFormatPr").

### Why that feature and not an `F-CF-*` one

CF blocks are **worksheet content parsed by this front**. FS-01 §3 puts
`conditionalFormatting*` and `extLst` in the worksheet element's document-order list, and the
mapping FS-04 §1–§2 states is implemented here because a single streamed forward pass cannot
hand a raw subtree across a module boundary. The `F-CF-*` ids belong to FS-04's **evaluation**
front — they carry the statuses for matching, statistics, dxf composition and paint, none of
which this fixture reaches. Registering the fixture under one of them would attach a coverage
claim to a module that has not landed.

Parsing itself is therefore nearly **report-invisible**: no W25xx code (that range is FS-04's), and — because
every rule in this fixture is representable — two occurrences and no more. Of the eighteen rules that state a type
and nothing else, a data bar and an icon set ask for what only their missing element could say, and Excel prints
something else than the plain cells there (FS-04 §5.9, §5.10). That is asserted, not assumed:
`A_faithful_CF_parse_reports_only_the_two_rules_that_say_nothing_of_themselves`.

## Intent

One worksheet whose **four `conditionalFormatting` blocks and one `extLst`** carry every shape
FS-04 §1 names, so a single forward read has to get all of them right at once.

| markup | what it pins |
|---|---|
| block 1 `sqref="A1:B10 D2:D20"` | §1: "`@sqref` is a space-separated list of A1 ranges" — two, order-bearing |
| block 1 priorities `3,1,5,2,8,11,12,6,7,4,9` | §1/§3: document order is recorded; the ascending sort is **FS-04 §3 step 2's** |
| 9 × `cellIs` | §5.1's operand grammar: number (sign, decimal, exponent), quoted string with `""`, `TRUE`/`false`, a cell reference, a function call, and a sheet-qualified reference |
| the four `$` spellings `$B$7`, `B7`, `$B7`, `B$7` | FS-04 §2's `CfOperand.ColAbsolute`/`.RowAbsolute`. §5.1 shifts an operand's row/column parts that carry **no** `$` by the evaluated cell's Δ and holds the parts that carry one, so all four spellings of one address have to reach the model distinguishably. **FS-01 §4.2 was amended for this**: its old blanket "`$` markers are accepted and discarded" made all four arrive as the same bare `CellRef`, and §5.1 was unimplementable from the record. §4.2 now states the discriminator instead — a reference naming a *fixed area* (a cell address, a merge, a hyperlink target, this sheet's own `@sqref`) discards them; the one reference that is *shifted* keeps them |
| `cfRule/@dxfId`, `@stopIfTrue` | §1's attributes, recorded verbatim — the reader stores the id and resolves nothing, so `xl/styles.xml` supplying the two `dxf`s changes what it records not at all. A *missing* dxf is §3 step 6's W2504 and belongs to a fixture of FS-04's, not to this one (§Provenance) |
| block 1 `colorScale` | §1: "2–3 cfvo + equal count color"; the three colours reach `@rgb`, `@theme` and `@indexed` |
| block 2 `sqref="C1:C10"` `dataBar` | `@minLength`/`@maxLength`/`@showValue` all **omitted**, so §1's 10/90/1 must be produced |
| block 2 `dataBar/color rgb="00638EC6"` | FS-01 §6.7: "the `@rgb` alpha nibble pair is ignored" — the fill resolves opaque |
| block 2 `cfRule/extLst/x14:id` | the classic side's half of §1's twin key, read into `CfRule.TwinId` (FS-04 **Open 10 (c)**) — and read there and nowhere else, so it is also the decoy that pins the x14 carrier list against a uri-blind reader |
| block 1 `iconSet` | `@iconSet`, `@showValue`, `@reverse` stated; `@percent="1"` must reach nothing (§1: "ignored") |
| `cfvo/@gte="0"` | §1's one cfvo flag whose default is 1 |
| block 3 `sqref="F1:F18"` | one minimal `cfRule` per `ST_CfType` — **all 18** round-trip the enum in one read. `@type` and `@priority` only, bar the `cellIs` rule, which also states `@operator`: desktop Excel refuses the package over that one omission and over none of the other seventeen (§Provenance) |
| block 4 `sqref="H1:H5"` | the attributes the other blocks leave defaulted, stated: `@aboveAverage="0"`, `@equalAverage`, `@stdDev`, `@rank`, `@percent`, `@bottom`, `@text`, `@timePeriod` |
| block 4 `colorScale` `cfvo type="formula"` | §4: `@val="42"` resolves to a number and states no formula; `@val="A1+1"` does not resolve, and since RE-1177 its text reaches `Cfvo.Formula` verbatim instead of being dropped. The null `Val` is still what FS-04 keys W2501 on — what changed is that the text §4 has to hand the engine is now in the model beside it |
| sheet `extLst`, sparkline `ext` | a uri FS-04 §1 does not name: left alone, no carrier entry. The uri is the decoy's whole job; the `x14:sparklineGroup` inside it is there because an empty `x14:sparklineGroups` is refused by Excel (§Provenance), and its `xm:sqref` is `D1`, outside every `sqref` on the sheet |
| sheet `extLst`, CF `ext` twin 1 | §1's whole x14 read list — `@minLength="0"`, `@maxLength` **omitted**, `@border`, `@gradient`, `@direction`, `@negativeBarColorSameAsPositive`, `@negativeBarBorderColorSameAsPositive`, `@axisPosition`, three child colours, `autoMin`/`autoMax` |
| sheet `extLst`, CF `ext` twin 2 | an `x14:iconSet` with an `xm:f` cfvo and an `x14:cfIcon`, in a rule that states no `@priority` and a set that does not say `@custom`: read into the model whole, and neither a rule of its own nor a custom set (§1, §5.10) |
| `xm:sqref` after the rules | the range half of §1's twin key, and it arrives **after** the rules it scopes |
| twin 2 `xm:sqref="E1:E5"` | no classic block addresses `E1:E5`, so no classic rule carries this twin's `@id` — the shape §1's unmatchable-twin case (W2514) is read against. The parse only records it; the match itself is FS-04's |

### The contamination case, which is the point of the fixture

FS-04 §1 says "when an x14 twin exists, x14 attributes override the classic ones (including
minLength/maxLength)" — and that override is **FS-04's**, not the parse's. The fixture is built
so a merge performed here would be visible and wrong:

- the **classic** `dataBar` states no `@minLength`, `@maxLength` or `@showValue`, so §1's classic
  defaults are 10 / 90 / 1;
- its **x14 twin** states `minLength="0"` and omits `@maxLength`, whose x14 default is 100.

So a reader that merged at parse would come back 0 / 100 and nothing downstream could tell the
file had ever said otherwise. `The_x14_lengths_never_reach_the_classic_dataBar` asserts both
sides: classic 10/90/1, carrier 0/`null`. The carrier's `MaxLength` is deliberately `null`
rather than 100 — materialising §1's x14 default would make an absent attribute
indistinguishable from an explicit one, after which §1's own override rule would replace the
classic 90 with a number no producer wrote.

**The same reading now covers five more attributes.** `@border`, `@gradient`, `@direction`,
`@axisPosition` and `@negativeBarColorSameAsPositive` were materialised at their x14 defaults and
are nullable as of **RE-623**, which is when §1's merge landed and needed to tell an omitted
attribute from a stated one. Two of the five are the observable case: §1's classic default column
gives `axisPosition` **none** and `negativeBarColorSameAsPositive` **1** where the x14 defaults are
`automatic` and `0`, and those two between them draw an axis line and paint negative bars
sRGB(255,0,0) on data §5.9 otherwise renders as plain leading-edge bars in the positive colour. This
fixture's twin states all five, so what it pins is the other half — a stated value reaching the
merge intact.

**And the merge itself is now asserted against this workbook**, from
`tests/Rendlio.Layout.Tests/CfTwinMergeTests.cs`: twin 1 merges onto the `C1:C10` rule (0 / 90 / 1,
border, solid, RTL, middle axis) and twin 2 draws W2514 for the failed match. The fixture stays registered under `F-PARSE-worksheet` — it is still FS-01's parse fixture,
the golden-level pinning of §5.9's bars belongs to `CF/data-bar-x14`, and REG005 credits a fixture
for being referenced by a test wherever that test lives.

## Ground truth

**Not an oracle fixture, and it does not need to be.** Every row above is a rule FS-04 §1–§2 or
FS-01 §3/§4.2/§6.7 **states in words** — attribute names, defaults, child counts, the operand
grammar, the colour ladder — so the assertions are read off the FS rather than measured from
Excel. Nothing here depends on an unstated Excel behaviour, which is exactly why this fixture can
be authored ahead of the oracle rig.

One fact about Excel **is** on file, and it is about the bytes rather than about any reading:
desktop Excel **opens** this workbook at 16.0.20326, which it did not when the fixture landed.
That is a claim about openability, not about rendering, so it takes no expectation here with it —
§Provenance has the four causes it was refused over and what each fix was.

Two things the FS did **not** state were reached while building it. Both have since been settled,
and this fixture already held every shape either reading needed:

- **FS-04 Open 9, resolved** — a classic-only `dataBar` had no stated value for the members §1 gives
  defaults only on the x14 element (`Gradient`, `Border`, `Direction`, `AxisPosition`,
  `NegativeSameAsPositive`, `NegativeBorderSameAsPositive` and the four nullable colours). §1 now
  carries a *classic* default column, measured on the oracle rig — `gradient` 1, `border` 0,
  `axisPosition` **none**, `negativeBarColorSameAsPositive` **1**, `direction` context — and two of
  those five **reversed** what had been implemented from the x14 defaults.
  `A_classic_dataBar_takes_the_classic_defaults_for_the_members_with_no_classic_source` asserts it
  here; the remaining five keep §1's x14 defaults, which are still the only values the spec states
  for them — `NegativeBorderSameAsPositive` true and the four colours null.
- **FS-04 Open 10, resolved** — three facts §1/§5 named that §2's records could not hold:
  `negativeBarBorderColorSameAsPositive` (§5.9 renders from it, `DataBarSpec` had no member), the
  sheet part of a §5.1 `cellref` operand (`CfOperand.Ref` is a sheet-less `CellRef`), and the
  classic side's `x14:id` GUID that §1's twin match keys on. None was coerced while it was open,
  which is why the resolution cost this fixture no new markup: §1/§2 gave the first a
  `DataBarSpec.NegativeBorderSameAsPositive` (with a `NegativeBorderColor` beside it), put the
  second out of scope at M1 with W2501 reworded to say so, and keyed the twin match on
  `CfRule.TwinId` **and** `xm:sqref` — and the shapes all three read against were already here.
  The two `DataBarSpec` members and `CfRule.TwinId` landed in the parse front on **RE-151**, so
  the assertions below describe the amended §2. The operand is unchanged: it still comes back a
  verbatim `Expression`, which is what lets FS-04 refuse it rather than retarget it at the wrong
  sheet.

## Assertions

`tests/Rendlio.Ooxml.Tests/CfBlocksFixtureTests.cs`, one per row of the table above, plus:

- `All_eighteen_ST_CfType_values_round_trip_the_enum` — compared against `Enum.GetValues`, so an
  enum member added later cannot leave a type unreachable from markup.
- `Every_resolved_colour_is_opaque` — every classic and x14 colour the fixture resolves, in one
  assertion.
- `A_rule_stating_no_optional_attribute_takes_FS_04_1s_defaults` and
  `The_attributes_the_other_blocks_leave_defaulted_come_back_as_written` — §1's default column
  asserted from both directions, so a reader that hard-coded a default instead of reading the
  attribute fails one of them.
- `An_ext_the_CF_module_does_not_own_yields_no_carrier_entry` — two decoys a uri-blind reader
  would claim.
- `The_classic_rule_keeps_its_half_of_FS_04_1s_twin_key_on_TwinId` and
  `A_rule_stating_no_twin_ext_carries_no_TwinId` — §1's twin key from both ends: exactly one of
  the sheet's rules carries a `TwinId`, it is the `dataBar` on `C1:C10`, and it agrees with the
  x14 half's `@id` case-insensitively on the same ranges. A second rule carrying the GUID would be
  §1's W2514, which is FS-04's to raise and not this reader's, so the assertion is over every rule
  rather than over that one.
- `A_faithful_CF_parse_reports_only_the_two_rules_that_say_nothing_of_themselves` — no warning, no
  `F-PARSE-worksheet` `skipped`/`unsupported`, and of the `F-CF-*` ids the data bar and the icon set, once each.
- `Reading_the_fixture_twice_yields_deep_equal_models_and_identical_reports` and
  `Reading_the_fixture_under_any_current_culture_changes_nothing` (de-DE, tr-TR, ar-SA) — FS-01
  §7. This fixture leans on the culture rule harder than most: `-2.5` and `1E3` are operands and
  `val="50"`/`val="33"` are cfvo thresholds, so under de-DE an ambient-culture read turns `-2.5`
  into −25.

The shapes this fixture deliberately does **not** hold — a rule with no `@type` or no positive
`@priority`, a `dataBar` that cannot fill `DataBarSpec`, an `sqref` token that names no cell, an
attribute value outside its declared set — are in
`tests/Rendlio.Ooxml.Tests/ConditionalFormattingReaderTests.cs`. Keeping them out is what lets
this fixture assert that a faithful parse reports nothing else; a fixture carrying both could not.

The whole-band `sqref` forms (`A:C`, `1:3`) are there too rather than here, and for a different
reason: they are faithful — expanded to the extent **FS-01 §4.6 states**, which is also what
FS-04's W2509 and §8 cap expect to receive — but Excel spells a whole-column CF
`A1:A1048576`, so a fixture claiming to be a document a producer could write should not carry
them. Both spellings are pinned to the same extent in
`A_whole_band_sqref_token_expands_to_the_extent_FS_01_4_6_states`.

## Provenance

Hand-authored OPC package, generated by
`tests/Rendlio.Ooxml.Tests/ParseFixtures.cs` (`BuildConditionalFormatting`) over
`tests/Rendlio.Harness/ZipBuilder.cs`. Seven parts — `[Content_Types].xml`, `_rels/.rels`,
`xl/workbook.xml`, `xl/_rels/workbook.xml.rels`, `xl/worksheets/sheet1.xml`, `xl/styles.xml` and
`xl/theme/theme1.xml`. 3.8 KB, well inside CONTRIBUTING.md's 200 KB limit.

**Desktop Excel opens it — `opens` at Excel 16.0.20326**, observed with
`dotnet run --project tools/fixture-verdicts -- probe --path spec/fixtures/PARSE/cf-blocks-parse/input.xlsx`
and recorded in `spec/excel-verdicts.json`. It did **not** at first. The package as it landed with
RE-28 was refused, and the ledger's gate caught that within hours; RE-168 bisected the refusal to
**four independent causes** and regenerated the bytes, and every fix was chosen so no assertion
above moves — none did. What changed, and why each was necessary (per-construct tables, the
constructs that turned out **not** to be causes, and the leave-one-out that closes the count at
four: the unpublished oracle-probe record cf-blocks-parse-refusal):

| cause | fix |
|---|---|
| `xl/theme/theme1.xml` omitted `a:ea`/`a:cs` beside `a:latin`, which `CT_FontCollection` requires | both added, `typeface=""` — FS-01 §6.4 states no reading for either |
| the same part wrote `<a:fmtScheme/>` empty, where `CT_StyleMatrix` gives each of its four style lists a minimum of three entries | filled with the same `phClr` placeholder `PARSE/rich-text-escapes` uses; read by nothing |
| two `cfRule/@dxfId` named `dxf`s **no part supplied** — the package had no styles part at all | `xl/styles.xml` added, carrying the `<dxfs count="2">` the attributes name. A missing styles part is not itself a cause; the dangling reference is |
| the third block's minimal `cellIs` rule stated no `@operator` | `operator="equal"` added — the only one of the eighteen Excel objects to, and the attribute alone is enough (a `formula` without it still refuses) |
| the sparkline decoy's `x14:sparklineGroups` was empty | one `x14:sparklineGroup` added; the decoy's job is its uri, which is untouched |

`xl/styles.xml` is read by nothing here — FS-01's front does not parse styles, and FS-04 §3 step 6,
where a `@dxfId` resolving to nothing becomes W2504, is the evaluation module's — so it changes no
expectation above. It is what lets `dxfId="0"` and `dxfId="1"` stay stated, which is the shape FS-04
§1 names and this fixture pins; deleting them would have been the smaller diff and the worse fixture.

The theme part exists because FS-04 §1's last bullet requires every `color` element resolved to
sRGB "by Rendlio.Model per FS-01 before this module runs", and one of the colour-scale stops is
`@theme="4"`. Without a theme the resolution would take §6.7's substitution path and the
assertion would prove the opposite of what it claims. Its twelve `a:clrScheme` slots are all
`a:srgbClr` and every `@tint` is omitted, so the expected values are the slots verbatim — the
tint arithmetic has its own fixture, `STY/theme-tints`, and re-deriving it here would couple two
unrelated assertions.

Zip entries are written in a fixed order with every entry timestamped 1980-01-01, so repacking
twice yields identical bytes. `ParseFixtureTests.The_committed_fixture_still_matches_its_generator`
compares the committed bytes against a fresh build, so the two cannot drift apart silently.

Rebuild the bytes to look at them:

```
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 \
  --filter FullyQualifiedName~FixtureRegeneration
```

then review the diff and commit.

## Expectation at this milestone

Exit **0**: every rule is representable, so the read produces no warning and no feature
occurrence beyond the `F-PARSE-worksheet` `rendered` entry the streamed pass records for a sheet
it read as written (FS-09 §3 shows that one in diagnose mode only).

`expected.ir.json` is deliberately absent: nothing here reaches the IR. Conditional formatting
becomes IR ops in FS-04 §7's paint order, which is the evaluation front's, and pinning golden IR
now would pin a pipeline this fixture is not about.
