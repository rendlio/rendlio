# ADR-011 — Vendoring Carlito and Caladea (SIL OFL 1.1) into `Rendlio.Text`

**Status:** accepted (`src/Rendlio.Text/Assets/`)
**Context:** FS-06 §2 (bundled fonts), FS-06 §1 steps 3 and 6, FS-06 §3 (metric substitution),
FS-00 §5 (licence policy), `docs/DEVELOPMENT.md` §5 ("Permissively-licensed OSS … may be used
*as dependencies* or with attribution-compliant vendoring — record it in an ADR + SBOM"),
CONTRIBUTING.md ("Dependency licences: MIT/Apache-2.0/BSD/OFL only")

## Decision

Ten files are vendored into `src/Rendlio.Text/Assets/` — the first binary assets in this tree —
and embedded in the `Rendlio.Text` assembly:

| File | Role in FS-06 |
|---|---|
| `Fonts/Carlito-{Regular,Bold,Italic,BoldItalic}.ttf` | §3 Calibri metric substitute; §1 step 6 last resort; §3 target for Aptos and Aptos Narrow (and, until ADR-018, for Arial and Helvetica) |
| `Fonts/Caladea-{Regular,Bold,Italic,BoldItalic}.ttf` | §3 Cambria metric substitute (and, until ADR-018, the Times New Roman target) |
| `Licenses/Carlito-OFL.txt`, `Licenses/Caladea-OFL.txt` | §2 "the full OFL 1.1 texts (one per family, with copyright headers) ship inside every distribution" |

They are `EmbeddedResource` rather than files beside the assembly. FS-06 §1 step 2 turns system
fonts **off** by default and FS-12 §12.4 admits no route to a non-bundled font under the sandbox; a
bundled set that a deployment could edit, or that a single-file publish could drop, would make both
of those promises conditional on how Rendlio was packaged. The licence texts are *additionally*
copied to build output under `licenses/`, which is FS-06 §2's file-shaped obligation — and both
other spellings of the same thing are discharged by that one item rather than by wiring of their
own. The Docker one is `/opt/rendlio/licenses/`, because the image lifts that publish directory
verbatim; the NuGet one is `tools/<tfm>/any/licenses/` in `Rendlio.Sheets.Tool`, because
`PackAsTool` bundles that same output (measured 2026-11-27: `dotnet pack src/Rendlio.Cli` produces
a `Rendlio.Sheets.Tool.1.0.0.nupkg` carrying all five texts under `tools/net10.0/any/licenses/`).
What was still M2 PKG-02 / PKG-07 on the package side was `NOTICE`, which had no packed item at
all. It is now packed beside `LICENSE.txt` by `Directory.Build.targets` (FS-10 §1).

## Provenance

Every file came from the Google Fonts monorepo, at one pinned commit:

| | |
|---|---|
| Upstream | `https://github.com/google/fonts` |
| Commit | `6a003b5eb672dc8bf5bff5937cf5863f8b175445` (committed 2026-08-25T08:56:33Z) |
| Paths | `ofl/carlito/`, `ofl/caladea/` |
| Retrieved | 2026-10-07 |
| Releases | Carlito `Version 1.104`, Caladea `Version 1.001` (`name` ID 5 of each face) |

The retrieval is verifiable rather than asserted. Every file's **git blob SHA-1** — `SHA-1("blob
<len>\0" ‖ content)` — was computed locally and compared against the `sha` the GitHub contents API
reports for that path at that commit; all ten matched. Blob SHA-1 is the check that ties the bytes
to *upstream's history*, which a SHA-256 of our own copy cannot do. `Assets/manifest.json` records
both, per file, alongside the SHA-256 that the rest of the engine uses.

Re-derive any row with:

```bash
curl -sL https://raw.githubusercontent.com/google/fonts/6a003b5eb672dc8bf5bff5937cf5863f8b175445/ofl/carlito/Carlito-Regular.ttf \
  | sha256sum      # -> the manifest row's sha256
```

## Licence check

| Component | Version | Licence | SPDX | Allowed by FS-00 §5 |
|---|---|---|---|---|
| Carlito | 1.104 | SIL Open Font License 1.1 | `OFL-1.1` | yes |
| Caladea | 1.001 | SIL Open Font License 1.1 | `OFL-1.1` | yes |

Read from the licence text actually fetched, not from a memory of what these fonts are licensed
under. Both `OFL.txt` files carry `SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007`, and both
families' `METADATA.pb` reads `license: "OFL"`. `OFL-1.1` is already in
`spec/dependency-policy.json`'s `allowedLicences`.

**Caladea specifically was verified, not assumed.** Caladea shipped originally in the ChromeOS
`crosextra` package under **Apache-2.0**, and that release is still widely mirrored. FS-06 §2 says
SIL OFL 1.1 for both families normatively, so an Apache-2.0 Caladea would have been a divergence to
stop on rather than to ship quietly. The copy vendored here is the huertatipografica release Google
Fonts serves from `ofl/caladea/`, whose text is OFL 1.1 and whose header reads `Copyright 2012 The
Caladea Project Authors (https://github.com/huertatipografica/Caladea)`. FS-06 §2 holds as written.

Copyright lines, carried verbatim in `Assets/manifest.json` and at the head of each licence text:

- `Copyright 2013 The Carlito Project Authors (https://github.com/googlefonts/carlito), with Reserved Font Name "Carlito"`
- `Copyright 2012 The Caladea Project Authors (https://github.com/huertatipografica/Caladea)`

### The three OFL obligations, and how each is met

1. **The licence and copyright notice travel with the fonts.** Both texts are embedded *and*
   written to `licenses/` in build output, one per family, headers intact.
2. **Reserved Font Name.** Carlito reserves `"Carlito"`; Caladea reserves nothing. Rendlio never
   renames a bundled face — `BundledFontFace.Family` is the family the font itself declares, and
   FS-06 §11's PDF subsets keep `name` IDs 1, 2 and 6 unchanged behind the `TAG+Family` prefix
   (§11.2, §11.5). So the RFN clause is never triggered.
3. **Embedding in documents.** OFL §1 permits embedding, and it is not a "sale of the font" under
   §2, so no notice is required inside a produced PDF — which is why FS-06 §2 says the texts ship
   with the *distribution*, not in the output. Independently, all eight faces report
   `OS/2.fsType = 0x0000` (installable embedding), which is the fact behind FS-06 §1's "bundled
   fonts are OFL (installable embedding) and always eligible", and the reason the §1 `fsType` gate
   (W5008) can never fire on them.

## Why the manifest carries more than a hash

`Assets/manifest.json` records, per file: `name`, `version`, `family`, `supplier`, `originator`,
`copyright`, SPDX `licence`, `upstreamUrl`, `upstreamCommit`, `upstreamPath`, `upstreamBlobSha1`,
`retrieved`, `file`, `resource`, `sizeBytes` and `sha256`. That is more than `BundledFonts` reads,
deliberately — those are the fields a CycloneDX component needs.

`name` and `family` happen to be the same string in all ten rows and are not the same field:
`name` is the component's name in a bill of materials, `family` is the OpenType family FS-06 §1
matches a request against, and only the second is read by code. A future vendored component whose
package name differs from the family it ships would separate them; these two do not.

The reason was a gap this ADR was written to state rather than to hide:

- `dotnet-CycloneDX rendlio.sln` (`.github/workflows/build.yml`) enumerates the **NuGet** graph.
- `tools/licence-gate` read **`packages.lock.json`** only (`LockFileReader`).
- `spec/dependency-policy.json` had `packages` and `ciOnlyTools` and no non-NuGet section at all.

Eight OFL binaries arriving through none of those three would ship in no bill of materials and be
checked by no gate — in the area this project calls its licensing moat, and as the first vendored
binaries in the tree. Capturing provenance at vendoring time costs one JSON file; retrieving it
once the bytes are three months deep in git history costs an archaeology session. So the *record*
landed here, with the fonts.

**That gap is now closed, and this manifest is what closed it.** `spec/dependency-policy.json` has
a `vendoredAssets` section declaring these ten files under `Carlito` and `Caladea`;
`tools/licence-gate` checks both — the declared licence against FS-00 §5, the declaration against
this manifest in both directions, and, in the direction that matters most, **any `*.ttf` / `*.otf` /
`*.ttc` under `src/` that no entry declares is a DEP015 failure**, so vendoring a face without
recording it is a red build. `licence-gate sbom-merge` then splices the manifest's rows into
`artifacts/sbom/rendlio.sbom.json` as CycloneDX `file` components — name, version, supplier,
originator, copyright, SPDX licence id, upstream coordinates and the SHA-256 from the row, never
recomputed — on every build, and into the release BOM on every tag. The full contract is
`tools/licence-gate/README.md` §9–§10; ADR-006 records the SBOM side and ADR-007 the gate's remit.
`docs/DEVELOPMENT.md` §5's "record it in an ADR + SBOM" is therefore satisfied by both halves,
and each half is executed rather than described.

The other thing enforced is that the record matches the bytes.
`tests/Rendlio.Text.Tests/BundledAssetsTests.cs` reads the embedded manifest, hashes every embedded
resource it names, and compares the assembly's resource set against the manifest's row set in both
directions. Re-vendoring a face without updating its row is a red build; adding a row without the
file is the same; so is a stray `.ttf` that no row claims. This is the arrangement
`spec/fuzz-seeds/README.md` and `tests/Rendlio.Fuzz.Tests/FuzzSeedProvenanceTests.cs` already use
for the fuzz corpora. The gate deliberately does **not** duplicate it: whether the bytes match the
record has one source, and it is this test.

`.gitattributes` marks `src/Rendlio.Text/Assets/Licenses/**` as `-text` for the same reason the
fuzz seeds are: their bytes are hash-pinned, so no checkout may be allowed to rewrite their line
endings. The `.ttf` files were already covered by the repo's `*.ttf binary` rule.

## Alternatives considered

- **Ship no fonts; require `--fonts-dir`.** Rejected by URS-ENG-FNT-02 ("self-contained: bundled
  open fonts, no system dependency") and by FS-06 §1 step 6, which needs a last-resort font that is
  always present. It would also leave sandbox mode (FS-12 §12.4) with no font at all.
- **Take the fonts from a NuGet package** so the existing licence gate sees them. No maintained
  package ships Carlito or Caladea under a licence this policy allows, and adding a package to be
  seen by a gate is the tail wagging the dog; the manifest plus the sibling work item covers the
  same ground without a dependency nobody wants.
- **Bundle Liberation Sans/Serif too**, which are metric-compatible with Arial and Times New Roman
  where Carlito and Caladea are only substitutes. That was FS-06 OPEN-1, an explicit **M4**
  evaluation, and out of scope here (M1 plan §4) — "not foreclosed", which is what it turned out to
  be: **`docs/adr/018-bundled-metric-substitutes.md` took it**, retagged OPEN-1 to M1 and bundled
  Liberation Sans, Serif and Mono, Selawik and Gelasio beside these two. The §3 rows this ADR calls
  stop-gaps below are the ones it upgraded. Nothing in *this* ADR changed: its ten files, their
  provenance and their licence check stand as written, and ADR-018's twenty-one join them under the
  same rules.
- **Bundle a CJK face.** Out at M1 by the same plan §4: Noto Sans CJK alone is an order of
  magnitude larger than everything vendored here. FS-06 §10 detects uncovered CJK and says so
  (W5006) rather than guessing.

## Consequences

- **Repository and assembly grow by ~3.09 MB** (3,085,751 bytes): Carlito is 2.73 MB of it — it
  carries a much larger glyph repertoire than Caladea's 0.33 MB — and the two licence texts are
  8.8 KB. This is a one-time cost paid in every distribution; FS-06 §11's subsetting means it is
  *not* paid per produced PDF.
- **Updating a font is an ADR-touching change.** The manifest row, the hash, and the commit pin all
  move together, and the test fails until they agree. That is the intended friction: a silent font
  update changes glyph advances, which changes line breaks, which changes rendered pages.
- **`Rendlio.Text` now has embedded resources**, so it is the first engine project where a dropped
  MSBuild item is a runtime failure rather than a compile error. `LogicalName` is stated explicitly
  in the csproj rather than inherited from `$(RootNamespace)` so that a folder rename cannot quietly
  rewrite the names the manifest and the tests both spell out.
