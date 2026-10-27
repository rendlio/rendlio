# `font-profiles` — the candidate font profiles of FS-13 §2.5

The candidate (Rendlio Sheets) is rendered twice for every corpus file, under two pinned font
directories, and the scoreboard publishes both columns side by side (URS ENG-22):

| Profile | Font set | Mirrors | Runs on |
|---|---|---|---|
| `ms-fonts` | The stock Microsoft set: Aptos, Calibri, Cambria, Arial, Times New Roman, Segoe UI | a Windows user with the Office fonts installed | the Windows CI runner / the rig |
| `ofl-only` | Carlito, Caladea, the Liberation family, Noto Sans/Serif, Noto Sans Arabic, Noto Sans CJK | a Linux/container user without them | the Linux CI runner, `ghcr.io/rendlio/sheets` |

**A profile is a named, hash-locked font directory.** That is the whole mechanism, and nothing in
this project knows what a spreadsheet is: the committed half is
`spec/font-profiles/<name>/fonts.lock.json`, a list of `(family, file, sha256)`; the materialised
half is a directory the candidate render is handed as `--fonts-dir`; and this tool is what stands
between the two. `--use-system-fonts` is never passed (FS-06 §1 step 2), which is what makes a
profile a *closed set* — the two scoreboard columns then differ by their font sets and by nothing
else, rather than by whatever the runner happened to have installed.

**Before any run under a profile, every locked file must exist and hash-match.** A mismatch, a
missing file, an undeclared extra, or a profile that was never registered is an *infrastructure*
error — harness exit code 2 (FS-13 §4.2) — and never a fidelity result. A run whose font set was
not the one the baseline was measured against has not measured the engine.

## Where things live, and why the split is visible

```
tools/font-profiles/                 the MECHANISM — family-shared, format-agnostic
  fetch.ps1                          the one thing here that touches the network (opt-in, never in a gate)
spec/font-profiles/
  ms-fonts/fonts.lock.json           the CONTENTS — rig-side, product-specific
  ofl-only/fonts.lock.json
  ofl-only/sources.lock.json         where every ofl-only byte comes from
  ofl-only/manifest.json             provenance for the licence texts this repo does vendor
  ofl-only/licenses/*.txt            the four OFL texts (the fonts themselves are NOT committed)
fonts/<profile>/                     the MATERIALISED half — git-ignored, never committed
```

A profile's *bytes* are in neither repository half. `ms-fonts` is Microsoft's — **no Microsoft font
binary is ever added to this repository, under any circumstance** — and `ofl-only` is ~51 MB of OFL
binaries of which Noto Sans CJK alone is 39.5 MB. `docs/adr/014-ofl-only-font-profile-locked-fetch.md`
records that decision and the licence check behind it.

## Verbs

```
font-profiles verify   --profile <p> [--dir <d>]
font-profiles record   --profile <p> --from <dir> [--from <dir> ...]
font-profiles bind     --profile <p> --from <dir> [--from <dir> ...] [--dir <d>]
font-profiles hash-list (--profile <p> | --dir <d>)
```

Global: `--repo-root <d>` (default: the nearest ancestor with `rendlio.sln`). `--help` prints the
grammar and exits 0.

- **`verify`** — the gate. Reads the profile's lock, holds it against the profile's fetch manifest
  where there is one, then reads the materialised directory, and reports every disagreement. Exit 0
  or 2.
- **`record`** — writes the lock from font files already on this machine. Selects by the family each
  file *declares* (OpenType `name` ID 16, else ID 1 — FS-06 §1), never by its file name, and the two
  faces that show why point opposite ways: `ARIALN.TTF` declares Arial Narrow and is left out, while
  `seguisb.ttf` declares ID 1 "Segoe UI Semibold" and ID 16 "Segoe UI" and so is recorded, under
  Segoe UI. Refuses to write when the machine lacks a family the profile requires.
- **`bind`** — resolves the locked files out of local directories, checks every one against the
  lock, and only then copies the set in. Nothing is copied unless everything resolves — including
  the destination, which is refused (`FNT006`) when it still holds a face the lock has since
  dropped, so a bind that succeeds means the next `verify` will too. It removes nothing: clear the
  directory and bind again.
- **`hash-list`** — prints the FS-13 §2.5 font-list hash (below).

`--from` is repeatable and ordered: the first directory that offers a file name wins, so a per-user
Windows install shadowing a machine-wide one is decided by what the operator typed rather than by
directory enumeration order.

## Exit codes

`0` the profile is what its lock says it is. `2` anything else. There is deliberately **no `1`**:
FS-13 §4.2's 1 is a *gate failure*, which is a statement about the corpus, and nothing here has
opened a workbook.

## Findings

| Code | Meaning |
|---|---|
| `FNT001` | A file could not be read or written, is not JSON, or the profile is not materialised |
| `FNT002` | The lock's shape is wrong: unknown field, unsupported `schemaVersion`, bad `state`, a row naming a path rather than a file name, a non-hex `sha256`, a duplicate row |
| `FNT003` | The profile may not be scored under: `unregistered`, or `locked` with no rows |
| `FNT004` | A locked file is not in the profile directory |
| `FNT005` | A locked file's size or SHA-256 does not match the lock |
| `FNT006` | The directory holds a font file the lock does not declare — the closed set leaking |
| `FNT007` | A family the profile requires is provided by no locked file |
| `FNT008` | A profile name FS-13 §2.5 does not define (a third is an amendment to that section) |
| `FNT009` | `sources.lock.json` and `fonts.lock.json` describe different file sets |

## `fonts.lock.json`

```json
{
  "schemaVersion": 1,
  "profile": "ofl-only",
  "state": "locked",
  "requiredFamilies": ["Caladea", "Carlito", "..."],
  "fonts": [
    { "family": "Carlito", "file": "Carlito-Regular.ttf", "sha256": "f641…", "sizeBytes": 628032 },
    { "family": "Noto Sans CJK JP", "file": "NotoSansCJK-Regular.ttc", "sha256": "…", "sizeBytes": 19484784,
      "collectionFamilies": ["Noto Sans CJK JP", "Noto Sans CJK KR", "…"] }
  ]
}
```

- `state` is `locked` or `unregistered`. An unregistered lock states what the profile must provide
  and records no file — the `ms-fonts` case until the rig registration of FS-13 §2.1. Verifying one
  is `FNT003`, whatever its directory holds, because a lock with no rows would otherwise let an
  *empty* directory verify and a run proceed with no font at all.
- `requiredFamilies` is the FS-13 §2.5 contract, stated separately from the rows because the two
  answer different questions: the rows say what was recorded, this says what was asked for. A
  profile that quietly lost a family would otherwise verify clean.
- `family` is read from the bytes. `collectionFamilies` lists every family a `.ttc` declares —
  `NotoSansCJK-Regular.ttc` declares ten and none of them is "Noto Sans CJK".
- The file is written in one canonical form (2-space indent, ordinal row order, LF, UTF-8 without a
  BOM, one trailing newline), so re-recording an unchanged machine produces a zero-line diff and a
  one-line diff means one face moved. `CommittedProfilesTests` holds both committed locks to it.

## The font-list hash

FS-13 §2.5 requires the rig machine's font list to be hashed into every `oracle.json`; §2.2 item 3
carries the field, `fontListHash`. The canonical form is one line per **file**:

```
family <TAB> file <TAB> sha256 <LF>
```

lines sorted **ordinally** as whole lines, the concatenation encoded UTF-8 without a BOM, then a
single SHA-256, lower-case hex. Every part of that is a decision against a way the value could
drift: a tab because a family name may contain spaces, LF so the value does not depend on which OS
produced it, ordinal because a culture-aware sort differs between a Windows box and the Linux
runner, and one line per file because a file's own SHA-256 already subsumes every face inside a
collection. `hash-list --profile` takes it from the lock; `hash-list --dir` takes it from a
directory — the rig's own installed set has no lock, so its list is what it has. Both agree for a
verified profile; `FontListHashTests` asserts that they do.

## Materialising a profile

**`ofl-only`** — fetched against the lock. This is the only thing in the repository that downloads a
font, it is opt-in, and nothing in a gate calls it: a verifier that could fetch what it was missing
would verify nothing.

```bash
pwsh -File tools/font-profiles/fetch.ps1 -ProfileName ofl-only
```

It reads `sources.lock.json` for where each file comes from, checks every byte against
`fonts.lock.json` before placing it, copies the governing OFL texts in beside the faces, swaps the
finished set into `fonts/ofl-only/` only once all 32 files have verified, and then re-runs
`verify` over the result. Downloads are cached under `fonts/.cache`; a second run re-checks every
hash and downloads nothing. `-Force` re-downloads anyway.

**`ms-fonts`** — recorded on the rig, then bound. The faces never enter this repository.

```powershell
# 1. On the licensed Windows rig, at commissioning (FS-13 §2.1):
dotnet run --project tools/font-profiles -- record --profile ms-fonts `
    --from "$env:LOCALAPPDATA\Microsoft\Windows\Fonts" --from "$env:WINDIR\Fonts"
# -> writes spec/font-profiles/ms-fonts/fonts.lock.json, state "locked". Commit it, and copy the
#    printed fontListHash into the machine's row in docs/ops/oracle-rig.md.

# 2. On any machine that carries the same installs, before a run:
dotnet run --project tools/font-profiles -- bind --profile ms-fonts `
    --from "$env:LOCALAPPDATA\Microsoft\Windows\Fonts" --from "$env:WINDIR\Fonts"
dotnet run --project tools/font-profiles -- verify --profile ms-fonts
```

The per-user directory is passed first deliberately: on Windows a per-user install shadows a
machine-wide one, and which of the two a run used has to be the operator's decision.

Until step 1 has happened on a real machine, `spec/font-profiles/ms-fonts/fonts.lock.json` stays
committed as `"state": "unregistered"` with an empty `fonts` array. That is not a placeholder to be
filled in with plausible values — a fabricated hash would be indistinguishable from a measured one,
and the lock exists precisely so that a font set nobody checked cannot produce a score.

## What this tool does not do

No network (that is `fetch.ps1`), no clock, no randomness, no `Process.Start`. Not under `src/`, so
the RENDLIO001-005 analyzers do not see it; it behaves as if they did. It does not run the engine
and it does not read a workbook: which profile a scoring run selects, and what that makes the
engine's command line, is `tests/Rendlio.Harness.Cli/CandidateRender.cs`.
