# `src/Rendlio.Text/Assets/` — the FS-06 §2 bundled fonts

Eight vendored font faces and the two SIL OFL 1.1 texts that license them. Nothing here is
generated and nothing here is edited by hand: every file arrived byte-for-byte from an upstream
commit, and `manifest.json` is the record of which one.

```
Assets/
├── manifest.json          # one row per file: provenance, SPDX licence, sha256
├── Fonts/                 # Carlito + Caladea, Regular/Bold/Italic/BoldItalic
└── Licenses/              # one full OFL 1.1 text per family, copyright header intact
```

`docs/adr/011-bundled-fonts-carlito-caladea.md` is the decision, the licence verification and the
retrieval record. Read it before changing anything in this directory.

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
5. **No new family without a decision.** No CJK face at M1 (plan §4) and no Liberation Sans/Serif
   (FS-06 OPEN-1 is an M4 evaluation). Anything added here is an ADR and a licence check first.

## Re-vendoring a face

```bash
COMMIT=<google/fonts commit>
curl -sLO https://raw.githubusercontent.com/google/fonts/$COMMIT/ofl/carlito/Carlito-Regular.ttf

# Provenance: the bytes must be upstream's blob, not merely a file of the right size.
printf 'blob %d\0' "$(stat -c%s Carlito-Regular.ttf)" | cat - Carlito-Regular.ttf | sha1sum
#   -> must equal the `sha` the GitHub contents API reports for that path at that commit,
#      and go into the row's upstreamBlobSha1

sha256sum Carlito-Regular.ttf     # -> the row's sha256
stat -c%s Carlito-Regular.ttf     # -> the row's sizeBytes
```

Then update the row's `upstreamCommit`, `upstreamBlobSha1`, `retrieved`, `sizeBytes`, `sha256` and
— if upstream bumped it — `version`, which is the font's own `name` ID 5. Run
`dotnet test tests/Rendlio.Text.Tests` and add a note to ADR-011 saying what moved and why.

## Where these files show up outside this directory

`manifest.json` carries CycloneDX-shaped fields (`name`, `version`, `supplier`, `originator`,
`licence`, `upstreamUrl`, `sha256`) because two things outside this directory read them:

- **`spec/dependency-policy.json`** declares all ten paths in its `vendoredAssets` section, under
  `Carlito` and `Caladea`. `tools/licence-gate check` compares that declaration against this
  manifest in both directions and against the tree, and fails the build on a `*.ttf` / `*.otf` /
  `*.ttc` under `src/` that no entry declares — so adding a face here without declaring it there is
  a red build, and the reverse is too.
- **`licence-gate sbom-merge`** splices the rows into `artifacts/sbom/rendlio.sbom.json` on every
  build, and into the release BOM on every tag, as CycloneDX `file` components carrying the SHA-256
  from the row rather than one recomputed at merge time.

So a row's fields are load-bearing in three places now: this directory's tests (the bytes), the
licence gate (the declaration), and the SBOM (the artifact a consumer audits). Contract:
`tools/licence-gate/README.md` §9–§10. Decision: ADR-011, with ADR-006 for the SBOM and ADR-007 for
the gate.
