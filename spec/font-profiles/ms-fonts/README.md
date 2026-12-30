# `ms-fonts` — the Windows-user candidate profile (FS-13 §2.5)

Mirrors a Windows user with the Office fonts installed. Runs on the Windows CI runner and on the
rig. Required families, verbatim from §2.5:

| Family | Typical file names on Windows |
|---|---|
| Aptos | `30153066857.ttf`, `32483553004.ttf`, `26395700251.ttf`, `26205970649.ttf`: Office downloads it and names the files by numbers |
| Arial | `arial.ttf`, `arialbd.ttf`, `ariali.ttf`, `arialbi.ttf` |
| Calibri | `calibri.ttf`, `calibrib.ttf`, `calibrii.ttf`, `calibriz.ttf` |
| Cambria | `cambria.ttc`, `cambriab.ttf`, `cambriai.ttf`, `cambriaz.ttf` |
| Segoe UI | `segoeui.ttf`, `segoeuib.ttf`, `segoeuii.ttf`, `segoeuiz.ttf` |
| Times New Roman | `times.ttf`, `timesbd.ttf`, `timesi.ttf`, `timesbi.ttf` |

The file names are what to expect, not what is asserted: the recorder selects by the family each
file *declares* in its OpenType `name` table (ID 16, else ID 1 — FS-06 §1). So the lock holds more than
the four faces the table names: `seguisb.ttf` declares ID 1 "Segoe UI Semibold" and ID 16 "Segoe UI",
and `ARIALN.TTF` declares "Arial Narrow" and "Arial", and ID 16 is read first. ID 16 is the family the
engine matches a workbook's request against. Whatever the recorder finds is what the lock records, and
the lock is not hand-edited afterwards.

## No Microsoft font binary is ever committed here

Not one, under any circumstance. These faces ship with Windows and Office under a licence that
permits neither redistribution nor vendoring, and they are already installed on the licensed rig
(FS-13 §2.1). What this directory carries is the **record**: file names, sizes and SHA-256s measured
on that machine.

## State: `locked`

Recorded on 2026-12-30 on the rig of FS-13 §2.1 (`docs/ops/oracle-rig.md` §1), the computer whose Excel
prints the PDFs the engine is measured against: 39 files, all six families, `fontListHash`
`0895639f91c34a1feba4cca12da78c9f79cae362f0047c8cd05965a17edd72e2`. Bound and verified there the same
day.

**Aptos is where the first attempt stopped.** On 2026-11-25 the rig had no file of it, and the command
refused with `FNT007`. Aptos is not in the Windows font folder on the rig of today either. Office
downloads it when a workbook asks for it and keeps it in its own folder, one file for each of the four
styles, version 2.01. So that folder is a third one to record from. It is Office's cache: when Office
replaces a file there, `bind` says so (`FNT004` or `FNT005`), and the profile is recorded again.

A clone holds none of these fonts. Until they are bound, a run under the profile is `FNT001`, harness
exit 2.

## Recording (the step the rig runbook references)

On the rig, in the run profile, with the machine in the state a run will use:

```powershell
dotnet run --project tools/font-profiles -- record --profile ms-fonts `
    --from "$env:LOCALAPPDATA\Microsoft\Windows\Fonts" --from "$env:WINDIR\Fonts" `
    --from "$env:LOCALAPPDATA\Microsoft\FontCache\4\CloudFonts\Aptos"
```

The per-user directory goes first: a per-user install shadows a machine-wide one on Windows, and
which of the two a run used has to be the operator's decision rather than the filesystem's. The
command refuses to write anything if the machine is missing a family the profile requires — a rig
short of half of §2.5's set would substitute for those families in every score, and the substitution
would be read as an engine result.

Then:

1. Commit the rewritten `fonts.lock.json` (this file's sibling). The diff IS the registration.
2. Write the date and the `fontListHash` the command printed into the section above. It is not the
   font-list hash of `docs/ops/oracle-rig.md` §1, which is over the machine's whole font directory.
3. Before each run, materialise and check the closed set:

```powershell
dotnet run --project tools/font-profiles -- bind --profile ms-fonts `
    --from "$env:LOCALAPPDATA\Microsoft\Windows\Fonts" --from "$env:WINDIR\Fonts" `
    --from "$env:LOCALAPPDATA\Microsoft\FontCache\4\CloudFonts\Aptos"
dotnet run --project tools/font-profiles -- verify --profile ms-fonts
```

A Windows or Office update that moves a face is a `FNT005` at that point, not a silent change in
what the scoreboard is measuring. Re-record deliberately, as a commit, the same way an oracle
re-baseline moves a pin (§2.4).
