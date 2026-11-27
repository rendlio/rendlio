# ADR-018 — Vendoring Liberation Sans/Serif/Mono, Selawik and Gelasio (SIL OFL 1.1) into `Rendlio.Text`

**Status:** accepted (`src/Rendlio.Text/Assets/`)
**Context:** FS-06 OPEN-1 (resolved by this ADR), FS-06 §2 (bundled fonts), FS-06 §3 (metric
substitution), FS-06 §1 step 5b (family-class fallback), FS-00 §5 (licence policy),
`docs/DEVELOPMENT.md` §5 ("Permissively-licensed OSS … may be used *as dependencies* or with
attribution-compliant vendoring — record it in an ADR + SBOM"), CONTRIBUTING.md ("Dependency licences:
MIT/Apache-2.0/BSD/OFL"), ADR-011 (the two families this one joins), ADR-014 (the `ofl-only` harness
profile, which vendors a Liberation licence text and no Liberation face)

## Decision

Twenty-one files are vendored into `src/Rendlio.Text/Assets/` and embedded in the `Rendlio.Text`
assembly, joining ADR-011's ten:

| File | Role in FS-06 |
|---|---|
| `Fonts/LiberationSans-{Regular,Bold,Italic,BoldItalic}.ttf` | §3 Arial/Helvetica metric substitute; Arial Black's nearest-weight `missing-default` substitute; §1 step 5b's **sans** class |
| `Fonts/LiberationSerif-{Regular,Bold,Italic,BoldItalic}.ttf` | §3 Times New Roman metric substitute; §1 step 5b's **serif** class |
| `Fonts/LiberationMono-{Regular,Bold,Italic,BoldItalic}.ttf` | §3 Courier New metric substitute; §1 step 5b's **monospace** class |
| `Fonts/Selawik-{Regular,Bold}.ttf` | §3 Segoe UI metric substitute; Segoe UI Semibold's nearest-weight `missing-default` substitute |
| `Fonts/Gelasio-{Regular,Bold,Italic,BoldItalic}.ttf` | §3 Georgia metric substitute |
| `Licenses/{Liberation,Selawik,Gelasio}-OFL.txt` | §2 "the full OFL 1.1 texts … ship inside every distribution" |

Everything ADR-011 decided about *how* these ship applies unchanged and is not restated here:
`EmbeddedResource` rather than files beside the assembly, `LogicalName` spelled explicitly in the
csproj, the licence texts additionally copied to build output under `licenses/`, and
`Assets/manifest.json` as the one provenance record. The csproj globs `Assets\Fonts\*.ttf` and
`Assets\Licenses\*.txt`, so no MSBuild item was added for any of these twenty-one files — which is
also why `BundledAssetsTests.The_assembly_embeds_exactly_the_files_the_manifest_lists` matters more
after this change than before it: a stray face is now the likelier accident.

**This resolves FS-06 OPEN-1**, which asked whether to bundle Liberation Sans/Serif at M4. It is
retagged M1 and accepted, and the scope grew past what it asked: see §Why five families and not two.

## Provenance

Three upstreams, and — unlike ADR-011's ten files — not one kind of coordinate between them. Two of
the three publish the bytes this repo took inside a **release archive** rather than as repository
blobs, so those rows pin the archive's own SHA-256 and the path within it instead of a commit and a
blob SHA-1. Both shapes answer the same question (*which exact bytes, and how would a reader get
them again*), and `Assets/manifest.json` carries whichever one the upstream makes checkable.

| Component | Upstream | Pinned by | Files |
|---|---|---|---|
| Liberation 2.1.5 | `https://github.com/liberationfonts/liberation-fonts` | release archive `liberation-fonts-ttf-2.1.5.tar.gz`, sha256 `7191c669bf38899f73a2094ed00f7b800553364f90e2637010a69c0e268f25d0` | 12 faces + `LICENSE` |
| Selawik 1.01 | `https://github.com/microsoft/Selawik` | release archive `Selawik_Release.zip`, sha256 `3f62c51e05e3b5a1e6241cf92a371f0be2ea1183aa87b30718bbd40832a8d423`; the licence text from commit `89362e84731d1f5777fa078fd4d5ebbd339e4378` | 2 faces + `LICENSE.txt` |
| Gelasio 1.008 | `https://github.com/SorkinType/Gelasio` | commit `7ab20e7e5c42791e603b9ee3201a0b49849cfdb2`, blob SHA-1 per file | 4 faces + `OFL.txt` |

Every row also carries the vendored file's own SHA-256 and byte count, and
`tests/Rendlio.Text.Tests/BundledAssetsTests` holds all twenty-six faces and five texts to those two
numbers in both directions — every row hashed against the bytes it names, and the assembly's
resource set compared against the row set. The gate deliberately does not duplicate it: whether the
bytes match the record has one source, and it is that test.

`BundledAssetsTests.Every_row_pins_the_provenance_its_upstream_makes_checkable` is the row shape
above as an assertion, and it is the reason that test changed with this ADR rather than merely
gaining rows: before, every row came from `google/fonts` at one commit and the test said so
literally. It now asks each component for **one of the two** coordinate shapes, and that one
retrieval per component means one commit or one archive — a component whose rows came from two would
describe a set that never existed upstream at any single moment.

## Licence check

Read from the bytes actually fetched, in every case, and not from a memory of what these fonts are
licensed under. Each family's vendored text carries the verbatim
`SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007` line and opens with the copyright the
manifest row records; `BundledAssetsTests.Each_licence_text_is_the_OFL_1_1_and_carries_its_families_copyright`
asserts both, on the embedded bytes.

- **Liberation.** `Licenses/Liberation-OFL.txt` is the `LICENSE` inside the 2.1.5 tarball, under
  `Copyright (c) 2012 Red Hat, Inc. with Reserved Font Name Liberation`, and every one of the twelve
  faces' own `name` ID 13 reads "Licensed under the SIL Open Font License, Version 1.1" with ID 14
  `http://scripts.sil.org/OFL`. **The trap, and why the text was read:** Liberation 1.x shipped under
  the GPLv2 with a font exception, that release is still widely mirrored, and re-vendoring from a
  mirror would swap the licence without changing a single visible thing about the font. Same shape as
  ADR-011's Caladea trap, from the other direction.
- **Selawik.** `Licenses/Selawik-OFL.txt` is `LICENSE.txt` at the pinned commit, under
  `Copyright 2015, Microsoft Corporation … with Reserved Font Name Selawik`, and both faces' `name`
  ID 13 says the same. **The trap:** Microsoft publishes most of its typefaces under an EULA that
  would be inadmissible here, and Selawik exists precisely because Segoe UI is one of them — so the
  file in the release is what this rests on, not the publisher.
- **Gelasio.** `Licenses/Gelasio-OFL.txt` is `OFL.txt` at the pinned commit, under
  `Copyright 2022 The Gelasio Project Authors`, and the four faces' `name` ID 13 says the same with
  ID 14 `https://openfontlicense.org`. **The trap:** Gelasio is also published through the Google
  Fonts catalogue, which is a second publication of the same family; the bytes here are the
  originator's own, and the manifest says so.

### The three OFL obligations

Unchanged from ADR-011 §The three OFL obligations, and discharged by the same mechanisms, so only
what is *new* is recorded here.

1. **The notice travels.** Three more texts are embedded in `Rendlio.Text` and copied to
   `licenses/` beside every built binary, and `NOTICE` §§1.3–1.5 carry the attribution. Five texts
   where there were two.
2. **No Reserved Font Name is used on a modified face.** Liberation and Selawik each reserve their
   own name (Liberation additionally reserves Arimo, Tinos and Cousine; Gelasio reserves none).
   Rendlio renames no face and modifies none: FS-06 §11 subsets for embedding, which OFL §1
   permits explicitly, and a subset keeps the family's own `name` records.
3. **Nothing is sold on its own.** The fonts ship inside the engine, never as a font product.

## Why five families and not two

FS-06 OPEN-1 asked about Liberation Sans and Serif — the two families that would upgrade §3's two
stop-gap rows. Taking only those two would have left the table in a worse state than before, because
the rows it does *not* mention were the larger problem:

- **Courier New** had no §3 row at all. A monospaced column of figures resolved to Carlito, a
  proportional sans, which is the single most visible substitution failure a spreadsheet can make —
  and Liberation Mono comes in the same archive as the other two, at 1.19 MB.
- **Segoe UI** likewise had none, and it is the font Excel's own PivotTable and chart defaults are
  set in. Selawik is Microsoft's own metric-compatible open replacement for it and costs 88 KB.
- **Georgia** likewise, and Gelasio is its metric clone at 617 KB.

Together they are 1.9 MB of the 5.10 MB; without them the change would have bought the two rows an
upgrade and left three families still landing on the wrong kind of face. **FS-06 §1 step 5b** exists
for the same reason one layer down: the list of families a workbook can name has no end, and the
honest answer for one this FS has never heard of is a face of the right *class*, not the sans face by
default. Garamond, which no table here names, is the case that made it worth building — it falls to
Liberation Serif because the class table says serif, and the compat report still calls it a fallback.

## The duplication with the `ofl-only` profile

`spec/font-profiles/ofl-only/` (ADR-014, FS-13 §2.5) already pins Liberation 2.1.5 — the same
release, the same twelve faces. It is **not** folded into this bundle, and the two are separate
components in `spec/dependency-policy.json`: `Liberation` is the profile's licence text and
`LiberationBundled` is §2's twelve faces.

The duplication is deliberate and it costs almost nothing in bytes: the profile commits **no font
file at all**, only a licence text, and fetches its faces against `fonts.lock.json` into a
git-ignored directory. So the duplication is a licence text vendored twice (4,414 bytes) and a
component declared twice — not a font set shipped twice.

It stays split because the two answer different questions. The profile is a **candidate font set a
corpus run resolves against**, chosen to characterise how the engine behaves when a plausible set of
open fonts is available; §2 is **what the engine itself carries**. Folding the profile onto §2 would
make a harness profile's contents change silently whenever this FS bundles or drops a face, which
would move corpus baselines for a reason that has nothing to do with the corpus. And the profile
carries Noto CJK and Noto Sans Arabic, which §2 rules out on size (FS-06 §10) — so the sets were
never going to coincide anyway.

The two ids differ for a mechanical reason as well: `spec/dependency-policy.json` requires
`vendoredAssets` ids to be unique and ordinal-ordered, and the gate matches a manifest row to an
entry on (`name`, `manifest`) — so two entries pointing at two manifests cannot share one id.
`NOTICE`'s component map gives `LiberationBundled` the whole of §1.3's heading as its prose name
rather than the word "Liberation", so neither section can stand in for the other's attribution.

## Alternatives considered

- **Bundle Liberation Sans and Serif only**, which is literally what OPEN-1 asked. Rejected above:
  it upgrades two rows and leaves three families resolving to the wrong kind of face, and Liberation
  Mono arrives in the same archive.
- **Read the metric substitute from the `ofl-only` profile instead of vendoring.** Rejected on
  FS-06 §1's own terms: the profile is fetched at harness time into a git-ignored directory, so a
  conversion would depend on a download — and FS-12 §12.4's sandbox admits no route to a non-bundled
  font at all. The whole point of §2 is that the answer is in the assembly.
- **Ship the substitute faces beside the assembly rather than embedded**, to keep the package small
  and let a deployment drop the ones it does not want. Rejected for the reason ADR-011 embedded the
  first ten: a bundled set a single-file publish can drop makes FS-06 §1 step 2's default-off and
  FS-12 §12.4's sandbox conditional on how Rendlio was packaged.
- **Subset the vendored faces before committing them**, which would cut the 5.10 MB substantially.
  Rejected: the subset a workbook needs is not knowable at vendoring time, FS-06 §11 subsets per
  document anyway so the bytes are not paid per PDF, and a pre-subset face is a *modified* face,
  which is the one thing the Reserved Font Name clauses make expensive.
- **A heuristic instead of §1 step 5b's stated name table** — classify by tokens in the family name
  ("Mono", "Serif", "Courier"). Rejected by CONTRIBUTING.md's own rule: a rule the FS does not state is one
  this project does not infer. The table is published, diffable against the FS, and widened by
  editing it.

## Consequences

- **The vendored set grows from 3,085,751 to 8,187,532 bytes — `+5,101,781`, about +5.10 MB** —
  counted the way ADR-011 counted it (every file under `Assets/`, plus `manifest.json` itself).
  Liberation is 4,363,578 of the increase, Gelasio 621,419 and Selawik 92,801. Paid once in every
  distribution and, because §11 subsets, **not** per produced PDF.
- **The bundle is also scanned once per conversion, and that cost scales with throughput rather
  than with the download — so it is measured here beside the distribution one.** `FontResolver`'s
  `BundledFaces()` is memoised per resolver and a resolver is per conversion (§1), so on the first
  request that reaches step 3 — which is effectively every conversion — every bundled face is read
  out of its `EmbeddedResource` and parsed far enough to know its family and style. Measured
  2026-11-27 on win-x64, Debug, over nine rounds after a warm-up:

  | bundle | font bytes | median scan | allocated per scan |
  |---|---|---|---|
  | ADR-011's eight faces | 3,067,472 | 0.86 ms | 3,075,640 B |
  | ADR-018's twenty-six | 8,131,960 | 1.71 ms | 8,158,752 B |

  So a workbook whose only family is Calibri now pays about **+0.85 ms and +5.08 MB of transient
  allocation** for faces it will not use. **Transient is the operative word**: `FontCandidate.Read`
  parses and lets the bytes go — its own remarks say why, and a fonts directory or a platform font
  set is what that design was for — so what a conversion *retains* is twenty-six small candidates
  plus the bytes of the faces the IR actually carries, and the 8.16 MB is a gen-0 allocation and not
  a working-set increase. Against FS-12 §5's memory cap that is noise; against a worker's throughput
  it is a millisecond a conversion. Recorded rather than optimised: making the scan lazy would mean
  matching family and style from `manifest.json` instead of from each face's own `name` and `OS/2`
  tables, which changes what FS-06 §1 matches on — a face's every `name` ID 16/1 spelling, not the
  manifest's one canonical string — and that is an FS-06 §1 change rather than a packaging one.
- **Row heights move, and they move onto the number FS-06 OPEN-2 measured off the real faces.**
  This is the consequence that reaches the page rather than the report, and it is arithmetic rather
  than a claim. FS-06 §5 derives a line height from the *resolved* face, so before this change an
  Arial cell was measured with Carlito's metrics and a Times New Roman cell with Caladea's — neither
  of which is the family the workbook named. Liberation Sans and Liberation Serif each state
  `hhea` 1854/−434/67 and 1825/−443/87, which sum to **2355 design units over a 2048 em** apiece —
  and 2355/2048 is exactly the sum FS-06 OPEN-2's finding (b) records for Arial and Times New Roman
  themselves. At the Normal style's 11 pt:

  | requested | resolved before | lineHeightPt | derived row | resolved now | lineHeightPt | derived row |
  |---|---|---|---|---|---|---|
  | Arial | Carlito (2500/2048) | 13.42773438 | 18 px → 20 px → **15.00 pt** | Liberation Sans (2355/2048) | 12.64892578 | 17 px → 19 px → **14.25 pt** |
  | Times New Roman | Caladea (1150/1000) | 12.65000000 | 17 px → 19 px → 14.25 pt | Liberation Serif (2355/2048) | 12.64892578 | 17 px → 19 px → 14.25 pt |

  The Arial row moves by a whole 96-dpi pixel of row height; the Times row was already on the right
  number by coincidence — Caladea's 1.15 em and Liberation Serif's 1.14990234375 round to the same
  pixel — and is now on it for a reason. Recorded and **not** asserted against Excel: OPEN-2's own
  §(a) shows the sweep's readings are on a 168-dpi grid rather than §5's 96-dpi one, so "closer to
  Excel" is not a comparison this tree can make yet. What is checkable is that §5 now reads the
  requested family's own metrics, which is the whole of what a metric clone is for.
- **`fonts.missing[]` gets shorter and `fonts.substitutions[]` gets more truthful.** Five families
  that used to be reported missing are now metric substitutions, and the ones that remain missing
  land on a face of the right class. A consumer diffing compat reports across this change will see
  W5003 rows become W5002 rows for Arial, Times New Roman, Courier New, Segoe UI and Georgia.
- **`FontSource` gains a member, `FamilyClass`, between `ScriptFallback` and `LastResort`.** The
  enum is declared in FS-06 §1's step order deliberately, so the insert renumbers `LastResort` from
  5 to 6. Nothing in this tree persists the numeric value — it is compared to its own members and
  printed by name — but it is a public enum and the renumber is a breaking change for anyone who
  stored the number.
- **Selawik's missing italic makes W5009 reachable from §3 for the first time.** Every previous
  substitute family covered all four styles, so §1's style-preference order was unreachable from
  step 4; an italic Segoe UI request now exercises it, and the FS-06 fixtures table gains
  `TXT/resolve-selawik-gelasio` to pin it.
- **Every per-face census in the tree grew from eight rows to twenty-six** — in
  `tests/Rendlio.Text.Tests`, `FontMetricsTests`, `MaxDigitWidthTests`, `GlyphOutlineTests`,
  `SfntFontTests` and the whole-face sweep in `ContourDecoderAgreementTests`; and in
  `tests/Rendlio.Render.Png.Tests`, `VendoredFaces` and so the outline-agreement, gid-0,
  face-digest and scaler-comparison guards over it. Those pins are measurements, so each new row is
  a value read off the committed bytes, and re-vendoring any face moves one.
- **Widening the Png-side census found three facts eight faces had hidden, and all three are
  properties of the new records rather than defects this change introduced.** They are recorded
  where they can fail rather than left to be met by a reader. (a) **Eight of the twenty-six ship an
  empty `.notdef`** — Liberation Sans's italic pair, all four Liberation Serif, and both Selawik —
  so gid 0 draws nothing in either back-end. FS-06 §6 step 7 draws a missing glyph from the
  *last-resort* face and Carlito Regular is not among them, so what a reader sees is unchanged; what
  the eight reach is FS-07 §7 row 5's W7004-and-`unsupported` branch, which `PdfContentWriter`
  already carried. `VendoredFaces.EmptyNotdef` is the census, asserted in both directions.
  (b) **Six of them have a trailing-advance run** — Liberation Mono's italic pair and all four
  Gelasio end two glyphs past `hhea.numberOfHMetrics` — which retires the "no bundled face has one"
  that `SyntheticSfnt` and `FontSubsetterTests` reasoned from; `SfntFontTests.WithTrailingAdvanceRun`
  replaces it. (c) **Selawik's gid 281 is the first bundled glyph whose `hmtx.leftSideBearing`
  disagrees with its `glyf.xMin`**, by −321 design units in the Regular and −443 in the Bold, and
  the platform scalers translate an outline for that where this tree's reader does not — DirectWrite
  and FreeType by the same number, which the Linux leg is what established. No rule in FS-07 or
  FS-06 says whether the reader should; **FS-07 OPEN-21** is the row, and the shift is pinned at its
  measured value rather than absorbed into a widened tolerance.
- **Updating a font stays an ADR-touching change**, exactly as ADR-011 made it: the manifest row,
  the hash, the archive or commit pin and the per-face censuses all move together, and the tests
  fail until they agree.
