# `src/Rendlio.Render.Pdf/Assets/` — the FS-07 §7 row 3 bundled sRGB ICC profile

One vendored ICC profile and the CC0 1.0 text that dedicates it to the public domain. Nothing here
is generated and nothing here is edited by hand: both files arrived byte-for-byte from an upstream
commit, and `manifest.json` is the record of which one.

```
Assets/
├── manifest.json          # one row per file: provenance, SPDX licence, sha256
├── Icc/                   # sRGB-v2-magic.icc — the §7 row 3 OutputIntent profile
└── Licenses/              # the full CC0 1.0 Universal text
```

`docs/adr/016-bundled-srgb-icc-profile.md` is the decision, the licence verification and the
retrieval record. Read it before changing anything in this directory.

## The rules

1. **The manifest and the bytes move together.**
   `tests/Rendlio.Render.Pdf.Tests/BundledIccProfileTests.cs` hashes every embedded resource against
   its row and compares the assembly's resource set against the row set in both directions.
   Re-vendoring the profile without updating its row is a red build; editing a row without the file
   is a red build; a stray `.icc` that no row claims is a red build. Same arrangement, same reason,
   as `src/Rendlio.Text/Assets/`.
2. **Nothing is fetched, at build time or at run time.** URS-SEC-02 and FS-00 §3 R3 make the engine
   offline; the profile is an `EmbeddedResource` and `BundledIccProfile` reads it out of the
   assembly. There is no download step anywhere in this repository that produces these bytes — the
   retrieval happened once, by hand, and the ADR records how to re-derive both hashes.
3. **The profile is copied verbatim into the PDF; the emitter does not interpret it.** The only
   bytes `PdfOutputIntent` reads are the ICC header's, and only to answer the two questions the
   `/DestOutputProfile` stream dictionary asks — `/N` and `/Alternate` (FS-07 §7 row 3). Everything
   past byte 132 is payload.
4. **The licence text is byte-exact by definition**, so `.gitattributes` marks `Assets/Licenses/**`
   as `-text`. It is already LF; the attribute is there so no checkout can change that. The `.icc`
   file is covered by the repo-wide `*.icc binary`.
5. **`LogicalName` is stated in the csproj**, not inherited from `$(RootNamespace)`. The default is
   identical to these strings today, which is exactly the problem — renaming `Assets/Icc/` would
   silently rename the runtime contract that `manifest.json`'s `resource` column and
   `BundledIccProfileTests` both spell out. Same trap, same treatment, as `Rendlio.Text`'s.

## Why this one profile

The short answer is in the manifest's `licence` column: `CC0-1.0`. The long answer — including the
two sRGB profiles that were rejected on their licences, and why the description string reads `sRGB`
rather than `sRGB IEC61966-2.1` — is ADR-016.
