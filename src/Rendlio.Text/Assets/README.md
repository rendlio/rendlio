# `src/Rendlio.Text/Assets/` — the FS-06 §2 bundled fonts

Twenty-six vendored font faces and the five SIL OFL 1.1 texts that license them. Nothing here is
generated and nothing here is edited by hand: every file arrived byte-for-byte from an upstream
commit or a pinned release archive, and `manifest.json` is the record of which one.

```
Assets/
├── manifest.json          # one row per file: provenance, SPDX licence, sha256
├── Fonts/                 # Carlito, Caladea, Liberation Sans/Serif/Mono, Gelasio (four styles each)
│                          # and Selawik (Regular + Bold — upstream ships no italic)
└── Licenses/              # one full OFL 1.1 text per component, copyright header intact
```

Two decisions, and both are read before anything here is changed:
`docs/adr/011-bundled-fonts-carlito-caladea.md` for Carlito and Caladea, and
`docs/adr/018-bundled-metric-substitutes.md` for the other five families — which is also where
FS-06 OPEN-1 is resolved and where the `+5.10 MB` this directory grew by is argued.

## The rules

1. **The manifest and the bytes move together.** `tests/Rendlio.Text.Tests/BundledAssetsTests.cs`
   hashes every embedded resource against its row and compares the assembly's resource set against
   the row set in both directions. Re-vendoring a face without updating its row is a red build;
   editing a row without the file is a red build; a stray `.ttf` that no row claims is a red build.
2. **`manifest.json` is the enumeration authority.** `BundledFonts.Faces` and
   `BundledFonts.Licences` are built from it at runtime, in the order it lists — there is no second
   table in C# to keep in step, and the array order is part of the determinism contract
   (FS-00 §3 R4).
3. **The licence texts are byte-exact by definition**, so `.gitattributes` marks
   `Assets/Licenses/**` as `-text`. They are already LF; the attribute is there so no checkout can
   change that. The `.ttf` files are covered by the repo-wide `*.ttf binary`.
4. **`LogicalName` is stated in the csproj**, not inherited from `$(RootNamespace)`. Renaming a
   folder here must not silently rename the resource names the manifest's `resource` column and the
   tests both spell out.
5. **No new family without a decision.** Still no CJK face (FS-06 §10 detects uncovered CJK and
   says so; Noto Sans CJK alone is an order of magnitude larger than everything here). Liberation,
   Selawik and Gelasio arrived through ADR-018 and OPEN-1; anything added here is an ADR and a
   licence check first, in that order.

## Re-vendoring a face

A face pins its provenance in one of two shapes, depending on how its upstream publishes the
bytes. Use the shape its row already carries; a row must never carry both.

**From a repository blob** (Carlito, Caladea, Gelasio, and Selawik's licence text):

```bash
COMMIT=<upstream commit>
curl -sLO https://raw.githubusercontent.com/google/fonts/$COMMIT/ofl/carlito/Carlito-Regular.ttf

# Provenance: the bytes must be upstream's blob, not merely a file of the right size.
printf 'blob %d\0' "$(stat -c%s Carlito-Regular.ttf)" | cat - Carlito-Regular.ttf | sha1sum
#   -> must equal the `sha` the GitHub contents API reports for that path at that commit,
#      and go into the row's upstreamBlobSha1

sha256sum Carlito-Regular.ttf     # -> the row's sha256
stat -c%s Carlito-Regular.ttf     # -> the row's sizeBytes
```

**From a release archive** (Liberation, and Selawik's faces), whose files have no blob of their
own:

```bash
curl -sLO https://github.com/liberationfonts/liberation-fonts/files/7261482/liberation-fonts-ttf-2.1.5.tar.gz
sha256sum liberation-fonts-ttf-2.1.5.tar.gz   # -> upstreamArchiveSha256, on every row from it
tar xzf liberation-fonts-ttf-2.1.5.tar.gz     # upstreamPath is the path INSIDE the archive
sha256sum liberation-fonts-ttf-2.1.5/LiberationSans-Regular.ttf   # -> the row's sha256
```

Then update the row's pin — `upstreamCommit` + `upstreamBlobSha1`, or `upstreamRelease` +
`upstreamArchive` + `upstreamArchiveSha256` — along with `upstreamPath`, `retrieved`,
`sizeBytes`, `sha256` and, if upstream bumped it, `version`, which is the font's own `name`
ID 5. Then re-measure the per-face censuses the change moves: `FontMetricsTests`,
`MaxDigitWidthTests`, `GlyphOutlineTests` and `ContourDecoderAgreementTests` all pin values read
off these exact bytes. Run `dotnet test tests/Rendlio.Text.Tests` and add a note to the owning
ADR — 011 for Carlito and Caladea, 018 for the other five — saying what moved and why.

## Where these files show up outside this directory

`manifest.json` carries CycloneDX-shaped fields (`name`, `version`, `supplier`, `originator`,
`licence`, `upstreamUrl`, `sha256`) because two things outside this directory read them:

- **`spec/dependency-policy.json`** declares all thirty-one paths in its `vendoredAssets` section,
  under `Carlito`, `Caladea`, `LiberationBundled`, `Selawik` and `Gelasio` — the manifest's `name`
  column is the entry id, which is why the Liberation rows here read `LiberationBundled` rather than
  the family name: the id `Liberation` is already the `ofl-only` harness profile's licence text
  (ADR-014), and the gate refuses two entries with one id. `tools/licence-gate check` compares that
  declaration against this
  manifest in both directions and against the tree, and fails the build on a `*.ttf` / `*.otf` /
  `*.ttc` under `src/` that no entry declares — so adding a face here without declaring it there is
  a red build, and the reverse is too.
- **`licence-gate sbom-merge`** splices the rows into `artifacts/sbom/rendlio.sbom.json` on every
  build, and into the release BOM on every tag, as CycloneDX `file` components carrying the SHA-256
  from the row rather than one recomputed at merge time.

So a row's fields are load-bearing in three places now: this directory's tests (the bytes), the
licence gate (the declaration), and the SBOM (the artifact a consumer audits). Contract:
`tools/licence-gate/README.md` §9–§10. Decision: ADR-011 and ADR-018, with ADR-006 for the SBOM and
ADR-007 for the gate.
