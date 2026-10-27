# `ofl-only` — the libre-only candidate profile (FS-13 §2.5)

Mirrors a Linux/container user without the Microsoft fonts. Runs on the Linux CI runner and in
`ghcr.io/rendlio/sheets`. §2.5's list, verbatim: "Carlito, Caladea, Liberation family, Noto
Sans/Serif + Noto CJK/Arabic".

## What is locked

32 files, every hash measured from the bytes actually fetched — none derived, none copied from a
memory of what a font hashes to.

| Family | Faces | Upstream |
|---|---|---|
| Carlito | Regular, Bold, Italic, BoldItalic | `google/fonts` `ofl/carlito/` at `6a003b5e` — the same commit ADR-011 pins for the vendored copy in `src/Rendlio.Text/Assets` |
| Caladea | Regular, Bold, Italic, BoldItalic | `google/fonts` `ofl/caladea/` at `6a003b5e` |
| Liberation Sans | Regular, Bold, Italic, BoldItalic | `liberation-fonts` 2.1.5 TTF release tarball |
| Liberation Serif | Regular, Bold, Italic, BoldItalic | ″ |
| Liberation Mono | Regular, Bold, Italic, BoldItalic | ″ |
| Noto Sans | Regular, Bold, Italic, BoldItalic | `notofonts.github.io` `fonts/NotoSans/hinted/ttf/` at `3a06b1c5` |
| Noto Serif | Regular, Bold, Italic, BoldItalic | ″ `fonts/NotoSerif/hinted/ttf/` |
| Noto Sans Arabic | Regular, Bold | ″ `fonts/NotoSansArabic/hinted/ttf/` (upstream ships no italic) |
| Noto Sans CJK | Regular, Bold (`.ttc`) | `notofonts/noto-cjk` `Sans/OTC/` at `f8d15753` — two collections covering JP, KR, SC, TC and HK |

Four faces per family wherever the family ships four, because a profile carrying only Regular would
answer every bold request with a style substitution (FS-06 §1, W5009) and the scoreboard would read
the resulting drift as an engine result.

`requiredFamilies` spells the CJK entry as the families the collection actually declares — `Noto
Sans CJK JP`, `KR`, `SC`, `TC`. "Noto Sans CJK" is not a family any of these files declares, and a
required family nothing can provide would fail every verification. The collections additionally
carry the HK and Mono-CJK variants; `collectionFamilies` in the lock lists all ten.

## The bytes are not here

51 MB of them, of which the two CJK collections are 39.5 MB. They are fetched against the lock into
a git-ignored `fonts/ofl-only/`:

```bash
pwsh -File tools/font-profiles/fetch.ps1 -ProfileName ofl-only
```

`sources.lock.json` says where each file comes from — a canonical URL, or an archive plus the member
path inside it — and `fonts.lock.json` says what it must be. There is exactly one SHA-256 per file
and it is the lock's; the fetch checks every byte against it before placing the file, and the two
records are pinned to the same file set by `CommittedProfilesTests`. `docs/adr/014-ofl-only-font-profile-locked-fetch.md`
records why this route rather than in-repo vendoring.

## Licences

Every family in the table above is SIL OFL 1.1, and that was **read from the text actually fetched,
not assumed**
— the ADR-011 discipline. The trap here is real: `notofonts.github.io`'s repository-root `LICENSE`
is Apache-2.0, covering the project's build tooling and not the fonts, and vendoring that file as
the fonts' licence would have looked exactly like doing this properly. Each family's own OFL text
was taken from the family's directory, and each face's OpenType `name` ID 13 was read back as a
second, independent source.

`licenses/` carries the four texts this repository vendors, declared in `spec/dependency-policy.json`
under `vendoredAssets` and spliced into the SBOM by `licence-gate sbom-merge`:

| File | Covers |
|---|---|
| `Liberation-OFL.txt` | Liberation Sans, Serif, Mono |
| `Noto-OFL.txt` | Noto Sans, Noto Serif (upstream ships one text for both) |
| `NotoSansArabic-OFL.txt` | Noto Sans Arabic (different copyright header, so different bytes) |
| `NotoSansCJK-OFL.txt` | Noto Sans CJK |

Carlito and Caladea are absent from that list because their texts are already vendored at
`src/Rendlio.Text/Assets/Licenses/` under ADR-011; `sources.lock.json` points at those rather than
committing a second copy, and the fetch copies all six into the materialised profile's `licenses/`
so anyone redistributing that directory has the texts that govern it.
