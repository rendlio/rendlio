# `TXT/resolve-metric-subst`

**Exercises** — FS-06 §3's two `metric-substitute` rows, reached through FS-06 §1 step 4: a workbook
asks for Calibri and Cambria, no source carries either family, and the table answers with the
metric-compatible bundled face **for the style that was asked for**.

**Feature ids** — `F-TXT-metric-subst`.

**Warning codes** — `W5002` (info), twice: once per requested family, however many cells ask.

**FS anchors** — FS-06 §3 (the table), FS-06 §3.1 (why the seven `metric-substitute` rows are
`rendered` and the four `missing-default` ones `approximated`), FS-06 §1 (the resolution order and
the reporting contract), FS-09 §3 (what the statuses mean, and whose call it is which one a
construct earns).

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, eight cells, whose style records name `Calibri` and `Cambria` in each of Regular, Bold, Italic and Bold Italic |

**No `fonts/` directory, deliberately.** Step 4 is reached only once steps 1–3 have all declined, so
a face sitting beside this workbook would have to be proven not to answer before the substitution
could be read as §3's. The two families this fixture names are exactly the ones no source in a
default conversion carries: neither is in FS-06 §2's bundled set, `--fonts-dir` is unset, and
`--use-system-fonts` is off by default precisely so that a host that happens to have Calibri
installed cannot change the answer (FS-06 §1 step 2).

## Why these eight cells

Four styles per family, because FS-06 §3 writes "(matching style)" on both of these rows and that is
half of what they say. A table that mapped the family and dropped the style would resolve all eight
cells onto one Regular face and still look right in `fonts.substitutions[]`; here it shows up as
four `IrFontId`s per family, each carrying the vendored digest of the matching bundled face.

The style rule itself is FS-06 §1's, applied to the substitute family exactly as it is applied to
any other request — see the fixture's sibling `TXT/resolve-aptos` for the same reading on a row the
FS annotates with only a family name.

## Provenance

**Hand-authored, byte by byte.** The generator is `tests/Rendlio.Text.Tests/TextFixtures.cs`, over
the raw ZIP writer in `Rendlio.Harness`;
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces` holds the committed
bytes to it. To rebuild:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

An ordinary OPC package: content types, package and workbook relationships, one worksheet, a style
table of nine `font` records (the Normal `Calibri` record every workbook owes, then one per cell),
and a schema-complete theme part — `a:ea`/`a:cs` beside `a:latin`, and every `a:fmtScheme` style list
at `CT_StyleMatrix`'s minimum of three entries. Written complete for the reason
`spec/fixtures/README.md` §3 records: so Excel has no reason to repair the package, and a refusal
would therefore mean something.

## Assertions

`tests/Rendlio.Text.Tests/ResolveFixtureTests.cs`, class `ResolveMetricSubstFixtureTests`:

| case | what it pins |
|---|---|
| the workbook asks for both families in several styles | the fixture's own premise: two families, eight cells, six of them styled |
| both families are substituted by their metric-compatible face | `Source = MetricSubstitute`, reason `metric-substitute`, `UsedFamily` Carlito / Caladea, the requested style honoured, and `SourceSha256` equal to the digest `src/Rendlio.Text/Assets/manifest.json` records for that exact bundled face; `fonts.substitutions[]` is the two rows and nothing else; `W5002` ×2 with their FS wording; `F-TXT-metric-subst` **`rendered`** with one occurrence per cell and no `approximated` entry at all — FS-06 §3.1 grades a `metric-substitute` row on what it changed, and these two change the outlines and none of the geometry; `fonts.missing[]` **empty** |
| ten Calibri cells still yield one W5002 | FS-06 §1's cadence — once per (requested family, reason) per conversion — driven the way a workbook drives it, from ten locations |
| four styles share one warning and take four font ids | the other side of that cadence: the substitution is reported once, the embedding is not folded |

The eleven rows themselves, their case-insensitive exact-string comparison rule and their reporting are
pinned against FS-06 §3's own table in
`tests/Rendlio.Text.Tests/MetricSubstitutionTableTests.cs`, which reads the rows out of the FS
rather than restating them.

## No golden IR yet

`expected.ir.json` is **not producible at this point in the front's sequence**. FS-01 §6 turns a
workbook style record into the `FontKey` FS-06 §1 resolves and FS-03 places the resolved face; both
are unmerged, so nothing can walk this workbook end to end. The targeted assertions above are what
satisfy the registry's REG005 in the meantime, and `input.xlsx` is the input the end-to-end
assertion will use when the two arrive.

## Excel

Desktop Excel opens this workbook: it is an ordinary package and nothing in it is meant to be
refused. Both families it names are ones a Windows Excel is likely to have installed, which is the
point — the substitution this fixture is about happens in Rendlio because Rendlio does not read the
machine's font set, not because the file is unusual. The row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.
