# ADR-016 — Vendoring a CC0 sRGB ICC profile into `Rendlio.Render.Pdf`

**Status:** accepted (`src/Rendlio.Render.Pdf/Assets/`)
**Context:** FS-07 §7 row 3 (embedded ICC sRGB OutputIntent), FS-07 §5 (the OutputIntent is what
makes `DeviceRGB` operands device-independent, in **both** profiles), FS-07 §8.3 (the OutputIntent
and its ICC stream hold a fixed slot in the object traversal), FS-00 §5 (licence policy, vendored
assets), URS-SEC-02 (self-contained emission — bundled, never fetched),
`docs/DEVELOPMENT.md` §5 ("… or with attribution-compliant vendoring — record it in an ADR +
SBOM"), CONTRIBUTING.md ("Dependency licences: MIT/Apache-2.0/BSD/OFL only"), ADR-011 (the worked
precedent for a vendored binary in `src/`). Tracker: RE-686.

## Decision

Two files are vendored into `src/Rendlio.Render.Pdf/Assets/` and embedded in the
`Rendlio.Render.Pdf` assembly:

| File | Role |
|---|---|
| `Icc/sRGB-v2-magic.icc` | FS-07 §7 row 3's `/DestOutputProfile`; the profile FS-07 §5's `DeviceRGB` operands are read against |
| `Licenses/CompactIccProfiles-CC0.txt` | the full CC0 1.0 Universal text, as the record of the terms |

`Assets/manifest.json` is the provenance record; `Assets/README.md` is the directory's rules.
**`CC0-1.0` is added to `spec/dependency-policy.json`'s `allowedLicences` and to FS-00 §5's
allow-list** — see "Why the allow-list moved" below, because that is the load-bearing part of this
decision rather than the file choice.

## Provenance

Both files came from one pinned commit of one repository:

| | |
|---|---|
| Upstream | `https://github.com/saucecontrol/Compact-ICC-Profiles` |
| Commit | `bdd84663061bc4ae95ca70decff54f581e27f702` (committed 2023-06-07T04:59:05Z, `master`) |
| Paths | `profiles/sRGB-v2-magic.icc`, `license` |
| Retrieved | 2026-11-06 |
| Release | the collection is not versioned or tagged; the commit **is** the version |

The retrieval is verifiable rather than asserted, by the same method ADR-011 used. Every file's
**git blob SHA-1** — `SHA-1("blob <len>\0" ‖ content)` — was computed locally and compared against
the `sha` the GitHub contents API reports for that path at that commit; both matched. Blob SHA-1 is
the check that ties the bytes to *upstream's history*, which a SHA-256 of our own copy cannot do.

| File | Bytes | Upstream path | git blob SHA-1 | SHA-256 |
|---|---|---|---|---|
| `Icc/sRGB-v2-magic.icc` | 736 | `profiles/sRGB-v2-magic.icc` | `b29f729dbff1d6eae55aa62418f79b42b1fce9e8` | `af4efe28f6d311799865f325ba39184a2e978b113ca74124d60af7de22b105f4` |
| `Licenses/CompactIccProfiles-CC0.txt` | 6552 | `license` | `550e190e5c9ddeff82695fd411ca16edc5e4980e` | `469d87b5fa48f8aaf69e25f4fcac3a309c97dbb7d561b917638abdb640e004d9` |

Re-derive either row with:

```bash
curl -sL https://raw.githubusercontent.com/saucecontrol/Compact-ICC-Profiles/bdd84663061bc4ae95ca70decff54f581e27f702/profiles/sRGB-v2-magic.icc \
  | sha256sum      # -> af4efe28…05f4
```

**The licence text ends without a newline** — its last three bytes are `.0/`, the tail of
`https://creativecommons.org/publicdomain/zero/1.0/`. That is upstream's file byte for byte and it
stays that way: appending a terminator would break both hashes above and cost the provenance, to
satisfy a rule about files this repository writes. `dotnet format` does not read it (it is an
`EmbeddedResource`, not a Roslyn document), and
`tests/Rendlio.Render.Pdf.Tests/BundledIccProfileTests.cs` states the exemption and its reason.

## Licence check

| Component | Version | Licence | SPDX | Allowed by FS-00 §5 |
|---|---|---|---|---|
| Compact ICC Profiles | commit `bdd8466` | Creative Commons CC0 1.0 Universal | `CC0-1.0` | yes — **as amended by this ADR** |

Read from the text actually fetched and from the upstream project's own statement, not from a
memory of what these profiles are licensed under:

- `license` in the repository root is the verbatim **CC0 1.0 Universal** legal text, opening
  `CC0 1.0 Universal` / `Statement of Purpose`.
- `readme.md` states it in prose: "All profiles in this collection are released to the public
  domain under the Creative Commons CC0 license. They are free from restrictions on distribution
  and use to the extent allowed by law."
- The profile's own `cprt` tag reads `CC0`, so the claim travels inside the bytes as well as beside
  them.
- GitHub's own licence detection reports `CC0-1.0` for the repository.

CC0 is a public-domain dedication: it requires no attribution, no notice retention and no
share-alike. The text is vendored anyway, so that `evidence` in the dependency policy points at
something in this tree rather than at a URL that can rot.

### The two profiles that were rejected, and why

The candidates were checked before the bytes were taken, which is the half of this that ADR-011's
Caladea paragraph exists to insist on.

- **Elle Stone's `elles_icc_profiles`** (`ellelstone/elles_icc_profiles`, `sRGB-elle-V2-srgbtrc.icc`)
  — **rejected on its licence.** Its `LICENSE` reads "The ICC profiles that are included with the
  profile-making code are released under the Creative Commons Attribution-Share-Alike Unported
  license, version 3.0", and the profile-making code itself is GPL-2.0-or-later. `CC-BY-SA-3.0` is
  a share-alike copyleft licence and `GPL-*` is in `bannedLicencePatterns`; neither is admissible
  under FS-00 §5 at any level of usefulness. GitHub reports the repository as `NOASSERTION`, so
  the file had to be read.
- **The ICC's own `sRGB_IEC61966-2-1_black_scaled.icc` and `sRGB2014.icc`** (color.org), and
  **the HP/Microsoft `sRGB Color Space Profile.icm`** that ships with Windows — **rejected on their
  licences**, both of which are permissive-looking bespoke grants with no SPDX identifier
  (the HP one is HPND-shaped; the ICC one is the ICC profile licence). Each would have meant
  admitting a licence *family* to the allow-list on a reading of unfamiliar bespoke text, which is
  a strictly larger decision than admitting CC0. These two are also the only profiles whose `desc`
  tag literally reads `sRGB IEC61966-2.1` — see the next section.

## What FS-07 §7 row 3 asks for, and what this file is

The row says "bundled sRGB IEC61966-2.1 profile". The vendored file **is** an sRGB IEC 61966-2-1
colour-space profile, and this is checkable from its bytes rather than from its name:

| Fact | Value, read from the file |
|---|---|
| ICC version | 2.1.0 (`0x02100000`) |
| Device class | `mntr` |
| Data colour space | `RGB ` → FS-07 §7 row 3's `/N 3`, `/Alternate /DeviceRGB` |
| PCS | `XYZ ` |
| White point (`wtpt`) | 0.9505, 1.0, 1.0890 — D65, the sRGB illuminant |
| Primaries (`rXYZ`+`gXYZ`+`bXYZ`) | sum to 0.964202, 1.0, 0.824905 — the D50 PCS illuminant to within 1/65536, which is the "well-behaved profile" criterion |
| TRC | one 182-point `curv`, shared by all three channels |

Upstream states the derivation: "These profiles are defined using the true sRGB primaries, as
defined in both the sRGB and scRGB standards, using the process defined in the ICC's extension spec
for sRGB profile makers."

**Its `desc` tag reads `sRGB`, not `sRGB IEC61966-2.1`**, and that difference is recorded here
rather than smoothed over. The terse description is a size optimisation of the collection's, not a
different colour space, and FS-07 states no requirement on the description string — so nothing in
the FS is unmet. It is called out because the two profiles whose `desc` does carry the long form are
exactly the two rejected above, so a reader who greps for the string will not find it, and the
`/OutputConditionIdentifier` this front writes says `sRGB IEC61966-2.1` (transcribed from the FS
row) while the profile it points at says `sRGB`. If the veraPDF sibling finds a rule that compares
the two, this is the paragraph to start from.

### ICC v2 rather than v4, and the swap path

The collection offers `sRGB-v4.icc` (480 bytes, an exact parametric `para` TRC, no packing tricks)
and three v2 variants. The v2 `-magic` one is bundled, deliberately:

- **Version 2.1.0 is admissible under every part of ISO 19005**, including PDF/A-1, which admits
  only ICC v2. FS-07's `PdfProfile` enum has two members today and neither is PDF/A-1 — but the
  OutputIntent is written into `Pdf17` documents too (§5), whose consumers we do not know, and
  upstream's own guidance is that "V2 has better software support" and that the V4 profiles are
  "the best choice … if you know the software reading the image is V4 compatible". We do not.
- **The 182-point curve is not a concession.** Upstream: "these curves have been tuned so that in
  many cases they will give greater accuracy than the standard TRCs despite the smaller size" —
  the standard profiles use 1024 points. So "sampled rather than parametric" is not an
  approximation relative to the reference profile FS-07 §7 row 3 names.

**The one open risk, stated rather than discovered later.** The v2 variants use the packing upstream
describes as "abuse the spec": the `desc` tag's length covers its trailing legacy ScriptCode buffer,
and those bytes are also the `cprt`, `wtpt`, `rXYZ` and `gXYZ` tag data. Tag extents therefore
overlap. Nothing this repository does is affected — `IccProfileHeader` reads only the first 132
bytes, and the profile is copied verbatim into the stream — but a validator that asserts
non-overlapping tag data would object. veraPDF is not wired up in this tree yet
(`F-PDF-a2b`'s child owns that), so this is unverified. **If it objects, the swap is
`profiles/sRGB-v4.icc` at the same commit under the same CC0 licence**: one file, its two hashes,
its manifest row, and this section. No code changes — `/N` and `/Alternate` are read from the
header, and the v4 profile is `RGB `/`mntr` too.

## Why the allow-list moved

FS-00 §5 said "MIT / Apache-2.0 / BSD / OFL only", and `spec/dependency-policy.json` encoded that as
`allowedLicences: [Apache-2.0, BSD-2-Clause, BSD-3-Clause, MIT, OFL-1.1]`. `CC0-1.0` is now a sixth
entry. That is a policy amendment and it is argued here because the gate will not argue it:
`bannedLicencePatterns` does not match `CC0-1.0`, so the gate would have accepted the row silently
once the allow-list contained it.

The case:

1. **A public-domain dedication grants strictly more than the four listed licences.** MIT, BSD and
   Apache-2.0 each attach conditions to redistribution — notice retention, and in Apache's case a
   NOTICE file and patent terms. CC0 attaches none. Admitting it widens the *list* and narrows
   nothing about what Rendlio Sheets may ship.
2. **It is not a copyleft foothold.** CC0 has no share-alike clause and no reciprocal obligation;
   `CC-BY-SA-3.0`, which the rejected Elle Stone profiles carry, is the licence in that family this
   policy must keep out, and it is not what is being admitted. The `bannedLicencePatterns` list is
   untouched.
3. **The alternative was worse.** The only sRGB profiles whose description string matches the FS row
   verbatim carry bespoke, un-SPDX'd grants (see above); taking one would have meant admitting an
   unfamiliar licence text rather than the most-permissive standard instrument there is.
4. **The scope is one component, and the gate keeps it that way.** A `vendoredAssets` or `packages`
   entry claiming `CC0-1.0` still needs its own ADR and its own `evidence` (FS-00 §5, DEP003), and
   `tools/licence-gate.Tests/RealRepositoryTests.cs` pins the whole allow-list and the whole set of
   vendored licences, so a seventh licence family cannot arrive without an assertion changing.

## Enforcement — the three mechanisms, and which covers what

ADR-011 closed the gap where a vendored binary was visible to no gate. This ADR keeps it closed for
a second *class* of file, which took a deliberate widening:

- **`spec/dependency-policy.json` `vendoredAssets`** gains a `CompactIccProfiles` entry declaring
  both paths, the SPDX id, the manifest and the evidence. `tools/licence-gate check` holds it to the
  FS-00 §5 rules and cross-checks the declaration against `Assets/manifest.json` in both directions
  (DEP004/DEP005/DEP011/DEP014/DEP016).
- **`licence-gate sbom-merge`** splices both files into the CycloneDX SBOM as `file` components,
  taking every field from the manifest row.
- **DEP015's binary sweep now covers `.icc`.** It scanned `.otf`/`.ttc`/`.ttf` only, so *this*
  vendored binary — and any future one — could have been committed under `src/` with no entry, no
  licence and no ADR, and every gate would have stayed green. `VendoredAssetScanner`'s own comment
  calls widening that list "a deliberate edit"; this is the edit, and it is what makes the sentence
  "the gate fails on a file under `src/**` that nothing declares" true of the file this ADR
  vendors rather than only of fonts.

Whether the bytes match the record is **not** the gate's job and is deliberately not duplicated
there (`tools/licence-gate/README.md` §9): `tests/Rendlio.Render.Pdf.Tests/BundledIccProfileTests.cs`
hashes every embedded resource against its manifest row, compares the assembly's resource set
against the row set in both directions, checks the embedded copy against the file committed under
`src/`, and asserts that this document states the pin the manifest was built from — so re-vendoring
at a new commit cannot leave the ADR describing bytes the repo no longer has.

`.gitattributes` marks `*.icc` as `binary` and
`src/Rendlio.Render.Pdf/Assets/Licenses/**` as `-text`, for the reason ADR-011 gives: their bytes
are hash-pinned, so no checkout may be allowed to rewrite their line endings.

## Alternatives considered

- **Generate the profile at build time or at first use** (SkiaSharp's `SKColorSpace`, or a
  hand-written ICC writer). Rejected three ways: `Rendlio.Render.Pdf` deliberately references
  neither SkiaSharp nor anything above stage 6 (FS-00 §3 R1, and the csproj's own comment on the
  omissions); Skia's output is a property of the Skia version, so the emitted bytes would move with
  a package bump, which is FS-07 §8's determinism clause failing for the same reason ADR-015 §A
  rejected the platform compressor; and FS-07 §7 row 3 says *bundled*.
- **Take a profile from a NuGet package** so the existing licence gate sees it without a
  `vendoredAssets` row. No maintained package ships an sRGB ICC profile under a licence this policy
  allows, and adding a package to be seen by a gate is the tail wagging the dog — ADR-011 rejected
  the same move for the fonts, and the `vendoredAssets` section it produced is what makes the row
  unnecessary now.
- **Add an ICC-parsing package** to read `/N` and `/Alternate`. Rejected: 132 bytes of big-endian
  integers at fixed offsets against a permanent transitive dependency for every consumer of
  `Rendlio.Sheets` (FS-00 §5, ADR-007). `IccProfileHeader` is the whole of what was needed.
- **Hardcode `/N 3` and `/Alternate /DeviceRGB`** and skip the header parse. Rejected: it is
  correct for exactly as long as the bundled profile is RGB, and the one change that would make it
  wrong — swapping in a greyscale or CMYK profile — is also the one change that would leave every
  assertion made against the current asset passing. `IccProfileHeaderTests` covers the greyscale and
  CMYK headers this tree has no asset for.
- **Ship the OutputIntent only in `PdfA2b`**, since §7 is the PDF/A-2b checklist. Rejected by FS-07
  §5, which says "present in **both** profiles" of the same object, and by what it would mean: a
  `Pdf17` document whose `DeviceRGB` operands nothing characterises, which under FS-00 §3 R2 would
  then owe a warning — over a profile we bundle and could simply have named.

## Consequences

- **Repository and assembly grow by 7,288 bytes** (736 of profile, 6,552 of licence text). Paid
  once per distribution; the profile is also emitted into every produced PDF, where it costs 611
  bytes after the FS-07 §8.4 Flate.
- **`Rendlio.Render.Pdf` now has embedded resources**, so it joins `Rendlio.Text` as a project where
  a dropped MSBuild item is a runtime failure rather than a compile error. `LogicalName` is stated
  explicitly in the csproj rather than inherited from `$(RootNamespace)` so that a folder rename
  cannot quietly rewrite the names the manifest and the tests both spell out.
- **Updating the profile is an ADR-touching change.** The manifest row, both hashes, the commit pin
  and this document move together, and `BundledIccProfileTests` fails until they agree.
- **`CC0-1.0` is now sayable in the dependency policy.** The next component that wants it still
  needs its own ADR and evidence; what this ADR removes is the need to re-argue the licence family.
- **One thing is left unverified and named:** whether veraPDF accepts the overlapping tag extents of
  the v2 packing. The swap path above is one file and two hashes.
