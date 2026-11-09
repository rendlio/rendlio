# `TXT/subset-determinism`

**Exercises** — FS-06 §11's subsetting contract, all six rules, over text chosen so that each of them
has something to do: a ligature (one cluster, two characters, one glyph — §11.6's lead-glyph rule),
whose glyph is **composite** over three glyphs no shaped run ever names (§11.3), an accented letter
that is a second composite and the only retained mapping above U+007F (§11.4), and a space whose
`glyf` entry is empty in the source font to begin with. Every glyph it retains that has a record at
all is **hinted** in the vendored face — 479 bytes of program across eight of the nine records the
closure keeps, the space being the ninth and empty — so §11.2's rule that a retained record drops its
program has something to remove here rather than nothing.

**Feature ids** — `F-TXT-subset`.

**Warning codes** — none. The family is one FS-06 §2 bundles, so §1 resolves it in silence; Carlito
covers all four characters, so §6 raises nothing either; and §11 carries no W-code, because nothing
in it is an approximation — §11.3's file-size cost is a stated choice of the contract rather than a
deviation from faithful rendering.

**Open items** — `OPEN-14` (which string wins when two clusters of one document reach one gid with
different ones). This fixture does **not** reach it: its four characters produce three clusters and
three distinct lead glyphs, so no gid is contested. The row's own executable pins are
`FontSubsetterTests.A_gid_two_clusters_disagree_about_takes_the_shortest_string_FS06_OPEN14`, which
builds the collision deliberately, and
`FontSubsetterTests.The_fi_ligature_is_the_case_where_shortest_wins_is_the_worse_extraction_FS06_OPEN14`,
which pins the counterexample on **this fixture's own ligature**: gid 67 is reached both by U+FB01
and by `f`+`i`, so a workbook spelling it both ways keeps the presentation form. This fixture spells
it once, which is why the row stays out of its subject.

## What is in here

| file | what it is |
|---|---|
| `input.xlsx` | one sheet, one cell `A1`, whose style names `Carlito` and whose text is `fi é` |

**No `expected.*` golden, deliberately.** What this fixture pins is a SHA-256 and six letters, both
constants in `tests/Rendlio.Text.Tests/SubsetFixtureTests.cs`. A committed 23 KiB subset would say
the same thing in a form the regeneration switch could rewrite underneath the assertion that reads
it — and the point of the two constants is that the Windows run and the Ubuntu run assert against
*the same two values*, which a file each side regenerates cannot do.

**No `fonts/` directory**, and it matters more here than for any sibling. The subject is what §11
does to the **bundled** Carlito, and the fixture pins that face's subset by digest: a face supplied
beside the workbook that answered the request instead would move the hash rather than fail an
assertion about text.

## The pinned values, and where they come from

### The tag: `LWTDKV`

FS-06 §11.5 states the formula and pins both operands, so it can be computed by hand:

| operand | value |
|---|---|
| `sourceSha256Bytes` — the **32 raw digest bytes** of `Carlito-Regular.ttf`, not the UTF-8 of its hex text | `f6418f708baede9789daef5d458c0f53d2a888af9820e8062934e504fedc6595` (the digest `src/Rendlio.Text/Assets/manifest.json` records) |
| `sortedGidListBigEndian` — the **retained** gid set (the used gids plus the always-retained gid 0), ascending, two bytes big-endian each | gids 0, 2, 67, 2007 → `00 00  00 02  00 43  07 D7` |

`SHA256(operand1 ∥ operand2)` = `0bb2951dc0159e0f9169cbde8ad1016f0cb6bb7502499b9d7d00a7aecc2c0c58`, and
`'A' + byte mod 26` over its first six bytes — `0b b2 95 1d c0 15` = 11, 178, 149, 29, 192, 21, whose
residues mod 26 are 11, 22, 19, 3, 10, 21 — spells **`LWTDKV`**. Computed with a throwaway hasher, not captured from
this repository: `Fs06SubsetContractTests.The_implementation_computes_the_tag_this_file_reads_out_of_the_clause`
holds the same formula against the implementation over a second, unrelated pair of operands.

### The subset's SHA-256: `21a2eb36df3841987dd8dcf7ca1967790ec872faa76aa1b9e0b959656f013908`

**This one is not an oracle**, and the test that reads it says so. Nothing outside this repository
knows what these 23 460 bytes should be. It is a change detector and — run on two operating systems
against one constant — the win-x64 ↔ linux-x64 cross-compare FS-07 §8 asks for and ADR-001's swap
criterion 3 is measured on. What makes the bytes *right* is everything else in the two suites:

## Ground truth — where every gid in this fixture comes from

**From the font's own binary tables, never from the shaper.** Pinned in
`tests/Rendlio.Text.Tests/CarlitoTables.cs` and read out of the vendored
`src/Rendlio.Text/Assets/Fonts/Carlito-Regular.ttf` (Carlito 1.104, digest `f6418f70…`) with a
throwaway table reader. `head.unitsPerEm` = 2048, `maxp.numGlyphs` = **2783**, `post` version 3.0,
`head.indexToLocFormat` = 1, and the `cmap` this front reads is platform 3 / encoding 1, format 4.

| what | table | value |
|---|---|---|
| `f` + `i` → **one** glyph | `GSUB` `liga`, `latn/dflt`, lookup 37, type 4 LigatureSubst | **67** |
| ` ` → glyph | `cmap` | 2, whose `glyf` entry is **empty** in the source |
| `é` (U+00E9) → glyph | `cmap` | **2007** |
| glyph 67 is composite over | `glyf` component list | **75, 193, 2781** |
| glyph 2007 is composite over | `glyf` component list | 59, 172, 2781 |
| the code point of glyph 67 | `cmap`, reversed | U+FB01, its only one |
| the code point of glyph 2007 | `cmap`, reversed | U+00E9, its only one |
| the code point of glyph 0 | `cmap`, reversed | **none** |

**1387 of Carlito's 2783 glyphs are composite**, which is why §11.3's closure is the common case
rather than an edge — and why this text was chosen. Retain glyph 67 without glyphs 75, 193 and 2781
and the subset keeps the ligature's id, keeps its outline record, passes every structural check, and
**paints nothing** where the cell says `fi`.

**Rule 4 and rule 6 are complementary here, not redundant.** The retained `cmap` maps glyph 67 from
U+FB01, so a PDF reader with no `ToUnicode` extracts the presentation-form ligature character. The
§11.6 map carries `"fi"` against the same glyph, which is what makes the extraction two ordinary
letters. Both are in this fixture and both are asserted.

## Assertions

`tests/Rendlio.Text.Tests/SubsetFixtureTests.cs`:

| case | what it pins |
|---|---|
| subsets to the pinned bytes and tag | the two constants above, in one pass of §1 → §6 → §11 |
| two emissions are byte-identical | the double-emission compare of FS-07 §8, over the fixture |
| retains gid 0 and the three glyphs the cell draws | §11.1, against `CarlitoTables`' own gids |
| unused entries empty, retained ids kept | §11.3 — glyph 3 (`A`) and 61 (`f`) are real outlines the cell does not draw, and are empty at their own ids; the retained ones are the source's bytes **without their hinting programs**, plus four-byte alignment padding |
| the ligature keeps its components | §11.3's closure, on the glyph this text exists to reach |
| the glyphs arrive unhinted | §11.2 — no `fpgm`, `prep` or `cvt ` in the subset, and no `instructionLength` or `WE_HAVE_INSTRUCTIONS` left on any retained record; the source's per-glyph program sizes are pinned in `CarlitoTables`, so the drop is measured rather than vacuous |
| `cmap` round-trips the original code points | §11.4 — three disjoint segments and a terminator; no format 12, because nothing retained is above the BMP |
| `name` ids 1/2/6 only, `post` v3.0 | §11.2 — Carlito declares ids 0–14, and three survive |
| the handoff maps the cluster to its lead glyph | §11.6 — `"fi"` on glyph 67, `" "` on 2, `"é"` on 2007 |
| the handoff carries an advance per retained gid, and the em | §11.6's fifth member — Carlito's own `hmtx` design units on all four retained gids including `.notdef`, over `unitsPerEm` 2048; total where the map above is partial, because FS-07 §4 writes a `/W` entry for every glyph a page can carry |
| resolution and shaping reported no deviation | `Source = Bundled`, reason null, no warnings, no `fonts.substitutions[]`, no `fonts.missing[]`, and `features[]` exactly `F-TXT-resolution` + `F-TXT-shaping` + `F-TXT-subset`, all `rendered` |
| two files and no golden | REG004's pair, and the deliberate absence of a committed subset |
| under the input-size limit | < 200 KB |

`tests/Rendlio.Text.Tests/FontSubsetterTests.cs` carries the rest of §11 — the whole-document union,
per-`IrFontId` separation, `SubsetAll`'s index alignment with FS-08 §3's `fonts[]`, the format 12
subtable, the CFF stance, the format's checksum procedure, the reload through HarfBuzz and SkiaSharp,
the culture case, and every refusal.
`tests/Rendlio.Text.Tests/Fs06SubsetContractTests.cs` holds §11.5 and §11.6's text against FS-07 §1,
and computes both the §11.5 tag and FS-07 §4's `/W`-to-`TJ` chain out of the prose on this face.

## Provenance of the workbook

Generated by `tests/Rendlio.Text.Tests/TextFixtures.cs` over the raw ZIP writer in
`tests/Rendlio.Harness/ZipBuilder.cs`, and held to the committed bytes by
`TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces`. To rebuild it:

```bash
RENDLIO_WRITE_FIXTURES=1 dotnet test tests/Rendlio.Text.Tests --filter FullyQualifiedName~TextFixtureRegeneration
```

then review the diff, re-probe `spec/excel-verdicts.json` and commit.

## Excel

Desktop Excel opens this workbook. It is the same ordinary hand-authored package shape as its
`TXT/shape-kern-liga` and `TXT/resolve-*` siblings — content types, package and workbook
relationships, one worksheet, a style table naming the family, and a schema-complete theme part
(`a:ea`/`a:cs` beside `a:latin`, and every `a:fmtScheme` style list at `CT_StyleMatrix`'s minimum of
three entries) — differing only in the single cell it carries. Nothing in it is meant to be refused;
the fixture's subject is what FS-06 §11 does to the font that cell's text resolves to, which happens
in the engine and not in the file. The row in
[`spec/excel-verdicts.json`](../../../excel-verdicts.json) pins that to these exact bytes.
