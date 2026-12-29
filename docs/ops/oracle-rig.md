# Oracle rig — registration record and runbook

The Excel oracle rig is the licensed desktop Excel that produces the ground-truth PDFs every
Rendlio Sheets score is measured against (FS-13 §2). This file is the two things FS-13 §2.1 asks
this path to hold: the **registration record** for the machine actually running the rig, and the
**runbook** for commissioning and operating it.

It was written to be filled in rather than read as already true, and every value in §1 below was
filled from the machine it registers — none was copied from a probe run on some other machine, and
the two digests and ten of the twelve regional values were taken with `oracle-runner rig-state`
rather than by hand (§3 items 6, 7 and 7a); the other two regional values are read from the
registry directly, because that reader does not print them, and their rows say so.

**Status: registered 2026-11-27, not qualified.** The rig is the operator's own Windows 11
workstation, `DEV-PC` — see the workstation ruling in §1. §1 is complete, the build is
pinned (FS-13 §2.3), and `oracle.json` sidecars now have something to cross-check against.
**Registered is not qualified**, in §3's own words: the 72-hour soak (§4) has not been run, in-app
update suppression (§2 rule 7) has not been applied, the ja-JP proofing pack is not installed (§3
item 5), the `ms-fonts` profile could not be locked because the machine has no `Aptos`
(`spec/font-profiles/ms-fonts/README.md`), and profile isolation (§2 rule 4) is met by an exclusive
lock rather than by a separate profile.
Every one of those is recorded where it belongs rather than waived, and the five unticked boxes in
§3 are the list.

**§1 gained twelve rows for the machine's regional settings: ten on 2026-11-27 (RE-1145), two more
on 2026-11-28 (RE-1154).** FS-13 §2.1 registers what identifies a baseline, and the rig's date,
time, list and currency patterns do — FS-02 §16.3 composes eleven built-in number-format ids out
of them. Ten of them are read by the same `rig-state` reader the two digests come from and copied
into every `oracle.json` sidecar, so the registration and the baselines cannot disagree except by
a real change to the machine. All twelve values were read off the machine on 2026-11-28 — the ten
with that reader (§3 item 7a), and `sTimeFormat` and the locale name from the registry directly,
because `rig-state` does not print those two. Nothing about the rows already here moves.

**§1 gained a thirteenth row on 2026-11-28 (RE-1159): the display's resolution and scaling.** It
belongs with the twelve above for the same reason they do — it is an input Excel composes stored
numbers out of, not a property of the hardware that happens to be true. Excel measures text against
the display in whole *device* pixels and writes the result into the file, so this machine's 168 dpi
is why a Calibri 11 Normal stores `defaultRowHeight="14.6"` here and 15 on a 100 %-scaled box, and
why FS-03 OPEN-3 and FS-06 OPEN-2 (a) are the two rows this rig cannot close. Read from a DPI-aware
context; the row says why. Nothing about the rows already here moves.

**The rig moved to another computer of the same operator on 2026-12-29 (RE-1436).** Both go by the
name `DEV-PC` in everything that is published; a computer's own network name stays on the computer
(`oracle.machine` in `spec/harness-config.yaml`). Every row of §1 that differs was read again there the
same day: Windows and Excel build, font list, date and time patterns, installed languages. The resolved
palette, the theme, the display (168 dpi, 3840 × 2160) and the other regional values are the same. The
second computer is set to the plain United States formats, which the engine's `en-US` default matches
without a profile.

Three settings of a computer reach into Excel's PDF and are not rows of §1, because the export now
decides two of them itself (FS-13 §2.2 rules 4 and 5): **the paper in the default printer**, which is A4
here and would have been the paper of every sheet that names none, and **today's date**. The third is
left as it is and stated: Windows hides file extensions on this computer, so Excel prints `workbook`
where a header asks for the file name and the engine prints `workbook.xlsx`. Six of the 360 public
files do.

**Two of §1's rows were RE-READ on 2026-12-03 (RE-1341), and they are the first rows of this record
ever to change: the Excel build and the font-list hash.** The machine drifted off both — Current
Channel published `16.0.20326.20144` four days after commissioning and the rig took it, because
neither of §2 rule 7's update-suppression mechanisms is in force (§3 item 2, still unticked), and
the font directory's hash moved for a reason that is **not established**. Both were reported by
RE-922 on 2026-12-02 (the unpublished oracle-probe record FS-02-S18-battery §8.3) and deliberately not
edited there, because moving the build pin is FS-13 §2.4 and re-reading a §1 row is §3's
registration procedure. This is that change: the build row and the font-list-hash row carry
readings taken on 2026-12-03 with the same readers §1 was filled from, the pin moved to
`16.0.20326.20144-CC` under [`rebaseline-log.md`](rebaseline-log.md) `RB-0002`, and §7.4 records the
re-taken smoke that proves the new pin exports. **Nothing about the other rows moves** — the
palette hash and all ten `rig-state` regional values were re-read in the same pass and every one of
them agrees with what is already written here. The drift itself is not fixed by this change and
will recur: §3 item 2 is the operator's act and stays unticked.

## 0. Precedence

Three documents describe this rig and they are not peers:

| Document | Role |
|---|---|
| **FS-13 §2** | The **requirement**. Normative. |
| `ORACLE-RIG-TASKLIST.md` (ops repo) | The **procedure** — the click-by-click commissioning steps. |
| This file | The **record** — what was actually registered, plus the runbook rules that belong with the record. |

Where the procedure and the requirement disagree, **FS-13 §2.1 wins** — that section says so in
terms, and the carve-out under which the tasklist temporarily won expired when the RE-493 amendment
landed on 2026-10-07. So the tasklist is linked from here, never duplicated into here: a second copy
of a procedure is a second thing to keep true, and the one that drifts is always the copy.

Moving the rig — to another machine, another Windows version, another theme — is an amendment to
FS-13 §2.1 (and, for the theme and the Windows version, to FS-01 §6.7.2 with it), not an edit to
this file.

## 1. Registration record (FS-13 §2.1)

FS-13 §2.1 registers the machine, not a licence assignment: the licence is the operator's own
existing Microsoft 365 / Office licence on their own machine, and there is nothing to provision,
buy or assign. What has to be written down is what identifies a baseline.

**The same machine and licence cover Word and PowerPoint** for the later sibling-engine oracles, so
this record is registering one machine for a family rather than one machine for Excel. That is why
the account the Office install is signed in under is a registered field: with no per-machine licence
assignment to make, the signed-in account is the only thing that says *which* licence the install is
running under, and a sibling oracle commissioned later has to be able to check it is the same one.

**The workstation ruling (2026-11-27, RE-1143).** FS-13 §2.1 asks for "one dedicated local
Windows 11 machine — at minimum a dedicated Windows profile that nobody touches while a run
executes". The registered rig is **the operator's own workstation and their own profile**, which is
also the machine every automated change on this project is built and tested on. That is an operator
decision, recorded here rather than argued: the alternative was a rig that stayed uncommissioned,
and an uncommissioned rig is why every Excel observation in this repository had to be labelled a
dev-box reading.

What replaces the dedicated profile is exclusion in time rather than in space — everything that
drives Excel on this machine takes the exclusive lock `excel-oracle-rig` first, so at most one such
run holds the machine at a time. That serves §2 rule 4's *purpose*, which is that nothing else
drives Excel while a run executes; it does not meet its letter, because the profile is the
operator's and they use it for other things. §3 items 1 and 2 are unticked for exactly that reason,
and they stay unticked until either a dedicated profile exists or FS-13 §2.1 is amended to say the
lock is enough. Moving the rig off this workstation is still an amendment to FS-13 §2.1, not an
edit here.

| Field | Value | Why it is registered |
|---|---|---|
| Machine name | DEV-PC | The `machine` field of every `oracle.json` sidecar (FS-13 §2.2) is checked against this. |
| Windows edition + build | Windows 11 Pro, 26H2, OS build 26300.10251 | FS-01 §6.7.2 pins 14 `a:sysClr` constants to the **Windows 11** palette on the strength of what this rig runs. A rig on another Windows version invalidates those baselines silently. |
| Desktop theme | Windows 11 light, AppsUseLightTheme = 1, high contrast off | Must read `Windows 11 light, AppsUseLightTheme = 1, high contrast off`. See §2, rule 8 — this is the other half of the `sysClr` pin and it is as load-bearing as the Windows version. |
| Excel build + channel | 16.0.20625.20254-CC | Format is FS-13 §2.3's `<build>-<channelCode>`, e.g. `16.0.19029.20144-MEC`. This names the baseline tree `oracle/<build>-<channelCode>/`, and scoring against any other build is **HRN003**. **Re-read 2026-12-29 (RE-1436)**, on another computer; `16.0.20326.20144-CC` from 2026-12-03, moved with [`rebaseline-log.md`](rebaseline-log.md) `RB-0003`. Click-to-Run `VersionToReport` and the COM `Application.Version`/`Application.Build` pair agree, and the runner compares the two before every export. |
| Update channel, in full | Current Channel, code `CC`. **NEITHER update-suppression mechanism is in force, as of 2026-12-29** — see §3 item 2 and §5.1. **The build above is expected to drift again**: an export then names the new build and goes into a tree of its own, and the pin moves with an entry in the log. | The channel name spelled out beside its code, so the code is legible without a lookup. See §5 for how the channel is chosen. Note beside it which mechanism holds updates off (§2, rule 7) — in-app Update Options, or an ODT install pinned by `Version=` — because the two fail differently and the next operator has to know which one to re-check. |
| Display resolution + scaling | **168 × 168 dpi** (175 % scaling), 3840 × 2160 px, single display | **Excel measures text against the display, in whole device pixels, and stores the result in the file.** So the dpi a workbook was authored at is an input to its row heights and to its column widths, and two rigs agreeing on every other row above still write different numbers for the same cell. Measured on RE-479 (FS-06 OPEN-2's record) and again on FS-03 OPEN-1's: a 168-dpi box stores `defaultRowHeight="14.6"` for a Calibri 11 Normal where a 96-dpi one stores 15, and reads that font's MDW as 13 px where FS-03 §2.1 defines it as 7. It is registered as a field rather than left as a property of the hardware because **it is why FS-03 OPEN-3 and FS-06 OPEN-2 (a) cannot be closed on this rig**, and a later reader has to be able to see that from the record instead of re-deriving it. Read from a **DPI-aware** context — `GetDeviceCaps(LOGPIXELSY)` after `SetProcessDPIAware`; PowerShell is DPI-unaware and its own reading answers a virtualised 96 on any scaled display, which is the reading that would make a probe here look like it ran at 100 %. Changing the scaling is a re-baseline of every stored-geometry reading taken on this machine, on the same terms as §2 rule 8's theme. |
| Font directory | `C:\WINDOWS\Fonts` | Which directory the row below was taken over — the `fontDirectory` line of `oracle-runner rig-state`. Normally `C:\WINDOWS\Fonts`. A hash with no directory beside it cannot be re-taken. |
| Font-list hash | `85e5ac7142e5fa384a5719e0402afec3dc3b98539f7267741b8fc4307a252f76` | FS-13 §2.5 hashes the installed font list into each `oracle.json`. The oracle is always desktop Excel with the stock Microsoft font set; the hash is what makes a font install a detectable event rather than a silent re-baseline. See §2, rule 9 — this row is the record that rule re-verifies against. **Filled from `oracle-runner rig-state`, never by hand** — §3 item 6. **Re-read 2026-12-29 (RE-1436)**, on another computer; `0dc192cf985406c47917e78c3db8e74118590fa8a994cf0bdd1c9ee7e829c1b9` was the first computer's on 2026-12-03 and `5051324049869647df51fd888d8f80f645ebce2d67635180fab29da81a12e1ad` on 2026-11-27. |
| Resolved system palette hash | `ef9ade79d0d1f2acac62f2c176c6817f847f64c2d248bcdb18b7f981fd6fff28` | The 14 `sysClr` values as the live OS resolves them, hashed. Recorded by the export runner (FS-13 §2.1, §2.2); this row is where the registered value lives so a sidecar has something to disagree with. **Filled from the same `rig-state` output** — §3 item 7. |
| Regional — short date | `M/d/yyyy` | `sShortDate`. FS-02 §16.3 composes built-in number-format ids 14–17 out of the machine's date patterns, so two rigs agreeing on build, fonts and theme still export different digits for the same cell. Every `oracle.json` sidecar carries the whole block (FS-13 §2.2 rule 3, v2) and this row is what it is checked against. **Filled from `oracle-runner rig-state`, never by hand** — §3 item 7a. |
| Regional — long date | `dddd, MMMM d, yyyy` | `sLongDate`. Same reason, ids 14–17. |
| Regional — short time | `h:mm tt` | `sShortTime`. Ids 20–22. |
| Regional — date separator | `/` | `sDate`. |
| Regional — time separator | `:` | `sTime`. |
| Regional — list separator | `,` | `sList`. |
| Regional — currency symbol | `$` | `sCurrency`. FS-02 §16.3 composes ids 5–8, 42 and 44 out of the machine's currency. |
| Regional — decimal separator | `.` | `sDecimal`. |
| Regional — digit-group separator | `,` | `sThousand`. |
| Regional — locale id | `00000409` | `Locale`, eight hex digits as the registry holds it. The one row of the block a reader can look up; the other nine are what Excel actually composed from, which is why they are registered as values rather than derived from this one. |
| Regional — time format | `h:mm:ss tt` | `sTimeFormat` — the long-time pattern, which none of the ten rows above carries. FS-02 §16.4 reads the machine's time pattern and separator when it composes built-in `numFmtId`s 20–22, so it is an input to every oracle PDF with a clock in it. **Not printed by `oracle-runner rig-state`** — read from `HKCU\Control Panel\International` directly; see the provenance note below this table. |
| Regional — locale name | `en-US` (LCID 1033) | `Get-Culture` — the locale's BCP-47 name, beside the eight hex digits of the `Regional — locale id` row above. The two are read by different means and say the same thing, so each is a check on the other, and a reader gets the tag without a lookup. **Not printed by `oracle-runner rig-state`** — read with `Get-Culture` on the machine. |
| Office display languages / proofing packs | UI en-US. Resource cultures installed: en-US, es-ES, fr-FR. **ja-JP is NOT installed** — §3 item 5. | The locales the rig can export under. See §3, item 5. |
| Office signed-in account | `<maintainer account>` (kept out of this public record) — Microsoft 365 Business, product `O365BusinessRetail` | FS-13 §2.1 registers the named account the Office install is signed in under. There is no licence assignment to make or record, so this is the only thing that identifies the licence a baseline was produced under — and the same account covers the Word and PowerPoint oracles that come later. See §3, item 8. |
| Operator | Dimitrie Vatra | The person accountable for the machine. A name, not contact details — nothing here needs more. |
| Registered on | 2026-11-27; the second computer 2026-12-29 | ISO date. |

Filled at commissioning in one commit, with the §3 checklist worked in the same pass. A half-filled
record is worse than an empty one: it reads as a commissioned rig — so every row above carries a
reading taken on this machine: the twelve commissioning rows on 2026-11-27; the twelve
`Regional —` rows on 2026-11-28, ten of them on the day the `rig-state` output that prints them
was taken (§3 item 7a) and the other two read from the registry the same day; and the
`Display resolution + scaling` row on 2026-11-28, read from a DPI-aware context — the call is in
the row, and a DPI-unaware reading answers a virtualised 96 on any scaled display; and the
`Excel build + channel` and `Font-list hash` rows **re-read on 2026-12-03** (RE-1341), the first
from the Click-to-Run registry and `EXCEL.EXE`'s own file version, the second from
`oracle-runner rig-state` — the same two readers those rows were filled from at commissioning, and
both cross-checked a third time by the §7.4 export, whose sidecar carries the same two values. Every
row of §1 is accounted for here, so a row added without a clause in this sentence is a row the
record has stopped vouching for. The five §3 items that could not be completed are unticked and say
why rather than being left to look done. A row added after commissioning is registered on the same
terms as the rest — read off the machine in front of you, dated, and re-takeable — or it is not
added. **A row RE-read is registered on those terms too, and carries both readings**: the value it
holds and the value it held, so that a reader meeting a baseline produced under the old one can
tell which machine state it came from.

**What changed in the font directory: not established, and not guessed.** The font-list hash moved
between 2026-11-27 and 2026-12-02 (first read by RE-922, the unpublished oracle-probe record FS-02-S18-battery
§8.3, and re-read unchanged at the new value on 2026-12-03), so the machine's font set changed —
which is the detectable event §2 rule 9 exists for, working. What it does not say is *what* changed,
and four things have been ruled out rather than one thing established. The **form** of the digest has
not moved: `tools/font-profiles/FontListHash.cs` and `tests/Rendlio.Harness.Cli/OracleHashes.cs` were
both last changed on 2026-10-27, before commissioning. Two independent readers agree on the new value
— `oracle-runner rig-state` and `font-profiles hash-list --dir C:\WINDOWS\Fonts`. **No file was added
or modified**: of the 802 entries in `C:\WINDOWS\Fonts` (hidden and system included), not one carries
a `LastWriteTime` or a `CreationTime` on or after 2026-11-27; the two newest of either are
`seguiemj.ttf` and `SegoeIcons.ttf`, both 2026-11-22. And it is not an `Aptos` install — that family,
whose absence is why `ms-fonts` is unregistered, is still absent. A **removal** is the one shape that
would leave no timestamp behind, and it is named here as the shape that has not been excluded rather
than as what happened. It cannot be settled from this machine as it stands, because what this record
registers is a *hash* and not a list, so there is no prior list to diff against — a gap worth closing
before the next drift, and tracked as its own change rather than invented here.

**Where each value came from.** Machine name, font directory and the two digests: `oracle-runner
rig-state`. The twelve regional values: ten from the same `rig-state`, reading
`HKCU\Control Panel\International`; the other two — `sTimeFormat` and the locale name — from
`Get-ItemProperty 'HKCU:\Control Panel\International'` and `Get-Culture` on the machine, on the
date their rows state, because `rig-state` does not print those two yet. All twelve describe the
*user* locale of the interactive session an export runs in, which is what Excel composes FS-02
§16.3's ids out of, and not the system default or a managed culture. The two read by hand carry a
second, independent reading the way the Excel build does: the FS-01 OPEN-4 probe recorded `en-US`,
`dd/MM/yyyy`, `HH:mm`, `HH:mm:ss` and `$` on 2026-11-27 from a committed driver
(the unpublished oracle-probe record FS-01-open-4-10 §1.1), and both agree with it a day later. When
the runner learns to print them, those two rows are re-taken from its output the way the two hash
rows are, and the two readings are compared rather than one silently replacing the other. Windows
edition and build: `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion`
(`DisplayVersion`, `CurrentBuild`, `UBR`) with the edition from `Win32_OperatingSystem.Caption` —
that registry key's own `ProductName` still reads "Windows 10 Pro" on Windows 11 and is not the
reading. Theme: `AppsUseLightTheme` read back from the registry path §2 rule 8 names, with high
contrast confirmed off through `SystemInformation.HighContrast`. Excel build: `VersionToReport`
under `HKLM\SOFTWARE\Microsoft\Office\ClickToRun\Configuration`, which the runner cross-checked
against `Application.Version` + `Application.Build` over COM before it exported anything (FS-13
§2.2 rule 3), and which `EXCEL.EXE`'s own file version matches. Channel: the same key's
`AudienceData`, `Production::CC`. Languages: the resource-culture directories under
`Office16\` (1031, 1033, 1036, 1040, 1048, 3082), with the UI tag from
`HKCU\Software\Microsoft\Office\16.0\Common\LanguageResources\UILanguageTag` — the `UILanguageTag`
under the ClickToRun key above is **empty** on this machine, as is the one under that key's
`REGISTRY\MACHINE\...\16.0\Common\LanguageResources`, so `HKCU` is the one that answers.
Signed-in account: the `LicensingNext\LicenseIdToEmailMapping` entry for the CID in
`excel.exe`'s own cached licence data.

## 2. Run profile — the standing rules

These are FS-13 §2.1's requirements restated in the order an operator meets them. They are not
advice; a run that breaks one of them produces artefacts that must be discarded rather than scored.
No rule states its requirement **twice**: a heading either names what the body then states, or
states it and lets the body explain why. The same requirement worded in both places is a
requirement an edit to one copy leaves standing in the other, which is how rule 8's registry value
shipped corrupted under a green assertion once already.

1. **A permanently logged-in interactive desktop session, and the run happens in it.** Microsoft
   supports Excel COM automation in interactive user sessions only. A service account, a scheduled
   task running without a desktop, or a headless session is outside that support regardless of how
   the machine is configured, so whatever it produces is not an oracle artefact. The session
   existing is not enough: the runner executes inside that session, not beside it from a service
   or a remote shell that happens to leave a desktop logged in somewhere.
2. **Screen lock disabled, sleep disabled.** Excel COM dies on lock and on sleep. This includes the
   screen saver's "on resume, display logon screen", the lock-on-idle policy, and both the AC and
   battery sleep timers.
3. **Nothing steals focus during a run. Hands off the machine while a run executes.** Excel COM
   dies on focus-stealing too. Notifications, update prompts, another application launching into
   the foreground — all of it is a failed run. What the failure looks like is not recorded
   anywhere, so do not go looking for a particular shape: treat a run the machine was touched
   during as discarded, whatever it left behind.
4. **Profile isolation.** The run profile's only jobs are Excel, the export runner and the artefact
   uploads. Nothing else is installed in it, and the machine is not used for anything else while a
   run executes. Isolation here is a property of the profile, not of a network boundary.
5. **BitLocker on.** The confidential corpus (FS-13 §1.6) touches this disk, and corpus files are
   the only user data the rig handles.
6. **No cloud-sync client over the corpus or oracle working directories.** OneDrive, Dropbox,
   Google Drive, or any other sync agent — none of them may see those paths. This is the same
   confidentiality requirement as BitLocker, in the direction encryption does not cover.
7. **Updates disabled in-app at a recorded build, channel pinned.** FS-13 §2.1 names the
   mechanism, so this is a setting to apply rather than an intention to hold: Excel → Account →
   Update Options → Disable Updates, or an Office Deployment Tool install pinned by `Version=`.
   Record which of the two was used in §1, beside the channel. A build move is deliberate, never
   silent, and is applied only through the FS-13 §2.4 re-baseline procedure. See §5.
8. **Theme pinned: Windows 11 light, high contrast off.**
   `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme = 1`.
   Excel resolves `a:sysClr` from the live OS palette at export time, so the desktop theme is an
   input to every baseline that touches a theme colour. FS-01 §6.7.2's 14 `sysClr` constants were
   read on this palette and on no other — the probe run varied neither switch, so what a re-themed
   rig resolves is unmeasured in both directions, and high contrast is a separate OS setting from
   the light/dark switch. The pin is therefore the whole theme state the constants were read on,
   not the one switch someone reasoned was the operative one. Switching theme and seeing nothing
   change is **not** grounds to relax it: that observation is the measurement FS-13 OPEN-12 asks
   for, it is recorded in §6 step 4, and it settles one switch rather than both.
9. **Stock font set only.** The installed font list is the stock Windows 11 + Office set, audited
   against a clean install of both, hashed, and recorded in §1 — and re-verified against that
   record before every full run. Any drift stops the run. No font is ever installed on this
   machine without a deliberate re-baseline, because FS-13 §2.5's hash is what makes a font
   install a detectable event instead of a silent change of oracle: the substitutions a candidate
   is scored on are measured against what Excel had available, and a face nobody registered moves
   that line without moving the record.
10. **Curated corpus files only.** The rig never opens fuzz, zoo or hostile files — not to
    reproduce a crash, not to check a hunch, not once. This is a different rule from the intake
    screen in FS-13 §1.5, which decides what may enter the corpus: this one is about what this
    machine is ever pointed at, and it holds for a file that already passed intake somewhere else.
    A rig is a licensed Office install with macros force-disabled and nothing between it and the
    bytes, so the one workload it must never carry is the workload written to break a reader.

**Amended 2026-12-02 (RE-1277, on the operator ruling recorded against RE-1156, item 4): rule 10
admits EXACTLY FS-13 §1.8's battery population, and the residual risk is named.** FS-13 §2.1's
isolation bullet and this rule forbid the rig to open zoo files; §1.8's local fidelity battery opens
a screened slice of one. A file reaches the rig from a battery run only if it is **macro-free by
container inspection** (no `xl/vbaProject.bin` entry, decided by §1.8's sniff and recorded in the
run's ledger), only if it is **`ParseOk` under FS-12 §5's default limits** (the same guarded screen
`harness intake` step 2 runs, recorded in the same ledger), and only under **§2.2's pinned
`AutomationSecurity = ForceDisable`**. `oracle-runner battery-export` queues a handle whose ledger
row says anything else for no operator and on no machine.

**The residual risk, in plain words.** Desktop Excel's own file parser is exposed to web-crawled
input on the operator's workstation, and that workstation is also the registered confidential store.
The three conditions reduce what reaches the parser; they do not make Excel's parser safe, and
nothing in this repository can. A malicious file that is macro-free, that this engine's guarded
reader accepts, and that then exploits Excel would be executing on the machine that holds the
confidential corpus, the oracle baselines and the operator's own data. That is the trade the ruling
takes, written here so that a later reader can re-take it rather than rediscover it. FS-13 §2.1
carries the same statement and governs where they differ — this is a runbook and that is the requirement.

**What stays refused:** fuzz corpora, mutation outputs, hostile-file fixtures under
`spec/fixtures/SEC/`, and any file this engine's guarded parse refused. A file the battery screened
out is a file the rig never sees, which is stricter than "curated only" ever was for anything that
did reach it.

Rules 1–3 are why the rig cannot be shared with a machine anyone works on, and rule 4 is why it
cannot be shared with a profile anyone works in. Rules 5 and 6 are why it cannot be a machine that
also holds personal files. Rules 7 to 9 are the three ways the machine can change under a baseline
without anyone touching a workbook — the Excel build, the desktop theme, the font set — and each is
recorded in §1 so a sidecar has something to disagree with. Rule 10 is the one rule about what goes
*in*, and it is absolute: everything else on this list can be re-verified after the fact, and that
one cannot.

## 3. Commissioning checklist

Work top to bottom. Nothing below may be ticked from memory or from another machine's reading.

- [ ] **1. Machine dedicated.** A dedicated Windows 11 machine, or at minimum a dedicated profile
      on one that nobody touches while a run executes (FS-13 §2.1).

      **Not met, and deliberately so.** The registered rig is the operator's own workstation and
      their own profile — the ruling is in §1. The lock described there is what keeps a run alone
      on the machine; it is not a dedicated profile, so this box stays empty.
- [ ] **2. Run profile configured** to all ten rules in §2, each verified on the machine rather
      than assumed from a default.

      **Two of the ten are outstanding**, so this box stays empty. Rule 4 (profile isolation) is
      answered by the §1 lock rather than by a profile. Rule 7 (updates disabled in-app at a
      recorded build) has **not** been applied: the machine is on Current Channel with updates
      live, which is why §1's channel row says so out loud. Neither is waived — what stands in for
      rule 7 meanwhile is that drift is loud rather than silent: the runner reads the build before
      it opens anything and refuses any build that is not the pinned one (HRN003), so an update
      stops exports instead of quietly re-baselining them. Rules 1, 2, 3, 8, 9 and 10 were verified
      on the machine; rules 5 and 6 are the operator's to confirm.

      **This item stopped being theoretical on 2026-12-02, and it is still open.** Current Channel
      published `16.0.20326.20144` and this machine took it four days after commissioning. What
      stands in for rule 7 did exactly what the paragraph above says it would — every
      `oracle-runner export` refused with HRN003 rather than re-baselining quietly — and the cost is
      the rest of the sentence: nothing queued at this rig could be read at all until the pin was
      moved under FS-13 §2.4 (RE-1341, [`rebaseline-log.md`](rebaseline-log.md) `RB-0002`, §1's build
      row, §7.4). **Applying one of the two mechanisms is an operator act on this machine and is not
      something a repository change can do**, so this box stays empty and the drift recurs on
      Microsoft's schedule: each recurrence costs another §2.4 move. `UpdatesEnabled` under
      `HKLM\SOFTWARE\Microsoft\Office\ClickToRun\Configuration` is unset on this install, read
      2026-12-03.
- [x] **3. Theme pinned and read back.** Set light theme, high contrast off, then read
      `AppsUseLightTheme` back from the registry and record the value in §1.

      Read back as `1` from the path §2 rule 8 names, with `SystemUsesLightTheme` also `1`; high
      contrast confirmed off through `SystemInformation.HighContrast`, which reads the live
      accessibility state rather than the stored scheme name.
- [x] **4. Excel build and channel read from the machine.** `Application.Build` cross-checked
      against registry `ProductReleaseIds` / `VersionToReport`, exactly as FS-13 §2.2 rule 3
      requires of every sidecar. Record both in §1 in `<build>-<channelCode>` form.

      COM reported Version `16.0` and Build `20326`; the registry reported `VersionToReport`
      `16.0.20326.20132` for `ProductReleaseIds` `O365BusinessRetail,VisioProRetail`, and
      `EXCEL.EXE`'s own file version is `16.0.20326.20132`. The COM pair is a component-wise prefix
      of the registry reading, which is the agreement rule 3 asks for, so the build recorded is the
      registry's four-component value. Channel `CC` from the same key's `AudienceData`,
      `Production::CC`. Recorded as `16.0.20326.20132-CC`. None of this was done by hand: it is
      what the runner performs before every run, and it is the reason the first export could be
      attributed to a build at all.

      **The build in that last sentence is the 2026-11-27 one and §1's row has since moved.** This
      item stays ticked — it records that the reading was taken from the machine by the means rule 3
      requires, which is what the box is about, and the same means re-took it on 2026-12-03
      (`16.0.20326.20144`, channel unchanged at `CC`). Item 2 above is the box the drift belongs to.
- [ ] **5. Office language and proofing packs installed for every locale the corpus exports
      under** — at minimum **ja-JP**, because FS-01 OPEN-37's discovery task ("save probe fixtures
      under en-US, de-DE and ja-JP Excel and harvest the effective codes from rendered output")
      runs on this rig. A missing pack is a commissioning blocker, not a run-time fallback: an
      export attempted under a locale Excel cannot display is not a CJK reading, it is a reading of
      whatever Excel substituted.

      **The id this item cites moved on 2026-10-27, and the reason is worth one line.** RE-34 ran
      the OPEN-4 probe on a box with en-US and de-DE but no ja-JP, and resolved everything that
      did not need one. What it could not reach — the CJK ids under a CJK locale — was split into
      **OPEN-37**, so this item is a precondition for that row now rather than for OPEN-4. The
      requirement is unchanged and the reason it is a blocker is unchanged; only the row carrying
      the unrun half is new.

      **Read on the machine, 2026-11-27: ja-JP is not installed, so this box stays empty.** The
      resource cultures present under `Office16\` are 1031 de-DE, 1033 en-US, 1036 fr-FR,
      1040 it-IT, 1048 ro-RO and 3082 es-ES; 1041 is absent, and no proofing directory carries it.
      The UI language in force is en-US. Until the pack is installed, **FS-01 OPEN-37's exports are
      not runnable on this rig** — an export attempted under ja-JP here would be a reading of
      whatever Excel substituted, which is what this item exists to forbid. Every locale the nine
      committed probe inputs use is covered.
- [x] **6. Font list captured and hashed** (FS-13 §2.5), recorded in §1. Run
      `dotnet run --project tests/Rendlio.Harness.OracleRunner -- rig-state` and copy the
      `fontListHash` line. **Do not compute this by hand or with another tool.** §7.2 step 4 has you
      compare this value against the one in a sidecar and treat a disagreement as a machine change;
      a digest taken any other way disagrees for a reason that is not a machine change, and sends
      you hunting one that never happened. `rig-state` needs no Excel and no pinned build, which is
      why it can run at this point in the list.

      **Re-taken 2026-12-03 (RE-1341), from the same reader, and §1's row moved.** The disagreement
      this item's own warning describes is exactly what happened — and it was a real machine change
      rather than a second tool: two independent readers agree on the new value, and §7.4's sidecar,
      written by the export path, carries it as well. *What* changed in the directory is not
      established; the note under §1's table records what was ruled out.
- [x] **7. Resolved system palette captured and hashed**, recorded in §1 — the
      `resolvedPaletteHash` line of the same `rig-state` output, and the same rule about not
      computing it another way. Record the `machine` and `fontDirectory` lines in §1 too: they say
      which machine and which directory the two digests were taken on.
- [x] **7a. Regional settings captured**, recorded in ten of §1's twelve `Regional —` rows — the
      `regional.*` lines of the same `rig-state` output, and the same rule about not reading them
      another way. They come from `HKCU\Control Panel\International`, which is the *user* locale of
      the interactive session the export runs in; a value read from a managed culture, from the
      system default, or from another profile on the same machine is a reading of something Excel
      did not compose from. Recorded as values rather than as a digest, deliberately: a hash would
      say the locale had moved without saying what it moved to, and FS-02 §16.3's format ids have to
      be readable off these rows. **Changing any of them on the rig is a re-baseline event**, exactly
      like installing a font — it moves what ids 5–8, 14–17, 20–22, 42 and 44 print.

      **Read on the machine, 2026-11-28**, from the `regional.*` lines of `oracle-runner rig-state`
      — the reader shipped with FS-13 §2.2's v2 sidecar, run here, its ten strings copied into §1
      verbatim. The same output reprints the four values items 6 and 7 registered the day before
      (`machine`, `fontDirectory`, `fontListHash`, `resolvedPaletteHash`) and all four came back
      identical, so this is a reading of the registered machine and not of a drifted one (§2 rule 9).
      Cross-checked against a second, independent reading of the same key taken the same day
      (RE-1154's FS-04 regional probe, `Get-ItemProperty`): the six values it covers — `sShortDate`,
      `sLongDate`, `sShortTime`, `sDate`, `sTime`, `sCurrency` — agreed exactly. This is the one item
      of the list dated 2026-11-28 rather than 2026-11-27, because the reader that prints these ten
      lines did not exist at commissioning.
- [x] **8. Registration record (§1) filled in and committed** — including the Office signed-in
      account, read off the machine itself (Excel → File → Account) rather than assumed from whose
      machine it is. FS-13 §2.1 registers it because there is no licence assignment to record in
      its place, and the Word and PowerPoint oracles that come later are covered by that same
      account.
- [ ] **9. OPEN-8 soak run** (§4) — 72 hours, results recorded in §4.4.

      **Not run.** Three days of wall-clock on a machine nobody touches; it is the operator's, and
      §4.4 stays empty until it has been.
- [x] **10. Channel pin decided and recorded** (§5).

      Recorded as `CC` under §5.1's documented fallback — the channel the rig was on at
      registration — because OPEN-2's churn measurement has not been run and cannot be run before
      two update cycles have passed on each candidate channel. A fallback pin binds exactly as a
      measured one does; what it does not do is answer OPEN-2, and §5.2 still says so.
- [x] **11. First oracle export** (§7) — the export runner's manual smoke, on one workbook, on this
      machine. It is the step that turns items 4, 6, 7 and 7a from values typed into §1 into values
      a sidecar agrees with, and nothing downstream may run before it passes.

      **The smoke of 2026-11-27 (§7.3) predates item 7a**, so what it checked was items 4, 6 and 7:
      its sidecar is a v1 and carries no regional block to compare against. The twelve `Regional —`
      rows are registered and cross-checked against a second reading of the same registry key
      (item 7a); they have not yet met a sidecar. The next export is the first that carries them,
      and §7.2 step 4 is where they are compared.
- [ ] **12. RE-33 probe re-run** (§6) — including §6 step 4, the three-state theme reading FS-13
      OPEN-12 asks for. §6 feeds all nine probe inputs *through the runner*, so item 11 comes first:
      a disagreement found there would otherwise be read as a finding about Excel rather than about
      the rig.

      **Steps 1, 2, 3 and 5 are done and recorded in §6.1; step 4 is not, so this box stays
      empty.** All nine inputs reproduced their recorded verdicts on the pinned build and the 14
      `a:sysClr` resolutions reproduced with them, which is what step 5 conditions the caveat
      removal on — step 4 asks a different question (OPEN-12) and is not its precondition. Step 4
      is outstanding because it is the one item on this list that requires putting the registered
      machine into two states it is pinned out of, and §6 step 4 scopes it to an operator who is in
      front of the rig. See §6.1.
- [x] **13. Build pinned in the harness configuration, with its commissioning entry.** Write the
      first row of [`rebaseline-log.md`](rebaseline-log.md) — `—` in `From build`, this machine's
      `<build>-<channelCode>` in `To build`, outcome `accepted` — and set `oracle.build`,
      `oracle.channel` **and** `oracle.reviewRef` in `spec/harness-config.yaml` in the same commit.
      The harness resolves the citation on every run (FS-13 §2.4 step 5), so a pin without its entry
      refuses every verb and a half-done edit cannot ship. This is last because items 4, 6, 7 and 11
      are what make the values it copies true of the machine.

Items 9 and 12 are the two that cannot be completed in a single sitting: item 9 takes three days of
wall-clock, and item 12 is nine exports plus a three-state theme reading. Both are still
commissioning steps — a rig that has not passed them is registered, not qualified.

**Where this rig stands on 2026-11-28.** Nine ticked, five empty. The five are items 1 and 2 (the
§1 workstation ruling), item 5 (the CJK proofing pack is not installed), item 9 (no soak) and item
12 (no three-state theme reading). Each says above what is missing and what stands in for it
meanwhile. Nothing here was ticked from memory, from another machine's reading, or from a
reading this document does not print.

## 4. OPEN-8 — the 72-hour interactive-session soak

FS-13 OPEN-8 asks whether an interactive session survives long enough to be an oracle:
auto-logon persistence, lock and screensaver suppression, and what an update reboot does to a run
in flight. The procedure is written here; the result is recorded here when the soak is run, on the
operator's machine. **It has not been run.**

This is a discovery task, so the rows below are questions to answer from observation, not claims to
confirm. Nothing may be filled in from expectation.

### 4.1 Preconditions

- §1 registered, §2 rules 1–10 configured, §3 items 1–8 ticked.
- `Rendlio.Harness.OracleRunner` (FS-13 §2.2) available, or — until it exists — any driver applying
  the §2.2 pinned settings verbatim. The soak measures the **session**, not the runner, so a
  stand-in driver is acceptable here in a way it is not for §6.
- A fixed input set the run can loop over indefinitely. The nine committed probe inputs listed in
  §6 are enough; the soak does not need corpus files and must not use confidential ones.

### 4.2 Procedure

1. Start the driver looping over the fixed input set, one workbook at a time, with the FS-13 §2.2
   300 s per-file timeout and its kill-and-retry-once rule in force.
2. Run for **72 hours** of wall-clock without touching the machine, except for the interventions
   below.
3. Force at least **two reboots** during the window — one operator-initiated, and one that
   reproduces the shape of an update reboot (a restart while a workbook is open in Excel). After
   each, observe whether the session returns to a logged-in desktop unattended and whether the
   driver resumes without a human.
4. Disconnect and reconnect the session at least once by whatever means the operator would
   realistically use (remote desktop, console switch, KVM). Record what happens to the run — this
   is the intervention most likely to end it, and the point of the soak is to find out rather than
   to assume.
5. Let the idle timers run out at least once without input, to confirm rules 2 and 3 are actually in
   force rather than merely configured.
6. Record everything in §4.3's columns, then draw the conclusion in §4.4.

### 4.3 What to record

| Column | Meaning |
|---|---|
| Window start / end | ISO timestamps bounding the 72 hours. |
| Exports attempted / completed | Totals over the window. |
| Failures, by cause | One row per failure with the COM error text and what the desktop was doing. |
| Auto-logon survived reboot? | Per reboot: did the session return unattended, and after how long. |
| Driver resumed unattended? | Per reboot: yes/no, and what had to be done if no. |
| Session disconnect outcome | What the run did while disconnected, and on reconnect. |
| Idle-timer outcome | Whether anything locked, blanked or slept. |
| Surviving configuration | The exact settings in force at the end — this is what FS-13 OPEN-8 asks to be documented. |

### 4.4 Results

**Not yet run.** No soak has been executed, so there is nothing to record. When it is run, the
surviving configuration goes here and the FS-13 OPEN-8 row is struck with a dated reference to it.

## 5. OPEN-2 — the Excel update-channel pin

FS-13 OPEN-2 is a choice between update channels — Monthly Enterprise versus Semi-Annual
Enterprise — and it is decided by measurement, not by preference.

### 5.1 What is in force today: the fallback

Until the measurement in §5.2 has been run, **the pin is whichever channel the rig is on at
registration**, recorded in §1 and applied through FS-13 §2.3's `<build>-<channelCode>` tree. That
is a documented fallback, not a resolution: it fixes the baselines to one build so scoring is
well-defined, and it says nothing about which channel churns less.

A pin under this fallback still binds. Updates stay disabled in-app at the recorded build (§2,
rule 7), and a build move goes through the FS-13 §2.4 re-baseline procedure exactly as it would
under a measured pin — [`rebaseline-log.md`](rebaseline-log.md) is the register that enforces it,
and the harness refuses a pin that does not cite an accepted entry for its own build.

### 5.2 The measurement, still open

The discovery task FS-13 OPEN-2 names: run the corpus across two consecutive updates on **each**
candidate channel, measure oracle churn as the count of files leaving band A in an oracle-vs-oracle
diff (FS-13 §2.4 step 3), and pin the lower-churn channel.

- **Owner: the operator.** The measurement needs their rig, across two update cycles on each
  candidate channel — it is calendar-bound, not effort-bound, and nobody else can run it.
- **Blocked on:** `Rendlio.Harness.OracleRunner` (FS-13 §2.2) and the differential pipeline
  (FS-13 §3). Churn is defined as a band movement, so it cannot be measured before the thing that
  computes bands exists.
- **No churn figures exist.** None have been measured on any channel, and none may be written into
  this section until they have been.

### 5.3 Recorded facts

Three Current Channel builds are on record, and two of them are this rig's.

**Excel 16.0.20228.20190, Current Channel** is a **dev-workstation** reading, not a rig baseline:
it was recorded during the RE-33 probe run that resolved FS-01 OPEN-1, OPEN-6, OPEN-7 and OPEN-9,
before any rig existed. FS-01 §6.7.2 cites that record and records the build its table was read at.
It is **not** a pin, it was **not** produced on this rig, and it must not be copied into §1.

**Excel 16.0.20326.20132, Current Channel** is this rig's, registered in §1 on 2026-11-27 and
pinned until 2026-12-03. It is **no longer the pin** — see the build below — and it is kept here
because every reading in §6.1 and every build-stability caveat FS-01 §6.7.2 and its OPEN rows cite
was taken under it.

**Excel 16.0.20326.20144, Current Channel** is this rig's today, registered in §1 and pinned since
2026-12-03 (RE-1341, [`rebaseline-log.md`](rebaseline-log.md) `RB-0002`). It arrived by itself: this
install has neither of §2 rule 7's update-suppression mechanisms in force, so Current Channel moved
it between 2026-11-27 and 2026-12-02 with nobody's hand on the machine.

All three are written down here for the same reason: they are what "Current Channel" looked like on
three dates, and whoever runs §5.2 will want every number — three builds is not a churn measurement,
but it is the beginning of the series one would be computed from. §6.1 records that every reading
taken at the first of them reproduced at the second, which says something about this channel's churn
in the only currency FS-13 OPEN-2 accepts, on a sample of one interval. **The third interval has not
been measured that way and nothing here may be read as if it had**: `…20132` → `…20144` moved no
oracle tree, because no oracle tree exists on this machine under either build — which is exactly why
`RB-0002` is a degenerate re-baseline. What IS on record across that interval is narrower and worth
the line: the machine name, the resolved system palette and all ten `rig-state` regional values were
re-read on 2026-12-03 and every one of them agrees with what was registered at `…20132`. **One
interval of this channel is, however, a data point FS-13 OPEN-2 can use as-is** — four days from a
registered build to an unrequested one is the churn *rate* that row asks about, whatever the band
movement turns out to be.

## 6. Re-running the RE-33 probes on the pinned rig

The FS-01 rows that RE-33 resolved each carry a build-stability caveat: they state what desktop
Excel did **at build 16.0.20228.20190 on a dev workstation**, because no pinned rig existed to
produce them on. Dropping that caveat is a re-run, not an edit — it is the second half of RE-44.

**Do this once §3 item 11 has passed**, and not before. `Rendlio.Harness.OracleRunner` (FS-13 §2.2)
now exists; what this step still waits on is a rig that has produced one correct export through it.
The soak in §4 tolerates a stand-in driver because it measures the session; this step does not,
because what it certifies is that the pinned rig reproduces the recorded tables through the runner
that will produce every future baseline.

The nine committed probe inputs. This table is a **copy** — the source is the probe record FS-01
§6.7.2 cites, and `Fs13OracleRigContractTests` holds the two in agreement so the copy cannot drift
into a different set of inputs or a different set of verdicts:

| # | Input | Recorded outcome |
|---|---|---|
| 1 | `spec/fixtures/STY/xf-apply-flags/input.xlsx` | opens |
| 2 | `spec/fixtures/STY/xf-apply-flags/input-loud-normal.xlsx` | opens |
| 3 | `spec/fixtures/STY/fill-color-defaults/input.xlsx` | opens |
| 4 | `spec/fixtures/STY/theme-sysclr-no-lastclr/input.xlsx` | opens |
| 5 | `spec/fixtures/STY/theme-sysclr-no-lastclr/input-rare-names.xlsx` | opens |
| 6 | `spec/fixtures/STY/theme-sysclr-no-lastclr/input-out-of-enum.xlsx` | **refuses to open** |
| 7 | `spec/fixtures/PARSE/sheetdata-unordered/input.xlsx` | **refuses to open** |
| 8 | `spec/fixtures/PARSE/sheetdata-unordered/input-cells-unordered.xlsx` | **refuses to open** |
| 9 | `spec/fixtures/PARSE/sheetdata-unordered/input-implicit-r.xlsx` | opens |

Steps:

1. Feed all nine through the runner with the FS-13 §2.2 pinned settings.
2. Compare against the recorded tables — the probe record FS-01 §6.7.2 cites carries them in full,
   and the three refusals above are as much a result as the six opens: a rig that opens input 6 or
   input 7 disagrees with the reading FS-01 encodes.
3. Confirm the `a:sysClr` resolutions specifically against §1's registered palette hash. This is
   the step that turns rule 8 of §2 from a configuration into a verified one.
4. **While the rig is already in front of someone, settle FS-13 OPEN-12.** Re-read the 14 `sysClr`
   values through inputs 4 and 5 above in three states — the pinned light theme, dark theme, and
   high contrast — recording which values move in which state; then restore the pin and re-read
   once more to confirm the pinned reading returns. This is the one part of §2 rule 8 that no
   evidence covers: the probe run varied neither switch, so the point here is to record what
   happens rather than to confirm an expectation, and a state in which nothing moves is as much a
   result as one in which everything does. Report it to FS-13 OPEN-12. Until that row is closed the
   pin stays whole — settling one switch does not license dropping the other.
5. Only if all nine reproduce: strike the dev-box caveat from the FS-01 rows and cite this rig's
   registration in its place.
6. If any diverge: that is an FS-01 finding, not a rig fault to paper over. Record it and stop —
   the divergence is the discovery.

Two things this step needed, both tracked — one of them still outstanding:

- **RE-43** carries reconstruction of the probe drivers. The original driver was not retained, and
  neither were the per-probe `oracle.json` sidecars; what survives is the nine committed inputs
  with their SHA-256s and the recorded build, which FS-13 §2.3 names as exactly the pair that
  identifies how a baseline was produced. So this is re-authoring tooling, not re-discovering
  behaviour.
- **RE-44** carried this re-run and the caveat removal, and §6.1 below is its result: the nine
  were re-run on this registered rig on 2026-11-27, all nine reproduced, and the dev-box
  build-stability caveat is struck from the four FS-01 rows. That does not discharge RE-43 —
  the re-run went through `Rendlio.Harness.OracleRunner` on the nine committed inputs, which is
  a different path from the per-probe drivers RE-43 owes.

### 6.1 Result — re-run of 2026-11-27

**All nine reproduced.** Run on this rig, through `oracle-runner export`, on the pinned build
`16.0.20326.20132-CC`; §3 item 11 had passed first, as this section requires. The nine inputs were
staged as a throwaway corpus outside the repository and exported with `--repo-root`, so nothing
landed in the baseline tree that every published score is measured against: these are probe inputs,
not corpus files, and an oracle written for one would be a baseline for an id no corpus holds.

| # | Input | Recorded outcome | This rig, build 16.0.20326.20132 |
|---|---|---|---|
| 1 | `STY/xf-apply-flags/input.xlsx` | opens | opened, exported |
| 2 | `STY/xf-apply-flags/input-loud-normal.xlsx` | opens | opened, exported |
| 3 | `STY/fill-color-defaults/input.xlsx` | opens | opened, exported |
| 4 | `STY/theme-sysclr-no-lastclr/input.xlsx` | opens | opened, exported |
| 5 | `STY/theme-sysclr-no-lastclr/input-rare-names.xlsx` | opens | opened, exported |
| 6 | `STY/theme-sysclr-no-lastclr/input-out-of-enum.xlsx` | refuses to open | **refused** — HRN001, "Open method of Workbooks class failed" |
| 7 | `PARSE/sheetdata-unordered/input.xlsx` | refuses to open | **refused** — same |
| 8 | `PARSE/sheetdata-unordered/input-cells-unordered.xlsx` | refuses to open | **refused** — same |
| 9 | `PARSE/sheetdata-unordered/input-implicit-r.xlsx` | opens | opened, exported |

Six exported and three refused, which is the run reporting exit 1 — correct here, because three of
these inputs are *meant* to be refused and a rig that exported one of them would be the finding.

**Step 3 — the `a:sysClr` resolutions, confirmed against §1's registered palette.** Confirmed twice
over, at two different layers, which is worth more than either alone.

First, the live palette behind §1's `resolvedPaletteHash`: all 14 names FS-01 §6.7.2 pins resolve on
this machine to exactly the sRGB that table states — `window` FFFFFF, `windowText` 000000, `btnFace`
F0F0F0, `btnShadow` A0A0A0, `highlight` 0078D4, `grayText` 6D6D6D, `infoBk` FFFFE1, `infoText`
000000, `menuText` 000000, `3dDkShadow` 696969, `hotLight` 0066CC, `captionText` 000000,
`menuHighlight` 0078D4, `appWorkspace` ABABAB. Fourteen of fourteen, no exceptions.

Second, what Excel actually painted. Every one of those ten distinct values appears as a fill or
stroke colour in the PDFs Excel produced from inputs 4 and 5 — the two workbooks whose theme slots
are `a:sysClr` — and no other colour does, apart from the four `a:srgbClr` tripwire slots. **All
four tripwires matched exactly** (`00B0F0`, `7030A0`, `0563C1`, `954F72`), which is what says the
theme parsed rather than being repaired, and independently re-confirms the `@theme` → slot mapping
including the dk/lt swap.

Every sidecar the run wrote carries `machine` `DEV-PC`, build `16.0.20326.20132`, channel
`CC`, and the same two digests §1 registers.

**Step 5 — the caveat is struck.** The four FS-01 rows RE-33 resolved stated their readings as
observed-at-build 16.0.20228.20190 on a dev workstation, because no pinned rig existed to produce
them on. One does now, and it reproduces every one of them: nine verdicts and fourteen palette
resolutions, on a different build of the same channel, through the runner that will produce every
future baseline. The dev-box caveat is replaced by a citation to this registration in
`docs/FS/FS-01-parsing-model-styles.md` and in the probe record.

**Step 4 — NOT taken; it stays an operator act.** Settling FS-13 OPEN-12 means putting this machine
into dark theme and then into high contrast, reading the palette in each, and restoring the pin. Two
things make that the wrong move for an unattended run rather than merely an awkward one. The first
is the instruction itself: step 4 above scopes the reading to *while the rig is already in front of
someone*, and nobody was. The second is what it would risk — a high-contrast theme rewrites
`HKCU\Control Panel\Colors`, which is the exact store §1's `resolvedPaletteHash` is taken over, so
a run that died between the flip and the restore would leave the registered machine disagreeing with
the record that had just been written about it. What this re-run establishes instead is the
*pinned-state* reading in full, above, which is what step 3 asked for. OPEN-12 stays open and §2
rule 8's pin stays whole; settling one switch would not have licensed dropping the other in any
case.


## 7. First oracle export — the runner's commissioning smoke

§3 item 11. One workbook, one export, on this machine, read with your own eyes. Everything in FS-13
§2.2 that a test can check without Excel is already checked in CI — the pinned argument ordinals, the
retry loop, the sidecar's shape and its two hashes. What no test anywhere can check is the one thing
this rig exists for: that this Excel, on this machine, prints a PDF, and that the sidecar written
beside it describes the machine §1 registers. **No result below may be filled in from expectation.**

### 7.1 Preconditions

- §3 items 1–8 complete and §1 filled in and committed. In particular items 4, 6, 7 and 7a: this
  step is what turns those four readings from typed-in values into values a sidecar agrees with —
  and items 6, 7 and 7a must have been filled from `oracle-runner rig-state`, or step 4 below
  compares two measurements rather than one machine against itself.
- A corpus root with at least one `public/<id>/workbook.xlsx` in it (FS-13 §1.2), and **every entry
  filed under the tier its id names**. `harness validate` is the check for that; the runner refuses a
  `CNF-` id under `public/` outright (HRN008, in any case), so a misfiled entry stops the smoke
  rather than exporting a permissioned file into the public tree. One file is enough and one file is
  the point — a smoke that exported a hundred would bury the reading.
- **One workbook per entry, not two.** An entry holding both `workbook.xlsx` and `workbook.xlsm` is
  HRN005 (§1.2) and the runner refuses it here too, for the same reason: nothing downstream says
  which of the two the recorded `sha256` describes, so an export would attribute a build to bytes
  nobody chose. Delete the spelling that is not the file, then re-run step 1.
- `spec/harness-config.yaml` pins the build and channel from §1, in `<build>-<channelCode>` form
  (FS-13 §2.3). Until it does, both commands below stop with "pins no oracle build" and say so.
- Nothing else running in the run profile, per §2. An export races anything that steals focus.

### 7.2 Procedure

1. **See the queue before exporting anything.** From the repo root:

   ```
   dotnet run --project tests/Rendlio.Harness.OracleRunner -- plan
   ```

   It reports which files have no oracle under the pinned build and where each would be written. No
   Excel starts. A `plan` that reports nothing to export means the tree already holds oracles — check
   the build in the directory name before going further.

2. **Export.**

   ```
   dotnet run --project tests/Rendlio.Harness.OracleRunner -- export
   ```

   Watch it: an Excel window must not appear, and nothing must prompt. A prompt means a setting from
   §2.2 did not take, which is a rig fault and not a workbook finding.

3. **Read the PDF.** Open `oracle/<build>-<channelCode>/<id>.pdf` and look at it against the
   workbook. Page count, page order, and that the printed ranges are the ones the workbook's print
   areas define — `IgnorePrintAreas` is pinned `false` and this is where a wrong argument ordinal
   would first be visible.

4. **Read the sidecar.** `oracle/<build>-<channelCode>/<id>.oracle.json` carries thirteen fields
   (FS-13 §2.2 rules 3 and 4): the nine every sidecar must have, `day` and `storedValues`, plus
   `sheetPages` and `regional`, which the export path writes whenever the rig could take those
   readings. (Eleven before 2026-12-29, which is what §7.3 and §7.4 count.) Check five of them
   against §1 by eye, because this is the only moment at which a disagreement is cheap:

   | Field | Must equal |
   |---|---|
   | `excelBuild` + `channel` | §1's "Excel build + channel" row, split at the `-` |
   | `machine` | §1's "Machine name" row |
   | `fontListHash` | §1's "Font-list hash" row |
   | `resolvedPaletteHash` | §1's "Resolved system palette hash" row |
   | `regional` | §1's ten `rig-state` `Regional —` rows, cell for cell — one reading, so read it as one |

   A disagreement on either hash, or on any cell of the regional block, is the cross-check working:
   the machine has changed since §1 was filled in, or §1 was filled in from somewhere that is not
   this machine. Resolve which before exporting anything else — a corpus exported under a drifted
   font list, a drifted theme or a drifted user locale is a corpus that has to be exported again.

   `sheetPages` has no §1 row to be checked against and is not in the table: it is a reading of the
   workbook, not of the machine. Read it anyway against the PDF you opened in step 3 — the per-sheet
   counts must sum to the pages you counted there, and a sheet missing from the list is a sheet
   Excel did not export.

   **This comparison is only meaningful because both sides come from the same reader.** §1's two
   hash rows and the ten `Regional —` rows the sidecar carries are filled from `oracle-runner
   rig-state` (§3 items 6, 7
   and 7a) and the sidecar's are written by the export path, and those two call the same code over
   the same directory and the same registry. If §1 was filled by hand, or with another tool, or by
   copying an earlier sidecar, this step tells you nothing: the first two disagree for a reason that
   is not drift, and the third agrees by construction. Re-run `rig-state` and re-fill §1 before
   reading anything into a mismatch.

5. **Re-run `export`.** It must report nothing to export: the backlog now sees a complete oracle.
   That is what makes an interrupted overnight run resumable rather than restartable, and it is one
   command to confirm.

6. **Record the result in §7.3**, including a failure. A failed first export is a finding about the
   rig and is worth more written down than repeated.

### 7.3 Result

**Run on 2026-11-27. It passed.** The runner met a licensed Excel for the first time: Excel started
over COM, opened one workbook under the §2.2 pinned settings, printed a PDF, and was reaped — no
window appeared, nothing prompted, and no `EXCEL.EXE` was left running. Eight seconds end to end.

| Field | Value |
|---|---|
| Corpus id exported | `PUB-0001` — a local commissioning-smoke entry, not a corpus file; see below |
| Baseline tree written | `oracle/16.0.20326.20132-CC/` — `PUB-0001.pdf` 94,165 bytes, `PUB-0001.oracle.json` 510 bytes |
| PDF page count, and whether it matched the workbook | 1 page, US Letter 612 × 792 pt. Matched: the printed range is the invoice block the workbook's print area defines, not the sheet, which is `IgnorePrintAreas: false` arriving at the ordinal it was meant to |
| Sidecar agreed with §1 on all four fields | Yes — all four, and the nine fields are all present |
| Re-run reported nothing to export | Yes — "nothing to export", so the backlog sees a complete oracle and an interrupted run is resumable |
| Operator | Dimitrie Vatra |
| Date | 2026-11-27 |

**Read the "nine fields" row against §7.2 step 4, which asks for eleven.** The schema had no
eleven to give on the day: `39f672e78` (RE-1145) added `sheetPages` and `regional` after this run,
and `ExcelOracleRig` carried no per-sheet read at all when the smoke was taken, so nine fields was
the whole file and the row records it faithfully. What the row cannot show is the fault that
arrived with those keys: the per-sheet read reached `Worksheets(i)` with a method call, and Excel
declares that member a property get, so it failed with `DISP_E_MEMBERNOTFOUND` on every worksheet
of every workbook and degraded every sidecar written since to a v1. Measured and fixed under
RE-1433 — the unpublished oracle-probe record FS-13-sheetpages-item-binding carries the readings. A
smoke run on a fixed runner sees eleven; one that sees **ten** — nine plus `regional`, which is
unconditional — is reporting the fault again, and that is the signature to look for, not the nine
in the row above.

**What was exported, and why it is not a corpus entry.** The workbook is `Simple invoice1.xlsx` from
the operator's 2026-11-27 template set — a genuine Excel-written package, saved on this machine from
Microsoft's template gallery, and therefore a far better smoke than a synthetic file: it carries a
vector logo, a print area, currency and percentage formats, and a real table. It was exported from a
throwaway corpus root **outside the repository**, and it carries no `meta.yaml`, deliberately. FS-13
§1.3 gives a corpus entry four provenance kinds and this file is honestly none of them: Microsoft's
template terms permit use and not redistribution, so it is not `public-licence` (§1.3 rule 5 wants an
SPDX id from the approved list), there is no written permission to name for `contributed` (rule 4),
and we did not author it. Nothing here admits it, and nothing here pretends otherwise — `harness
validate` reports `HRN005: meta.yaml is missing` against that root, which is the correct answer. The
export path needs no sidecar; the *corpus* does, and this never becomes one. Whether FS-13 §1.3
should grow a kind for "usable locally, not redistributable" is a question for corpus intake, not
for this record.

**The sidecar, read against §1.** `machine` `DEV-PC`; `excelBuild` `16.0.20326.20132` and
`channel` `CC`; `fontListHash` `5051…e1ad`; `resolvedPaletteHash` `ef9a…6fff28`. Four for four, and
the comparison means something because both sides came from the same reader — §1's rows were filled
from `oracle-runner rig-state` (§3 items 6 and 7) and the sidecar's were written by the export path,
which calls the same code over the same directory and the same registry. `sha256OfPdf` also matches
the file on disk.

**A finding worth recording: a second export of the same workbook is NOT byte-identical.** The
workbook was re-exported and the two PDFs compared byte for byte. They are the same length — 94,165
bytes both times — and **232 of those bytes differ**, in three places and no others:

- `/CreationDate` and `/ModDate` in the document information dictionary;
- `xmp:CreateDate`, `xmp:ModifyDate`, `xmpMM:DocumentID` and `xmpMM:InstanceID` in the XMP packet,
  the last two being a fresh UUID per export;
- the file `/ID` pair, in the cross-reference stream dictionary and in both trailers, which is
  derived from that UUID.

**No byte of any content stream, font or page object differs.** So Excel's *rendering* is
reproducible here and its *packaging* is not, and the difference is entirely a wall-clock stamp and
a per-export identifier. Three consequences, none of them a rig fault: an oracle-vs-oracle
re-baseline (§2.4 step 3) can never be a byte comparison and must stay a rendered-page comparison;
`sha256OfPdf` in a sidecar identifies *that export*, not *that workbook under that build*, and is
not a value two rigs can be expected to agree on; and re-exporting a file that already has an oracle
changes its hash for no visual reason, which is the second half of why the backlog treats a complete
pair as done rather than re-exporting it.

Recorded here because §7.2 step 6 asks for the result including a failure, and this is neither a
pass to wave through nor a failure to repeat: it is a property of Excel's PDF writer that the
harness has to be built knowing.

**Where the artefacts went, and why they are not in the tree.** The export wrote into
`oracle/16.0.20326.20132-CC/` as the queue said it would, and step 5 was run against it there. They
were then moved out of the repository, to the scratch area beside the smoke workbook, and the
`oracle/` directory is empty again. The reason is the id: `PUB-0001` is a corpus id, and a real
corpus will one day give it to a workbook that is not this one — a PDF sitting in the pinned tree
under that name is a baseline claimed for a file nobody exported. It also has the effect a
git-ignored directory should never have on a suite, and did have before they were moved: a test
that writes a corpus entry `PUB-0001` and asks whether it needs an oracle got "no", because one was
lying there. Nothing was lost — the retired pair is the evidence behind every reading in this
section, and the rows above are the record of it.

### 7.4 Result — re-taken under the re-baselined build, 2026-12-03

**Run on 2026-12-03 under RE-1341. It passed.** §7.3 above is this rig's *first* export and stays
exactly as written: it is the record of 2026-11-27, under build `16.0.20326.20132`, and nothing
below revises it. This section is the same procedure re-taken under `16.0.20326.20144` — the build
§1 now registers and `spec/harness-config.yaml` now pins — because **a pin whose own record shows no
export into its tree is the state §7.1 makes the pin a precondition against**. FS-13 §2.4 step 2
would ordinarily supply that export by re-exporting the corpus; here there is no corpus and no old
tree to compare with ([`rebaseline-log.md`](rebaseline-log.md) `RB-0002` is degenerate for exactly
that reason), so the smoke of §7.2 is what the moved pin rests on instead, and it is the one file
`RB-0002` counts as reviewed.

**The route: a throwaway corpus-shaped tree, outside every checkout**, holding three things and
nothing else — the same route RE-922 used on 2026-12-02
(the unpublished oracle-probe record FS-02-S18-battery §8.1).

| Path in the staging tree | What it is |
|---|---|
| `spec/harness-config.yaml` | The repo's file with the `confidentialRunner` block and its introducing comment removed, and nothing else. The `oracle:` block is this change's: `build: 16.0.20326.20144`, `channel: CC`, `reviewRef: RB-0002`. |
| `docs/ops/rebaseline-log.md` | Copied verbatim, `RB-0002` included. The config reader resolves `oracle.reviewRef` against it on every verb (FS-13 §2.4 step 5), so a tree without it refuses before Excel is reached. |
| `corpus/public/PUB-9001/workbook.xlsx` | `spec/fixtures/NUM/general-11char/input.xlsx`, copied byte for byte — a curated fixture this project authored, which is what §2 rule 10 admits. `sha256` `e55e0f4643deeed126b055a36d87f1aabf1f474a1e8e0d7484cb68141592f35d`, equal to the row `spec/excel-verdicts.json` already carries for that path, which is what says the staged bytes are the committed bytes without having to trust the copy. |

**Why the `confidentialRunner` block comes out.** This machine *is* the registered confidential
store (`docs/CORPUS-INTAKE.md`, `C:/rendlio-store`), so with the block in place the plan
carries that store's `CNF-0001` beside the staged entry and an export would write into the store's
own oracle tree. Dropping it makes the run a **public** one under FS-13 §1.6 and leaves the store
neither scanned nor written; it was confirmed afterwards to hold no `oracle/` tree, as it did not
before. It changes which tiers are read; it changes no pin.

**Why the id is a four-digit throwaway.** `CorpusValidator.IsWellFormedId` accepts `PUB-`/`CNF-`
plus exactly four digits, so a staged entry must have one; `9001` sits above the corpus of record's
range, in a tree that has been deleted. **It is not provenance and must never reach a fixture
README.**

```
$ dotnet run --project tests/Rendlio.Harness.OracleRunner -- plan --repo-root <scratch>
oracle/16.0.20326.20144-CC: 1 file to export of 1 file in the corpus.
  public/PUB-9001 -> PUB-9001.pdf
$ echo $?
0

$ dotnet run --project tests/Rendlio.Harness.OracleRunner -- export --repo-root <scratch>
oracle/16.0.20326.20144-CC: 1 file exported, 0 files failed, on DEV-PC.
$ echo $?
0

$ dotnet run --project tests/Rendlio.Harness.OracleRunner -- export --repo-root <scratch>
oracle/16.0.20326.20144-CC: nothing to export.
$ echo $?
0
```

| Field | Value |
|---|---|
| Corpus id exported | `PUB-9001` — a staged smoke entry, not a corpus file; see above |
| Baseline tree written | `oracle/16.0.20326.20144-CC/` — `PUB-9001.pdf` 86,646 bytes, `PUB-9001.oracle.json` 804 bytes |
| PDF page count, and whether it matched the workbook | 1 page, US Letter 612 × 792 pt, `/Producer` `Microsoft® Excel® for Microsoft 365`. Matched: the fixture is one sheet of seventeen values down column A and the page carries seventeen number-shaped runs, right-aligned in one column, in sheet-row order |
| Sidecar agreed with §1 | Yes on all five of §7.2 step 4's rows — `excelBuild` + `channel`, `machine`, `fontListHash`, `resolvedPaletteHash`, and `regional` cell for cell |
| Re-run reported nothing to export | Yes |
| Operator | Dimitrie Vatra |
| Date | 2026-12-03 |

**HRN003 is cleared, and that is the point of the run.** Between 2026-12-02 and this change every
`oracle-runner export` on this machine stopped at `HRN003: Excel build 16.0.20326.20144 does not
match pinned baseline 16.0.20326.20132`, before a workbook was opened. The `export` above is the
same command against the same rig with the pin moved, and it reached Excel, exported and was reaped:
no window appeared, nothing prompted, and no `EXCEL.EXE` was left running.

**The sidecar, read against §1.** `machine` `DEV-PC`; `excelBuild` `16.0.20326.20144` and
`channel` `CC`; `fontListHash` `0dc1…c1b9`; `resolvedPaletteHash` `ef9a…6fff28`; the ten `regional`
values identical to §1's rows. **This is what makes §1's two re-read rows cross-checked readings
rather than typed-in ones** — the export path and `rig-state` call the same code over the same
directory and the same registry, so the new font-list hash is now attested from two directions in
the way §7.2 step 4 requires, and the palette hash and the regional block are attested unchanged.

**A finding: this sidecar has ten fields, not eleven — `sheetPages` is absent.** FS-13 §2.2 rule 3
(v2) has the export path write `sheetPages` "whenever the rig could take those readings", and
`ExcelOracleRig.SheetPages` returns null rather than a short list when any part of the per-worksheet
`PageSetup.Pages` read fails, so a v1-shaped sidecar is a handled state and not a crash. It is
recorded here because §7.2 step 4 asks the reader to check the per-sheet counts against the PDF and
on this rig there is nothing to check them with.

**The sentence that used to follow — "nothing consumes the field today … so it blocks nothing" — was
true when this section was written and is false as of 2026-12-04.** There is a corpus now, and FS-13
§3's comparison does run over it: §7.5 below exported 350 public baselines and **not one of them
carries the field either**, so `harness pagecount` answers `HRN005` per id, compares nothing and
exits 1 over every input this project holds. What has also changed is what the absence means. One
batch of 35 could be a property of those workbooks; 385 of 385 across two tiers and every shape in
the mirror cannot be, and RE-1275 drove the same COM sequence by hand on this machine and got a
reading for every sheet of every file. So the null is the runner's read failing universally, it is
filed against the oracle-runner front as its own change, and the fix carries a re-export of the
whole corpus with it — FS-13 §2.2 rule 3's fields are written at export time and nowhere else.

**That finding is now diagnosed and fixed; both of its clauses have been overtaken.** The change it
defers to is **RE-1433**: the per-sheet read reached `Worksheets(i)` with a method call, and Excel
declares that member a property get, so it failed with `DISP_E_MEMBERNOTFOUND` on every worksheet of
every workbook and degraded every sidecar to a v1 — the unpublished oracle-probe record FS-13-sheetpages-item-binding
carries the readings and the end-to-end confirmation. A re-run of this section on a fixed runner sees
**eleven** fields, and one that sees ten on this build is reporting the fault again. The second
clause — "nothing consumes the field today … so it blocks nothing" — was true when no corpus
existed and stopped being true once one did; the unpublished corpus-intake record templates-batch-3 §5
corrects it in terms, and the sidecars already on disk do not heal, because rule 3's fields are
written at export time and nowhere else.

**What this section is NOT.** The PDF's text was read to confirm that Excel printed *this workbook*
— seventeen values, one column, sheet-row order. It is **not** a reading of FS-02 §18: that battery
needs a read-out path and an answer to its column-width question, neither of which exists
(the unpublished oracle-probe record FS-02-S18-battery §8.4 point 3), and no row of §18 is answered,
quoted or implied by anything above. The fixture was chosen because it is small, curated and already
staged once by that record's route — not because its cells were wanted.

**Where the artefacts went.** Nowhere: the staging tree, its `oracle/16.0.20326.20144-CC/` and both
files in it were deleted when the run finished. The reason is §7.3's, unchanged — `PUB-9001` is a
corpus-shaped id for a workbook that is not a corpus entry, and a PDF sitting in the pinned tree
under such a name is a baseline claimed for a file nobody exported. The rows above are the record of
it.

### 7.5 The first full-corpus export, 2026-12-04

**The smoke of §7.2 is one file; this is the corpus.** Run under RE-1155 on the 360-entry public
mirror, on this machine, under the pin §1 registers, with the `excel-oracle-rig` lock held. It is
the first time any dataset this project holds has reached the rendering path, and it is the export
every fidelity number published from here rests on.

| Reading | Value |
| --- | --- |
| Mirror | 360 public entries, rebuilt from the two committed records (`rebuild-poi-batch-1.ps1` → 328, the `RENDLIO_WRITE_CORPUS=1` regeneration test → 32) |
| `harness intake` | 395 candidates, 395 admitted, 0 refused, 0 rejected; **360 queued** (the other 35 are the store's, already exported under RE-1275) |
| `oracle-runner export` | **350 exported, 10 failed**, exit **1**, into `oracle/16.0.20326.20144-CC/` |
| Wall clock | about 80 minutes, 13:25–14:45 local, unattended |
| `EXCEL.EXE` left running | none — the PID list was empty after the run |
| Sidecars | 350, **every one v1** — see the finding in §7.4, which this run turned from a property of one batch into a property of the rig's read |

**The ten failures, with the code the runner recorded.** All `HRN001`, all "Excel will not produce a
PDF from these bytes", which is the observation that code exists for. Eight are `Open method of
Workbooks class failed` — `PUB-0002`, `PUB-0056`, `PUB-0168`, `PUB-0263`, `PUB-0270`, `PUB-0290`,
`PUB-0296`, `PUB-0298`. One is `PUB-0327`, `the file format or file extension is not valid`. One is
`PUB-0207`, which **timed out twice at 300 s each** — FS-13 §2.2 rule 1's timeout, kill and single
retry, working as written and recorded as a failure rather than as a wait.

These are not a defect in this tree and are not treated as one. The mirror's Apache POI half is a
parser test-suite: it holds files chosen because they are malformed, truncated or hostile, and a
desktop Excel declining nine of 328 of them is the corpus behaving as its source intends. What the
run buys is that the declining is now *recorded per id* rather than assumed — `harness score` skips
each with `HRN002` ("oracle baseline missing … queued") and scores everything else.

**The retry cost is worth knowing before the next full export is scheduled.** A file Excel will not
open fails in seconds; the one that timed out cost 300 s twice plus two Excel restarts, about ten
minutes on its own — roughly an eighth of the whole run for one file out of 360.

### 7.6 Running FS-13 §4.1's smoke gate by hand, until the runner exists

§4.1 puts a smoke run on every PR. It does not run: that needs the self-hosted Windows runner with
Excel on it (RE-80, the operator's), and GitHub's hosted runners have no licensed Excel. Until then
the gate is available **here**, by hand, and this is the invocation — recorded so that "the PR gate
does not run" never has to mean "nobody can run it".

```powershell
# 1. The mirror. Git-ignored (FS-13 §1.1), so a fresh checkout has none.
pwsh -File tools/corpus-mirror/rebuild-poi-batch-1.ps1 -PoiPath <poi>\test-data\spreadsheet
$env:RENDLIO_WRITE_CORPUS = '1'
dotnet test tests/Rendlio.Harness --filter FullyQualifiedName~CorpusBatchRegeneration
Remove-Item env:RENDLIO_WRITE_CORPUS

# 2. The font profile. ~51 MB, fetched against the lock, also git-ignored.
pwsh -File tools/font-profiles/fetch.ps1 -ProfileName ofl-only

# 3. The oracles, if this build has none. Needs the rig and the lock; ~80 minutes for 360.
dotnet run --project tests/Rendlio.Harness.OracleRunner -- export

# 4. The gate itself: the `smoke: true` set, both profiles, against the committed baseline.
dotnet run --project tests/Rendlio.Harness.Cli -- run --smoke
```

Step 4 is the one that is §4.1. Steps 1–3 are preconditions a hosted runner would also have to meet,
and they are why the gate is not simply "turn the workflow on": the corpus has to arrive, the fonts
have to arrive, and the oracles need a licensed Excel. **`--smoke` refuses under `ms-fonts` today**
(`FNT003`, exit 2 — §1's `fontListHash` row and `spec/font-profiles/ms-fonts/README.md` say why
`Aptos` is the blocker), so a hand run gives the `ofl-only` half of §4.1's "both profiles" and says
so rather than reporting a pass.

### 7.7 Result — the whole public corpus under `16.0.20625.20254`, 2026-12-29

Run under RE-1436 on the second computer, in four turns of a few minutes each, so that everybody else
who needed Excel that day had it in between (`oracle-runner export --minutes`).

| Reading | Value |
| --- | --- |
| Baseline tree written | `oracle/16.0.20625.20254-CC/` |
| Public files | 360 |
| Exported | **346**, every sidecar with its page count per sheet |
| Nothing to print | **5**: `PUB-0004`, `PUB-0045`, `PUB-0132`, `PUB-0216`, `PUB-0302`. Ten more are among the 346 as documents without a page. Which of the two an empty workbook gets is Excel's choice; both are the same answer |
| Not opened | **9**: `PUB-0002`, `PUB-0056`, `PUB-0168`, `PUB-0263`, `PUB-0270`, `PUB-0290`, `PUB-0296`, `PUB-0298`, `PUB-0327`. The reason lies beside the exports as `<id>.refused.txt` |
| Printed with their stored values | 3, because a cell reads the clock: `PUB-0099`, `PUB-0104`, `PUB-0208`. Exported a second time the same day, because Excel had struck the held values through (FS-13 §2.2 rule 4) |
| Time Excel was used | about 13 minutes |
| `PUB-0207` | exports: 4,180 pages. It timed out twice in §7.5 |

The PDFs hold what the workbooks hold and nothing of the computer. The footer of `PUB-0111` asks for the
folder the file lies in, so that one was exported a second time from a drive letter mapped for the
purpose, and shows `R:\public\PUB-0111`. The runner refuses such a workbook from inside a user's profile
(FS-13 §2.2 rule 7).

## 8. Reserving the rig for a hand session

§2's rules are about a **run** — the desktop session it needs, the lock and sleep timers, the focus
it must not lose, the profile it owns. This section is about the other case: a session in which the
**operator** is at the keyboard and the rig is occupied for hours with no run to see it. The gallery
acquisition of `docs/CORPUS-INTAKE.md` §8 is the one that exists today — a hundred-odd templates
saved out of Excel's New pane, two or three hours, hands on the machine throughout.

Nothing about a run can protect that window, because during it nothing is running. What protects it
is a **reservation** over the shared resource `excel-oracle-rig`: while it is held, no rig run can
be started. The reservation for the gallery session is tracker key **RE-1287**, and the whole of it
is two moves and one check — reserve before Excel opens, release the moment it closes, then confirm
that the release actually happened.

- **Reserve, before Excel opens.** Take the reservation item out of its waiting state with a note
  naming the session and its date. The note is load-bearing rather than decoration: it is the only
  evidence that the reservation was deliberate and not an automatic reset. The reservation is taken
  before anything runs against it, so a progress event on RE-1287 is proof the rig is yours. Wait
  for it, then open Excel.
- **Release, the moment Excel closes.** Close the reservation item — cancelled, with the reason when
  it is worth keeping. Cancelling is the ordinary end of a hand session rather than an abandonment:
  it is the step that runs the release. Do it before the notes and the sweep rather than after,
  because neither of those needs the rig, and an unreleased reservation blocks every later run with
  nothing alive to say why.
- **Check that the release actually happened.** The reservation's hold on `excel-oracle-rig` is what
  gates rig dispatch, not the item's state, and the two can disagree: a state written by hand
  without the closing step leaves the hold in place while every indicator says the rig is free.
  After releasing, confirm that nothing holds `excel-oracle-rig` any more; a hold that survives the
  release is cleared by hand, exactly as the release itself would have done, because nothing sweeps
  a stale hold on its own.

The exact operating steps — the commands, the states they pass through, the moves that look like a
release and are not — are recorded on the reservation item itself and in the operator's runbook,
which is where they belong: they describe the tracker rather than the rig, and one session takes
one reservation, so a command quoted here would be spent by the next session.

**One session, one reservation.** RE-1287 is spent once this session ends. A later acquisition
session files a fresh reservation rather than re-opening a closed key, so neither this section nor
`docs/CORPUS-INTAKE.md` §8 rots onto a key that has stopped meaning anything.
