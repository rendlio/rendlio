# REC/stale-calcchain

**Exercises:** FS-11 §2.3 condition 2 — `xl/calcChain.xml` exists and is inconsistent with the
parsed sheets — together with the two controls that make the verdict mean something.

**Registered under:** `F-REC-stale-detect` (FS-11 — "staleness detection (fullCalcOnLoad /
calcChain inconsistency)").

## Intent

Seven workbooks, identical except for their calc chain. Each has one sheet (`Chain`,
`@sheetId="7"`) holding three formula cells `A1`, `A2`, `A3`, every one of them carrying its
cached `v` — so **W6001 cannot fire** — and `calcPr` **without** `@fullCalcOnLoad`, so
**condition 1 cannot fire either**. The chain is the only variable.

§2.3 gives "inconsistent" three clauses; one file reaches each, and two are controls.

| file | `xl/calcChain.xml` | §2.3 clause | expected |
|---|---|---|---|
| `input.xlsx` | `A1`, `A2` | **B∖A non-empty** — `A3` is a formula cell the chain does not name | **W6002 once**, one `F-REC-stale-detect` occurrence |
| `input-foreign-sheet.xlsx` | `A1`, `A2`, `A3` — all with `i="1"` | **A names a nonexistent sheet** — no sheet declares `sheetId="1"` | **W6002 once**, one occurrence |
| `input-extra-cell.xlsx` | `A1`, `A2`, `A3`, `B9` | **A names a cell that is not a formula cell** — reached with B∖A *empty* | **W6002 once**, one occurrence |
| `input-no-ref.xlsx` | `A1`, `<c i="7"/>`, `A2`, `A3` | an entry with no `@r` names no cell, so it names no formula cell | **W6002 once**, one occurrence |
| `input-bad-sheet-id.xlsx` | `<c r="A1" i="seven"/>`, `A2`, `A3` | `@i` present and unreadable → **W2010**, names no sheet (FS-01 OPEN-19), so `A1` matches nothing | **W2010 once** + **W6002 once** |
| `input-consistent.xlsx` | `A1`, `A2`, `A3` | sets agree | **no W6002**, no occurrence |
| `input-absent.xlsx` | *part omitted* | "if `calcChain.xml` is absent the check is skipped (absence alone is not an inconsistency)" | **no W6002**, no occurrence |

Without the two controls the inconsistent cases prove nothing: "a calc chain is present" and "a
calc chain disagrees" would produce the same warning, and §2.3's sentence about absence would be
untested.

### Why `input-foreign-sheet.xlsx` earns its place

It is the only file in which the **`sheetId` half of the key is load-bearing**. Its chain names
every formula cell and every reference matches; only the sheet id is foreign. Delete the sheet id
from `(sheetId, ref)` — the mutation a reviewer used to prove the gap — and A equals B cell for
cell, this workbook reads as consistent, and three assertions go red. The other six files stay
green under that mutation, which is exactly why one of them was not enough.

That is a claim about the *key*, not about which identifier `@i` names; §"The `(sheetId, ref)`
key" above says what these files can and cannot settle about FS-11 OPEN-7.

## The `(sheetId, ref)` key

§2.3 builds both sets on `(sheetId, ref)` — the chain's `@r` plus its "inherited/explicit `@i`
sheet id". The fixture writes `@i="7"` on **every** entry rather than only the first, and the
sheet declares `sheetId="7"`, so the match is legible in the markup. Which workbook identifier
`@i` names is FS-11 **OPEN-7**: implemented as `sheet/@sheetId`, the reading §2.3's own wording
supports, with the corpus task recorded there.

These bytes do **not** discriminate the two candidate readings, and it is worth saying which is
which rather than implying otherwise. The sheet sits at position 0 and declares `sheetId="7"`.
`input-consistent.xlsx` (`i="7"`) therefore agrees with the `sheetId` reading and disagrees with a
positional one under either base — that is the variant OPEN-7 would be settled by.
`input-foreign-sheet.xlsx` (`i="1"`) disagrees with the `sheetId` reading, and since no sheet
occupies position 1 under a 0-based count it disagrees with a positional reading too; it would
coincide only with a **1-based** positional reading, which is not a distinction these files draw.
What `input-foreign-sheet.xlsx` is for is narrower, and it holds — see below.

## Expected report (`input.xlsx`)

- **W6002 exactly once**, severity **info**, no location.
- **One** `F-REC-stale-detect` occurrence, status `rendered`, `objectId` naming
  `xl/calcChain.xml` — the part that supplied the evidence (FS-01 OPEN-12's reading of FS-09's
  location model for a part-level finding).
- No W1009 for the chain and no warning for its presence: FS-01 §2.2 gives `calcChain` the
  warning "none", and §2.3 reads its content without changing that.
- **Exit 0** of the parse and of a diagnose, status `success` (a conversion adds W5001 and exits 1:
  without a style part the font is Aptos Narrow (FS-01 §6.4), which is not bundled) — W6002 is the only entry, it is `info`, and FS-09 §4's
  ladder has a floor at `warn` (FS-11 **OPEN-8**, re-read by RE-1148; it read exit 1 before that).
  `input-consistent.xlsx` and `input-absent.xlsx` raise nothing and exit 0 as well, so the exit
  code is no longer the signal that the chain check fired — **the W6002 entry itself is**, and
  `Fs11ExitContractTests` reads it rather than the exit code for exactly that reason.
  `input-bad-sheet-id.xlsx` is the one variant that still exits **1**, and not for its staleness:
  it carries a `warn`-severity W2010 beside W6002, which is what the floor lets through.
- `formulas` = `{ cellsTotal: 3, cachedMissing: 0, recalcMode: "off" }`.

## Excel ground truth

Probed on Excel 16.0.20326 (`tools/fixture-verdicts -- probe`); rows in
`spec/excel-verdicts.json`. The split is itself a finding worth recording:

| file | Excel | ledger verdict |
|---|---|---|
| `input.xlsx` | **opens** | `opens` |
| `input-consistent.xlsx` | **opens** | `opens` |
| `input-absent.xlsx` | **opens** | `opens` |
| `input-foreign-sheet.xlsx` | refuses | `refuses-by-design` |
| `input-extra-cell.xlsx` | refuses | `refuses-by-design` |
| `input-no-ref.xlsx` | refuses | `refuses-by-design` |
| `input-bad-sheet-id.xlsx` | refuses | `refuses-by-design` |

Excel tolerates a calc chain that **under**-names — `input.xlsx` omits `A3` and still opens, which
is FS-11 §2.3's first clause (B∖A non-empty) — and refuses one that names something that is not
there or is not well formed. That is exactly the boundary §2.3's second and third clauses draw, and
it is the reason the four refusers exist: a chain naming a sheet id no sheet declares, a chain
naming a cell that carries no formula, an entry with no `@r` (which ECMA-376 Part 1 §18.6.2 makes
required), and an `@i` outside the lexical space of an integer.

**All four refusals are intended and the bytes stay.** A workbook Excel would open cannot carry a
calc chain Excel considers broken, so these four states are unreachable through Excel and have to
be authored. Rendlio still has to read them — FS-11 §2.3 specifies a verdict for each — and **no
Excel parity is claimed**: every assertion is against §2.3's own text.

## Provenance

Hand-authored OPC packages, generated by `ValueFixtures.StaleChain` in
`tests/Rendlio.Ooxml.Tests/ValueFixtures.cs` and committed as bytes. Five parts each (six with
the chain), zip timestamps pinned to 1980-01-01. `calcChain/c/@r`, `@i` are ECMA-376 Part 1
§18.6.2's attributes; the consistency rule is FS-11 §2.3 verbatim, and the
`@i`-outside-its-lexical-space reading is FS-01 OPEN-19's, applied unchanged.

## Assertions

`tests/Rendlio.Ooxml.Tests/StalenessFixtureTests.cs`, which runs all seven files, and
`tests/Rendlio.Ooxml.Tests/Fs11ExitContractTests.cs` for the exit-code half.
