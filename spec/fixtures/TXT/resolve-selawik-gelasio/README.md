# `TXT/resolve-selawik-gelasio`

**Exercises** — FS-06 §3's Segoe UI and Georgia rows, and the case FS-06 §2's bundled set could not
produce until `docs/adr/018-bundled-metric-substitutes.md`: a §3 row whose substitute family **does
not ship the requested face**.

**Feature ids** — `F-TXT-metric-subst`, and `F-TXT-synthetic-style` on the two italic Segoe UI cells.

**Warning codes** — `W5002` (info) ×2, one per requested family; `W5009` (info) ×2, one per
requested style Selawik does not carry.

**FS anchors** — FS-06 §3 (the two rows), FS-06 §2 (Selawik's Faces column, which reads
"Regular, Bold"), FS-06 §1 (the style-preference order and its W5009), FS-06 §3.1 (which grade the
two rows earn, and where that grade stops), FS-09 §3 (what `approximated`
means), `docs/adr/018-bundled-metric-substitutes.md`.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, eight cells, whose style records name `Segoe UI` and `Georgia` in each of Regular, Bold, Italic and Bold Italic |

**No `fonts/` directory, deliberately** — the same argument as `TXT/resolve-metric-subst`'s: step 4
is reached only once steps 1–3 have declined, so a face beside this workbook would have to be proven
not to answer first.

## Why this pair

Every substitute family FS-06 §3 named before ADR-018 shipped all four styles, so **FS-06 §1's
style-preference order was unreachable from step 4** — "Regular → Bold → Italic → BoldItalic (first
available)", its `W5009`, and the `F-TXT-synthetic-style` entry FS-00 §7 owes could only be exercised
through a hand-written face in a unit test. Upstream Selawik is an upright weight family and the two
faces §2 vendors are its Regular and Bold, so an **italic Segoe UI request reaches that order for
real**.

Three things about it are worth reading off this fixture rather than inferring:

- **The warning names the substitute, not the request.** "Style italic of **'Selawik'** not
  available" — the family was matched and it was *its* face that was missing. A reader told the
  style of "Segoe UI" was unavailable would go looking for a Segoe UI this engine never had.
- **Regular wins over Bold, even for a Bold Italic request.** The order is the FS's and it is not a
  nearest-match search, so the Bold Italic cell comes back Regular and loses its weight as well as
  its slant. That is stated plainly here because it looks like a bug at the call site and is the
  rule at the spec.
- **`rendered` and `approximated` stand in one report here, and do not contradict each other.**
  FS-06 §3.1 grades the Segoe UI row `rendered` on the advances Selawik states for the *family*, and
  the italic cells are `F-TXT-synthetic-style` `approximated` because §1's order then took a face
  whose advances are not the request's. This is the only workbook in the tree where the two meet, so
  it is the one that shows §3.1's boundary holding: the `detail` on each `rendered` entry claims the
  family's geometry and names `F-TXT-synthetic-style` for the face, rather than claiming the page is
  the one Segoe UI Italic would have produced (FS-09 §6).

**Georgia is the control arm.** Same kind of row — one family, one metric clone, four styles — with a
substitute that ships all four. The two halves of the workbook differ in exactly one thing, so the
W5009s can be attributed to it rather than to something this pipeline does to every §3 row.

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
at `CT_StyleMatrix`'s minimum of three entries.

## Assertions

`tests/Rendlio.Text.Tests/SelawikGelasioFixtureTests.cs`, class
`ResolveSelawikGelasioFixtureTests`:

| case | what it pins |
|---|---|
| the workbook asks for both families in all four styles | the fixture's premise: eight cells, two families, four distinct styles |
| Georgia takes the Gelasio face of the style it asked for | the control arm: four styles, four faces, the digest `Assets/manifest.json` records for each — and **no** W5009, so a downgrade in the other arm is Selawik's |
| the two italic Segoe UI cells take Selawik Regular and say so | the preference order firing from a §3 row for the first time: both italic cells land on Regular (the Bold Italic one losing its weight too), two `W5009`s naming **Selawik**, and `F-TXT-synthetic-style` `approximated` twice |
| the whole workbook is two substitution rows and two W5002s | the style downgrade is not a substitution: the family was honoured by the row, so the reason stays `metric-substitute`, `fonts.missing[]` stays empty, and the eight cells embed six faces |

## No golden IR yet

`expected.ir.json` is **not producible at this point in the front's sequence** — FS-01 §6 and FS-03
are both unmerged, so nothing can walk this workbook end to end. The targeted assertions above are
what satisfy the registry's REG005 in the meantime.

## Excel

Desktop Excel opens this workbook: it is an ordinary package and nothing in it is meant to be
refused. Both families are ones a Windows Excel almost certainly has installed — Segoe UI is the
shell's own UI face — which is exactly why the substitution happens in Rendlio and not in the file.
The row in [`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.
