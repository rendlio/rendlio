# `TXT/resolve-liberation`

**Exercises** — FS-06 §3's three Liberation rows, reached through FS-06 §1 step 4: a workbook asks
for Arial, Helvetica, Times New Roman and Courier New, no source carries any of them, and the table
answers with the **metric-compatible** bundled face **for the style that was asked for**.

**Feature ids** — `F-TXT-metric-subst`.

**Warning codes** — `W5002` (info), four times: once per requested family, however many cells ask.
**No `W5003`** — that is the point of the fixture, and of FS-06 OPEN-1.

**FS anchors** — FS-06 §3 (the table), FS-06 §2 (the bundled set), FS-06 §1 (the resolution order
and the reporting contract), FS-06 OPEN-1 (resolved), `docs/adr/018-bundled-metric-substitutes.md`.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, thirteen cells, whose style records name `Arial`, `Times New Roman` and `Courier New` in each of Regular, Bold, Italic and Bold Italic, plus one `Helvetica` cell |

**No `fonts/` directory, deliberately**, for the reason its sibling `TXT/resolve-metric-subst` has
none: step 4 is reached only once steps 1–3 have all declined, so a face sitting beside this workbook
would have to be proven not to answer before the substitution could be read as §3's. The four
families this fixture names are exactly the ones no source in a default conversion carries — none is
in FS-06 §2's bundled set, `--fonts-dir` is unset, and `--use-system-fonts` is off by default
precisely so that a host that happens to have Arial installed cannot change the answer.

## Why these thirteen cells

**Four styles per family**, because §3 writes "(matching style)" on all three rows and that is half
of what they say. A table that mapped the family and dropped the style would resolve twelve cells
onto three Regular faces and still look right in `fonts.substitutions[]`; here it shows up as twelve
`IrFontId`s, each carrying the vendored digest of the matching bundled face.

**Helvetica is the thirteenth**, because §3's first row names two spellings — `Arial, Helvetica` —
and that is one decision with two names. The cell shows the second spelling reaching the same face
as the first while still earning its own `fonts.substitutions[]` row, which is FS-06 §1's reporting
contract naming the family *the workbook asked for*.

## What changed, and why the fixture exists

Before `docs/adr/018-bundled-metric-substitutes.md` this workbook would have produced something
weaker and the report would have said so honestly:

| Requested | Used (before) | Reason (before) | Used (now) | Reason (now) |
|---|---|---|---|---|
| Arial, Helvetica | Carlito | `fallback`, W5003 (warn) | Liberation Sans | `metric-substitute`, W5002 (info) |
| Times New Roman | Caladea | `fallback`, W5003 (warn) | Liberation Serif | `metric-substitute`, W5002 (info) |
| Courier New | *(no row at all)* Carlito, by §1 step 6 | `fallback`, W5003, **and in `fonts.missing[]`** | Liberation Mono | `metric-substitute`, W5002 (info) |

The first two rows are exactly what FS-06 OPEN-1's discovery task said to do "if accepted": *move
Arial/Times rows in §3 to metric-substitute and retire their W5003*. The third is the one the row
did not ask for and the change took anyway — a column of figures resolving to a proportional sans is
the most visible substitution a spreadsheet renderer can make, and Liberation Mono arrives in the
same archive as the other two.

## Provenance

**Hand-authored, byte by byte.** The generator is `tests/Rendlio.Text.Tests/TextFixtures.cs`, over
the raw ZIP writer in `Rendlio.Harness`;
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` holds the committed
bytes to it. To rebuild:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

An ordinary OPC package: content types, package and workbook relationships, one worksheet, a style
table of fourteen `font` records (the Normal `Calibri` record every workbook owes, then one per
cell), and a schema-complete theme part — `a:ea`/`a:cs` beside `a:latin`, and every `a:fmtScheme`
style list at `CT_StyleMatrix`'s minimum of three entries. Written complete for the reason
`spec/fixtures/README.md` §3 records: so Excel has no reason to repair the package, and a refusal
would therefore mean something.

## Assertions

`tests/Rendlio.Text.Tests/LiberationFixtureTests.cs`, class `ResolveLiberationFixtureTests`:

| case | what it pins |
|---|---|
| the workbook asks for the three families in several styles | the fixture's own premise: four requested spellings, thirteen cells, nine of them styled |
| every cell resolves to its metric clone at the style it asked for | `Source = MetricSubstitute`, reason `metric-substitute`, the requested style honoured, and `SourceSha256` equal to the digest `src/Rendlio.Text/Assets/manifest.json` records for that exact bundled face |
| four families are four rows, four W5002s and no W5003 | the whole of OPEN-1's resolution as one assertion: the four `fonts.substitutions[]` rows, the four info-level messages verbatim, `W5003` absent, `fonts.missing[]` empty, and `F-TXT-metric-subst` **`rendered`** once per cell with no `approximated` entry at all — FS-06 §3.1 reads the compat status off the `Reason` column, so the same edit that made these four rows `metric-substitute` made them faithful: the four families are now drawn with their own advances rather than Carlito's and Caladea's |
| twelve styled cells embed twelve faces and the thirteenth shares one | FS-08 §3's `fonts[]` is a face rather than a family, and §11 subsets per font id — so the style rule is bytes in the produced PDF |
| without step 4 the same workbook would report every family missing | the control. With §3's table removed the same thirteen requests reach §1 step 5b, which knows none of these four names and answers sans for all of them — so Courier New comes back in a proportional face, and the report changes to `fallback`/W5003 with every family listed |

The eleven rows themselves, their case-insensitive exact-string comparison rule and their reporting
are pinned against FS-06 §3's own table in
`tests/Rendlio.Text.Tests/MetricSubstitutionTableTests.cs`, which reads the rows out of the FS rather
than restating them.

## No golden IR yet

`expected.ir.json` is **not producible at this point in the front's sequence**, for the reason every
`TXT/resolve-*` fixture gives: FS-01 §6 turns a workbook style record into the `FontKey` FS-06 §1
resolves and FS-03 places the resolved face; both are unmerged, so nothing can walk this workbook
end to end. The targeted assertions above are what satisfy the registry's REG005 in the meantime,
and `input.xlsx` is the input the end-to-end assertion will use when the two arrive.

## Excel

Desktop Excel opens this workbook: it is an ordinary package and nothing in it is meant to be
refused. All four families it names are ones a Windows Excel is very likely to have installed, which
is the point — the substitution this fixture is about happens in Rendlio because Rendlio does not
read the machine's font set, not because the file is unusual. The row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.
