# PARSE/plain-excel-exit-0

**Exercises:** FS-01 §2.4 (parts recorded silently), §2.2's three occurrence-only rows, §2.3's
`mc:AlternateContent` skip, §4.6's scoped W1023 and §4.9's data-validation rule — every construct
RE-1148 stopped warning about, in one package.

**Registered under:** `F-PARSE-data-validation`, `F-PARSE-pivot-refresh`, `F-PARSE-defined-names`,
`F-PARSE-mc-compat` (all FS-01). Each is recorded `skipped`, which is the point: the record did not
shrink, only the sentences did.

## Intent

**One claim: `warnings` is empty and the run exits 0.**

Before RE-1148 this same package produced eleven warnings and exit 1:

| code | how many | about |
|---|---|---|
| W1009 | 5 | `docProps/app.xml`, `docProps/custom.xml`, the thumbnail, `docMetadata/LabelInfo.xml`, `xl/printerSettings/printerSettings1.bin` |
| W1012 | 2 | the `connections` part and the `customXml` item |
| W1015 | 1 | "2 data-validation rules skipped." |
| W1023 | 1 | "Defined name 'TaxRate' is not a literal reference union; ignored for print." |
| W1029 | 1 | the `mc:AlternateContent` element with no understood branch |

Not one of the eleven named a mark that was missing from the page, and between them they made exit 0
unreachable for a file Excel writes every day. The targeted tests each own one of those codes;
`PlainExcelExitZeroFixtureTests` owns the claim none of them can make alone — that **nothing else is
left**, asserted as an empty array rather than as eleven absent codes, so a twelfth emitter nobody
thought to name fails it too.

## Contents

### Housekeeping parts (§2.4) — classified, in the graph, never opened, never warned about

| part | relationship type | role |
|---|---|---|
| `docProps/app.xml` | `extended-properties` | Housekeeping |
| `docProps/custom.xml` | `custom-properties` | Housekeeping |
| `docProps/thumbnail.jpeg` | package `metadata/thumbnail` | Housekeeping |
| `docMetadata/LabelInfo.xml` | `…office/2020/02/relationships/classificationlabels` | Housekeeping |
| `xl/printerSettings/printerSettings1.bin` | `printerSettings` | Housekeeping |
| `docProps/core.xml` | package `metadata/core-properties` | §2.1 `CoreProperties` — already had a row |

`Each_housekeeping_part_is_recorded_and_says_nothing` asserts graph membership as well as silence:
a part the walk never reached would be silent for the wrong reason and would satisfy an
assertion about `warnings` alone.

### Occurrence-only detections

- `xl/connections.xml` and `customXml/item1.xml` — §2.2, **W1012 retired**. Two
  `F-PARSE-pivot-refresh` `skipped` occurrences, which name the parts the warning used to name.
- Two `dataValidation` rules on the sheet — §4.9, **W1015 retired**. Two
  `F-PARSE-data-validation` `skipped` occurrences, one per rule, each on its own `@sqref`; their
  `count` is the number W1015's message used to quote.
- `definedName name="TaxRate"` with the text `0.19` — §4.6, **W1023 scoped to the print
  built-ins**. One `F-PARSE-defined-names` `skipped` occurrence whose `objectId` is the name.
- One `mc:AlternateContent` whose only `mc:Choice` requires an unknown namespace, with no
  `mc:Fallback` — §2.3, **W1029 retired**. One `F-PARSE-mc-compat` `skipped` occurrence.

### The two constructs the fixture carries because they *used* to gate the exit

- **Calibri** as the normal font. W5002 (FS-06's metric substitution) is `info` and does not reach
  the verdict under FS-09 §4's floor. It is not raised at this stage in any case — font resolution
  is the layout front's — so the fixture carries the font rather than the warning. **See the
  residual below: the warning stopped gating and the occurrence beside it did not.**
- **A date**, serial 45 000 in A2.

## What is deliberately NOT here, and why

**A date on a machine-composed built-in `numFmtId`** — FS-02 §16.3's ids 14–17 and 20–22. Those
record `F-NUM-builtin` **`approximated`**, and `approximated` is FS-09 §4's *other* disjunct: the
severity floor took the `info` warning (W2112) out of the verdict and left the occurrence in. A
built-in-dated workbook therefore still exits 1, and will until the regional-profile front lets the
occurrence be graded `rendered` — FS-02 §16.3 states that in as many words so the two fronts agree.
So A2 carries an **explicit `numFmt`** (`dd/mm/yyyy`, id 164), which is what Excel writes for a
format a user picked, and this fixture's exit 0 is a claim about housekeeping rather than a claim
the number-format front has not earned.

**The font substitution's `approximated` occurrence — a residual this fixture records rather than
resolves.** Measured through the CLI on 2026-11-27: converting these bytes end to end records
`F-TXT-metric-subst` and `F-TXT-resolution` at **`approximated`**, because the normal font is
Calibri and no Calibri is bundled. So the exit-0 claim above is the **parse stage's**, which is
where `PlainExcelExitZeroFixtureTests` reads it, and a full `convert` of the same bytes is exit 1
on that occurrence alone even with a trusted licence. This is exactly the shape of the number-format
residual above — the floor took `info` out of the verdict and left `approximated` in — and it is
one front further out: FS-06 §3 maps Calibri to the metric-compatible Carlito, and whether a
metric-compatible substitution is a *deviation* or a *fact about the run* is FS-06's question, not
FS-09's. Until it is answered, no workbook whose normal font is Calibri exits 0, and that is nearly
all of them. Filed as its own item; RE-1148 does not touch it, because re-grading an occurrence
this module does not own would be the per-module exemption FS-09 §4 refuses.

**The evaluation watermark, W9001.** This fixture is read at the parse stage, which is not
licensed; a full unlicensed `convert` of the same bytes adds W9001 (`warn`) and exits 1. That is
intended — an unlicensed run is not a clean run — and the licensed exit-0 row through the CLI is
**RE-994's**, blocked on a trusted licence key being available to the test lane. Nothing here
claims it.

**Anything that reports `unsupported` or `approximated`.** One occurrence of either would take the
file off its exit-0 claim and the claim would say nothing. That is the same discipline
`PARSE/detect-only-parts` applies to its exit 1.

## Ground truth

**Desktop Excel 16.0 (build 20326) opens it**, and reads back exactly what the generator wrote:
one sheet `Report`, one defined name `TaxRate` = `=0.19`, one connection, `A1` = 42, `A2`
formatted `dd/mm/yyyy`, the normal font Calibri, and a list validation on A1. Declared in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) as `opens`.

Openability is not decoration here — it is the fixture's premise. A package Excel would offer to
repair is not "the shape of an ordinary save", and three details were measured against Excel by
bisection while authoring it, each of which alone causes a repair prompt:

1. `xl/styles.xml` needs a **second fill** (`gray125`) and a **`cellStyles`** entry.
2. The font must **not** carry `<scheme val="minor"/>` — that names a theme's font scheme and this
   package has no theme part.
3. `xl/connections.xml` must hold a real `connection` child; `CT_Connections` forbids the empty
   root. (The bare-root form is one of the five constructs that put `PARSE/detect-only-parts` on
   `refuses-by-design`.) The engine never opens the part — §2.2 — so the content is Excel's
   requirement rather than FS-01's.

## Provenance

Generated by `ParseFixtures.BuildPlainExcelExitZero`, every entry **stored**, so the committed
bytes are a function of the fixture's content and not of the runtime that packed it
(`CommittedWorkbookCompressionTests`). Rebuild with:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Ooxml.Tests -f net10.0 --filter FullyQualifiedName~FixtureRegeneration
```

`docProps/app.xml` names **`Rendlio Sheets fixture generator`** and deliberately not Microsoft
Excel: `Fs06Open2ProbeEvidenceTests` keys "Excel-authored" on that string and asserts the eight
FS-06 OPEN-2 sweep workbooks are the only such files under `spec/fixtures/`. The part is here for
its *relationship type*, which is what §2.4 classifies; the application name is read by nothing.

Pinned by `PlainExcelExitZeroFixtureTests`.
