# `ms-fonts` — the Windows-user candidate profile (FS-13 §2.5)

Mirrors a Windows user with the Office fonts installed. Runs on the Windows CI runner and on the
rig. Required families, verbatim from §2.5:

| Family | Typical file names on Windows |
|---|---|
| Aptos | `Aptos.ttf`, `Aptos-Bold.ttf`, `Aptos-Italic.ttf`, `Aptos-BoldItalic.ttf` |
| Arial | `arial.ttf`, `arialbd.ttf`, `ariali.ttf`, `arialbi.ttf` |
| Calibri | `calibri.ttf`, `calibrib.ttf`, `calibrii.ttf`, `calibriz.ttf` |
| Cambria | `cambria.ttc`, `cambriab.ttf`, `cambriai.ttf`, `cambriaz.ttf` |
| Segoe UI | `segoeui.ttf`, `segoeuib.ttf`, `segoeuii.ttf`, `segoeuiz.ttf` |
| Times New Roman | `times.ttf`, `timesbd.ttf`, `timesi.ttf`, `timesbi.ttf` |

The file names are what to expect, not what is asserted: the recorder selects by the family each
file *declares* in its OpenType `name` table (ID 16, else ID 1 — FS-06 §1). The two faces that show
what that means point opposite ways. `ARIALN.TTF` declares Arial Narrow, which §2.5 does not ask
for, so it is left out however much the file name looks like Arial's. `seguisb.ttf` declares ID 1
"Segoe UI Semibold" and ID 16 "Segoe UI", and ID 16 is read first — so **expect it in the lock,
recorded under Segoe UI**, alongside the four faces the table above names. That is the rule working
rather than misfiring: ID 16 is the family the engine matches a workbook's request against. Whatever
the recorder finds is what the lock records, and the lock is not hand-edited afterwards.

## No Microsoft font binary is ever committed here

Not one, under any circumstance. These faces ship with Windows and Office under a licence that
permits neither redistribution nor vendoring, and they are already installed on the licensed rig
(FS-13 §2.1). What this directory carries is the **record**: file names, sizes and SHA-256s measured
on that machine.

## State: `unregistered`

`fonts.lock.json` is committed with `"state": "unregistered"` and an empty `fonts` array, and stays
that way until the rig registration of FS-13 §2.1 has actually happened. That is the honest state,
not a placeholder: a hash written now would be a fabrication, and a fabricated hash is
indistinguishable from a measured one to everything downstream. Every attempt to verify or score
under an unregistered profile is `FNT003`, harness exit 2.

**Attempted on the commissioned rig, 2026-11-25 (RE-1143), and refused — so the state stands.**
The rig of FS-13 §2.1 was registered that day (`docs/ops/oracle-rig.md` §1) and the `record`
command below was run on it, from both directories, in the documented order. It exited 2 with:

```
font-profiles: skipped mstmc.ttf (the table directory runs past the end of the file)
FNT007: profile 'ms-fonts' requires family 'Aptos' and no locked file provides it
```

**`Aptos` is not installed on that machine** — no file in either font directory, no entry under
either `Fonts` registry key, nothing in Office's private font area. It is the Microsoft 365 default
face, so its absence is a real gap in the rig's set rather than a quirk of this profile's family
list, and the command refusing to write is the behaviour described below working exactly as
intended.

Two things were learned in passing and are recorded rather than acted on here. `mstmc.ttf` in the
machine-wide directory is unreadable to the table parser and is skipped, which is a warning and not
a refusal. And the per-user directory holds exactly one file, `Chococooky.ttf`, which is not part of
a stock Windows 11 + Office install — §2 rule 9 of the rig runbook asks for a stock set audited
against a clean install of both, so that file is a drift to resolve before this profile is locked.
Neither affects `docs/ops/oracle-rig.md` §1's registered `fontListHash`, which is taken over the
machine-wide directory alone.

## Commissioning (the step the rig runbook references)

On the rig, in the run profile, with the machine in the state a run will use:

```powershell
dotnet run --project tools/font-profiles -- record --profile ms-fonts `
    --from "$env:LOCALAPPDATA\Microsoft\Windows\Fonts" --from "$env:WINDIR\Fonts"
```

The per-user directory goes first: a per-user install shadows a machine-wide one on Windows, and
which of the two a run used has to be the operator's decision rather than the filesystem's. The
command refuses to write anything if the machine is missing a family the profile requires — a rig
short of half of §2.5's set would substitute for those families in every score, and the substitution
would be read as an engine result.

Then:

1. Commit the rewritten `fonts.lock.json` (this file's sibling). The diff IS the registration.
2. Copy the `fontListHash` the command printed into the machine's row in `docs/ops/oracle-rig.md`,
   alongside its name, Windows build, Excel build + channel, operator and date. FS-13 §2.1 requires
   that row and §2.2's `oracle.json` sidecars cross-check against it.
3. Before each run, materialise and check the closed set:

```powershell
dotnet run --project tools/font-profiles -- bind --profile ms-fonts `
    --from "$env:LOCALAPPDATA\Microsoft\Windows\Fonts" --from "$env:WINDIR\Fonts"
dotnet run --project tools/font-profiles -- verify --profile ms-fonts
```

A Windows or Office update that moves a face is a `FNT005` at that point, not a silent change in
what the scoreboard is measuring. Re-record deliberately, as a commit, the same way an oracle
re-baseline moves a pin (§2.4).
