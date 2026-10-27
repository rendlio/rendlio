# ADR-013 — The `ofl-only` candidate font profile is locked-and-fetched, not vendored

**Status:** accepted (`spec/font-profiles/ofl-only/`, `tools/font-profiles/`)
**Context:** FS-13 §2.5 (dual candidate font profiles, URS ENG-22), FS-06 §1 (font resolution),
FS-06 §2 (bundled fonts), FS-00 §5 (licence policy), `docs/DEVELOPMENT.md` §5
("Permissively-licensed OSS … may be used *as dependencies* or with attribution-compliant
vendoring — record it in an ADR + SBOM"), ADR-011 (the vendoring precedent this follows),
CONTRIBUTING.md ("Dependency licences: MIT/Apache-2.0/BSD/OFL only")

## Decision

The 32 font files of the FS-13 §2.5 `ofl-only` candidate profile are **not committed to this
repository**. What is committed is the record:

| File | What it is |
|---|---|
| `spec/font-profiles/ofl-only/fonts.lock.json` | §2.5's lock — `(family, file, sha256)` plus size, for all 32 files |
| `spec/font-profiles/ofl-only/sources.lock.json` | the fetch manifest — a canonical URL per file, or an archive plus the member path inside it |
| `spec/font-profiles/ofl-only/manifest.json` | ADR-011-shaped provenance for the four OFL texts that *are* vendored |
| `spec/font-profiles/ofl-only/licenses/*.txt` | those four texts |

`tools/font-profiles/fetch.ps1` materialises the profile into a git-ignored `fonts/ofl-only/`,
checking every byte against the lock before placing it; `tools/font-profiles verify` refuses to let
anything score under a profile whose directory does not match. FS-13 §2.5's requirement — "before
any run under a profile, every locked file must exist and hash-match" — is therefore executed rather
than described, and it is executed without a network: the lock is committed, and verifying it reads
only local files.

FS-13 §2.5's option to vendor was taken for the parts where the cost is trivial and refused where it
is not. **The licence texts are vendored** (17,493 bytes across four files, declared in
`spec/dependency-policy.json` under `vendoredAssets` and spliced into the SBOM by `licence-gate
sbom-merge`). **The font binaries are not.**

## Why not vendor the fonts

Size, measured rather than estimated:

| Component | Bytes |
|---|---|
| Noto Sans CJK Regular + Bold (`.ttc`, JP/KR/SC/TC/HK) | 39,535,544 |
| Carlito (4 faces) | 2,734,244 |
| Noto Serif (4) | 2,995,620 |
| Noto Sans (4) | 2,538,272 |
| Liberation Sans/Serif/Mono (12) | 4,359,164 |
| Noto Sans Arabic (2) | 496,352 |
| Caladea (4) | 333,228 |
| **Total** | **52,992,424** (~50.5 MiB) |

ADR-011 vendored 3.09 MB and called that "a one-time cost paid in every distribution". This is
seventeen times that, in a repository whose own README tells contributors that fixtures stay under
200 KB — and three quarters of it is one component FS-06 §10 already declines to bundle in the
product for the same reason ("Noto Sans CJK is ~35 MB per weight; bundling would triple package
size"). It also
buys nothing the lock does not: these bytes are *test infrastructure*, fetched onto a CI runner or a
developer's box once and cached, not shipped to a customer. Vendoring them would put 50 MB into
every clone of the repository forever so that a nightly job could avoid one download.

FS-13 §2.5's own text sanctions the alternative, and this is it: a locked fetch manifest with
canonical URLs, `fonts.lock.json` still pinning every hash, and a verifier that refuses to run on an
unfetched or mismatched profile.

## What the two records are, and why they are two

`fonts.lock.json` answers *is this directory the profile that was locked*. That is the question a
gate asks, and the only one a run may proceed on. `sources.lock.json` answers *where would a machine
that does not have these bytes get them* — a different question, whose answer contains URLs and
therefore must never be on a gate's path.

There is **exactly one SHA-256 per file**, and it lives in the lock. The fetch manifest carries
coordinates only, so there is no second copy of a hash to drift; the one hash that is not in the
lock is the Liberation tarball's, because an archive is not a profile file and has nowhere else to
be recorded. `tools/font-profiles.Tests/CommittedProfilesTests` pins the two files to the same file
set, so a URL pointing at a file nothing verifies, or a locked file with no way to be obtained, is a
test failure rather than a discovery made on a runner.

## Provenance

Every hash below was measured from the bytes actually fetched on **2026-10-27**. Nothing was copied
from a memory of what these fonts hash to.

| Component | Upstream | Pin | Paths |
|---|---|---|---|
| Carlito, Caladea | `https://github.com/google/fonts` | commit `6a003b5eb672dc8bf5bff5937cf5863f8b175445` | `ofl/carlito/`, `ofl/caladea/` |
| Noto Sans, Noto Serif, Noto Sans Arabic | `https://github.com/notofonts/notofonts.github.io` | commit `3a06b1c521155492df224d33464b3c7b2852d861` | `fonts/<Family>/hinted/ttf/` |
| Noto Sans CJK | `https://github.com/notofonts/noto-cjk` | commit `f8d157532fbfaeda587e826d4cd5b21a49186f7c` | `Sans/OTC/` |
| Liberation Sans/Serif/Mono | `https://github.com/liberationfonts/liberation-fonts` | release `2.1.5` (tag commit `4b0192046158094654e865245832c66d2104219e`) | `liberation-fonts-ttf-2.1.5.tar.gz`, archive `sha256 7191c669bf38899f73a2094ed00f7b800553364f90e2637010a69c0e268f25d0` |

**Carlito and Caladea were cross-checked against the tree.** All eight hashes fetched here are
byte-identical to the ones `src/Rendlio.Text/Assets/manifest.json` already records under ADR-011 —
same commit, same files. The profile and the bundled set are therefore provably the same faces, which
is what makes an `ofl-only` score comparable to what the engine does with its own bundled fonts.

**Liberation is an archive because upstream distributes it as one.** `liberationfonts/liberation-fonts`
builds its TTFs at release time and stores none in git; the release notes for 2.1.5 link the
`liberation-fonts-ttf-2.1.5.tar.gz` attachment, and that is the canonical artefact. The fetch checks
the archive's own SHA-256 *before* unpacking it — an archive is code as far as a tar reader is
concerned, and unpacking one nobody vouched for in order to find out whether it was the right one is
the wrong order — and then checks each extracted member against the lock.

Re-derive any row with:

```bash
curl -sL https://raw.githubusercontent.com/notofonts/noto-cjk/f8d157532fbfaeda587e826d4cd5b21a49186f7c/Sans/OTC/NotoSansCJK-Regular.ttc \
  | sha256sum      # -> the fonts.lock.json row's sha256
```

## Licence check

| Component | Version | Licence | SPDX | Allowed by FS-00 §5 |
|---|---|---|---|---|
| Carlito | 1.104 | SIL Open Font License 1.1 | `OFL-1.1` | yes |
| Caladea | 1.001 | SIL Open Font License 1.1 | `OFL-1.1` | yes |
| Liberation | 2.1.5 | SIL Open Font License 1.1 | `OFL-1.1` | yes |
| Noto Sans, Noto Serif | notofonts.github.io @ `3a06b1c5` | SIL Open Font License 1.1 | `OFL-1.1` | yes |
| Noto Sans Arabic | ″ | SIL Open Font License 1.1 | `OFL-1.1` | yes |
| Noto Sans CJK | noto-cjk @ `f8d15753` | SIL Open Font License 1.1 | `OFL-1.1` | yes |

Read from the licence text actually fetched, and then read a second time out of the fonts
themselves — OpenType `name` ID 13 (License Description) and ID 14 (License URL), which every one of
these faces carries:

| Read from | `name` ID 13 |
|---|---|
| `NotoSans-Regular.ttf` | "This Font Software is licensed under the SIL Open Font License, Version 1.1." |
| `NotoSerif-Regular.ttf` | ″ |
| `NotoSansArabic-Regular.ttf` | ″ |
| `NotoSansCJK-Regular.ttc` | ″ |
| `LiberationSans-Regular.ttf` | "Licensed under the SIL Open Font License, Version 1.1" |
| `LiberationSerif-Regular.ttf` | ″ |
| `LiberationMono-Regular.ttf` | ″ |

**The Noto texts were verified, not assumed, and the assumption would have been wrong.** The
`notofonts/notofonts.github.io` repository's **root `LICENSE` is Apache-2.0** — it covers the
project's build tooling, not the fonts — and it is the file an obvious reading would have vendored
as "the Noto licence". Taking it would have recorded an Apache-2.0 text against eight OFL faces and
looked exactly like doing this properly. The texts vendored instead are each family's own `OFL.txt`
from `google/fonts` at the ADR-011 commit, whose headers read:

- `Copyright 2022 The Noto Project Authors (https://github.com/notofonts/latin-greek-cyrillic)` —
  Noto Sans and Noto Serif share these bytes exactly (`sha256 cee9892f…`), so they share one
  vendored text.
- `Copyright 2022 The Noto Project Authors (https://github.com/notofonts/arabic)` — a different
  header, therefore different bytes, therefore its own text and its own policy row.

The other two:

- Liberation: `Digitized data copyright (c) 2010 Google Corporation, with Reserved Font Arimo, Tinos
  and Cousine. Copyright (c) 2012 Red Hat, Inc., with Reserved Font Name Liberation.` (the
  multi-line upstream header, rendered on one line in the manifest's `copyright` column).
- Noto Sans CJK: the text carries no copyright header; the collection's own `name` ID 0 reads
  `© 2014-2021 Adobe (http://www.adobe.com/).`, which is what the manifest records.

`tools/font-profiles.Tests/CommittedProfilesTests` asserts every vendored text says "SIL Open Font
License" and "Version 1.1" and does **not** say "Apache License" — the specific mistake above, made
into a test rather than a paragraph.

### The OFL obligations, and how each is met

1. **The licence and copyright notice travel with the fonts.** `fetch.ps1` copies all six governing
   texts (the four here plus ADR-011's Carlito and Caladea) into `fonts/ofl-only/licenses/` beside
   the faces, so anyone who redistributes a materialised profile has them. This repository
   redistributes no font, so no obligation attaches to the repository itself; recording the texts is
   what makes that statement checkable rather than asserted.
2. **Reserved Font Name.** Carlito reserves "Carlito", Liberation reserves "Liberation" (and Arimo,
   Tinos, Cousine); nothing here renames a face. The profile directory holds each file under its
   upstream name and the lock records the family the file itself declares.
3. **Embedding in documents.** OFL §1 permits it, and FS-06 §2 already records why no notice goes
   inside a produced PDF. Unchanged by this ADR — these faces reach a PDF only through a candidate
   render, on the same terms as the bundled ones.

## Consequences

- **The repository does not grow.** 17,493 bytes of licence text and 26,127 bytes of JSON. The 50.5 MB lives in
  a git-ignored `fonts/` and a cache beside it.
- **A profile has to be materialised before it can be scored under**, and that is a deliberate
  friction rather than an inconvenience: `verify` exits 2 on an unfetched profile, so a nightly run
  that skipped provisioning fails loudly instead of scoring a corpus against an empty font
  directory and publishing the result.
- **Updating a font is a lock-touching change.** The hash, the size, the family and (for a
  collection) the family list all move together, and the tests fail until the two records agree.
  Intended: a silent font update changes glyph advances, which changes line breaks, which changes
  rendered pages — and here it would change them on one side of a fidelity comparison only.
- **An upstream URL can rot.** `raw.githubusercontent.com` at a pinned commit and a GitHub release
  attachment are as stable as this project's other upstream pins, and no better. The mitigation is
  the lock: a mirror is a one-line change to `sources.lock.json`, and any substitute must produce
  the same bytes or the fetch refuses it. What cannot happen is a substitute being accepted quietly.
- **`fetch.ps1` needs the network and `tar`.** Both are present on the CI runners and on Windows 10
  1803+; the script is the only thing in the repository that reaches the network for a font, and
  nothing in a gate calls it.

## Alternatives considered

- **Vendor all 32 files.** Rejected on size above. Nothing about this decision is permanent: if the
  profile ever loses its CJK half, the remaining 13 MB would be a different conversation.
- **Vendor everything except Noto Sans CJK**, fetching only that. Rejected because it needs both
  mechanisms and buys neither's benefit: the repository still grows by 13 MB, the fetch and the
  verifier still have to exist, and a reader now has to know which families are which.
- **Depend on the distribution's own packages** (`fonts-liberation`, `fonts-noto-cjk`) on the Linux
  runner. Rejected: the whole point of a profile is a closed, byte-pinned set. A distribution's
  packaged font moves with the distribution, so the two scoreboard columns would differ by the
  runner's package versions as well as by their font sets — and the fidelity numbers would stop
  being reproducible across machines, which is what FS-00 §3 R4 forbids.
- **Take the fonts from a NuGet package** so the existing licence gate sees them. Same answer as
  ADR-011's: adding a package so that a gate can see it is the tail wagging the dog, and the
  `vendoredAssets` mechanism ADR-011 built already covers non-NuGet components.
- **Put the mechanism in `tests/Rendlio.Harness.Cli` as a ninth verb.** Rejected: FS-13 §7's verb
  table is settled and closed at eight, and locking a font directory is not one of them. The
  mechanism is a `tools/X` + `tools/X.Tests` pair like every other gate in this repository, and the
  harness references it the way it already references `tools/gen-features`.
