# Oracle rig — registration record and runbook

The Excel oracle rig is the licensed desktop Excel that produces the ground-truth PDFs every
Rendlio Sheets score is measured against (FS-13 §2). This file is the two things FS-13 §2.1 asks
this path to hold: the **registration record** for the machine actually running the rig, and the
**runbook** for commissioning and operating it.

It is written to be filled in, not to be read as already true. Every value below is blank until the
operator commissions the machine, and a blank is a blank — nothing here may be inferred, and no
value may be copied from a probe run on some other machine.

**Status: not commissioned.** No rig has been registered. Until §1 is filled in, `oracle.json`
sidecars (FS-13 §2.2) have nothing to cross-check against, no build is pinned (FS-13 §2.3), and
every Excel observation in the repo is a dev-box reading rather than an oracle baseline.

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

| Field | Value | Why it is registered |
|---|---|---|
| Machine name | | The `machine` field of every `oracle.json` sidecar (FS-13 §2.2) is checked against this. |
| Windows edition + build | | FS-01 §6.7.2 pins 14 `a:sysClr` constants to the **Windows 11** palette on the strength of what this rig runs. A rig on another Windows version invalidates those baselines silently. |
| Desktop theme | | Must read `Windows 11 light, AppsUseLightTheme = 1, high contrast off`. See §2, rule 8 — this is the other half of the `sysClr` pin and it is as load-bearing as the Windows version. |
| Excel build + channel | | Format is FS-13 §2.3's `<build>-<channelCode>`, e.g. `16.0.19029.20144-MEC`. This names the baseline tree `oracle/<build>-<channelCode>/`, and scoring against any other build is **HRN003**. |
| Update channel, in full | | The channel name spelled out beside its code, so the code is legible without a lookup. See §5 for how the channel is chosen. Note beside it which mechanism holds updates off (§2, rule 7) — in-app Update Options, or an ODT install pinned by `Version=` — because the two fail differently and the next operator has to know which one to re-check. |
| Font directory | | Which directory the row below was taken over — the `fontDirectory` line of `oracle-runner rig-state`. Normally `C:\WINDOWS\Fonts`. A hash with no directory beside it cannot be re-taken. |
| Font-list hash | | FS-13 §2.5 hashes the installed font list into each `oracle.json`. The oracle is always desktop Excel with the stock Microsoft font set; the hash is what makes a font install a detectable event rather than a silent re-baseline. See §2, rule 9 — this row is the record that rule re-verifies against. **Filled from `oracle-runner rig-state`, never by hand** — §3 item 6. |
| Resolved system palette hash | | The 14 `sysClr` values as the live OS resolves them, hashed. Recorded by the export runner (FS-13 §2.1, §2.2); this row is where the registered value lives so a sidecar has something to disagree with. **Filled from the same `rig-state` output** — §3 item 7. |
| Office display languages / proofing packs | | The locales the rig can export under. See §3, item 5. |
| Office signed-in account | | FS-13 §2.1 registers the named account the Office install is signed in under. There is no licence assignment to make or record, so this is the only thing that identifies the licence a baseline was produced under — and the same account covers the Word and PowerPoint oracles that come later. See §3, item 8. |
| Operator | | The person accountable for the machine. A name, not contact details — nothing here needs more. |
| Registered on | | ISO date. |

Fill this table at commissioning, in one commit, with the §3 checklist completed in the same pass.
A half-filled record is worse than an empty one: it reads as a commissioned rig.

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
- [ ] **2. Run profile configured** to all ten rules in §2, each verified on the machine rather
      than assumed from a default.
- [ ] **3. Theme pinned and read back.** Set light theme, high contrast off, then read
      `AppsUseLightTheme` back from the registry and record the value in §1.
- [ ] **4. Excel build and channel read from the machine.** `Application.Build` cross-checked
      against registry `ProductReleaseIds` / `VersionToReport`, exactly as FS-13 §2.2 rule 3
      requires of every sidecar. Record both in §1 in `<build>-<channelCode>` form.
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
- [ ] **6. Font list captured and hashed** (FS-13 §2.5), recorded in §1. Run
      `dotnet run --project tests/Rendlio.Harness.OracleRunner -- rig-state` and copy the
      `fontListHash` line. **Do not compute this by hand or with another tool.** §7.2 step 4 has you
      compare this value against the one in a sidecar and treat a disagreement as a machine change;
      a digest taken any other way disagrees for a reason that is not a machine change, and sends
      you hunting one that never happened. `rig-state` needs no Excel and no pinned build, which is
      why it can run at this point in the list.
- [ ] **7. Resolved system palette captured and hashed**, recorded in §1 — the
      `resolvedPaletteHash` line of the same `rig-state` output, and the same rule about not
      computing it another way. Record the `machine` and `fontDirectory` lines in §1 too: they say
      which machine and which directory the two digests were taken on.
- [ ] **8. Registration record (§1) filled in and committed** — including the Office signed-in
      account, read off the machine itself (Excel → File → Account) rather than assumed from whose
      machine it is. FS-13 §2.1 registers it because there is no licence assignment to record in
      its place, and the Word and PowerPoint oracles that come later are covered by that same
      account.
- [ ] **9. OPEN-8 soak run** (§4) — 72 hours, results recorded in §4.4.
- [ ] **10. Channel pin decided and recorded** (§5).
- [ ] **11. First oracle export** (§7) — the export runner's manual smoke, on one workbook, on this
      machine. It is the step that turns items 4, 6 and 7 from values typed into §1 into values a
      sidecar agrees with, and nothing downstream may run before it passes.
- [ ] **12. RE-33 probe re-run** (§6) — including §6 step 4, the three-state theme reading FS-13
      OPEN-12 asks for. §6 feeds all nine probe inputs *through the runner*, so item 11 comes first:
      a disagreement found there would otherwise be read as a finding about Excel rather than about
      the rig.
- [ ] **13. Build pinned in the harness configuration, with its commissioning entry.** Write the
      first row of [`rebaseline-log.md`](rebaseline-log.md) — `—` in `From build`, this machine's
      `<build>-<channelCode>` in `To build`, outcome `accepted` — and set `oracle.build`,
      `oracle.channel` **and** `oracle.reviewRef` in `spec/harness-config.yaml` in the same commit.
      The harness resolves the citation on every run (FS-13 §2.4 step 5), so a pin without its entry
      refuses every verb and a half-done edit cannot ship. This is last because items 4, 6, 7 and 11
      are what make the values it copies true of the machine.

Items 9 and 12 are the two that cannot be completed in a single sitting: item 9 takes three days of
wall-clock, and item 12 is nine exports plus a three-state theme reading. Both are still
commissioning steps — a rig that has not passed them is registered, not qualified.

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

The one Excel build this repo has observations from is a **dev-workstation** reading, not a rig
baseline: **Excel 16.0.20228.20190, Current Channel**, recorded during the RE-33 probe run that
resolved FS-01 OPEN-1, OPEN-6, OPEN-7 and OPEN-9. FS-01 §6.7.2 cites that record and records the
build its table was read at.

It is written down here for one reason: it is what "Current Channel" looked like at that date, and
whoever runs §5.2 will want the number. It is **not** a pin, it was **not** produced on this rig,
and it must not be copied into §1.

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

Two things this step needs that do not exist yet, both tracked:

- **RE-43** carries reconstruction of the probe drivers. The original driver was not retained, and
  neither were the per-probe `oracle.json` sidecars; what survives is the nine committed inputs
  with their SHA-256s and the recorded build, which FS-13 §2.3 names as exactly the pair that
  identifies how a baseline was produced. So this is re-authoring tooling, not re-discovering
  behaviour.
- **RE-44** carries this re-run and the caveat removal.

## 7. First oracle export — the runner's commissioning smoke

§3 item 11. One workbook, one export, on this machine, read with your own eyes. Everything in FS-13
§2.2 that a test can check without Excel is already checked in CI — the pinned argument ordinals, the
retry loop, the sidecar's shape and its two hashes. What no test anywhere can check is the one thing
this rig exists for: that this Excel, on this machine, prints a PDF, and that the sidecar written
beside it describes the machine §1 registers. **No result below may be filled in from expectation.**

### 7.1 Preconditions

- §3 items 1–8 complete and §1 filled in and committed. In particular items 4, 6 and 7: this step is
  what turns those three values from typed-in numbers into numbers a sidecar agrees with — and items
  6 and 7 must have been filled from `oracle-runner rig-state`, or step 4 below compares two
  measurements rather than one machine against itself.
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

4. **Read the sidecar.** `oracle/<build>-<channelCode>/<id>.oracle.json` carries nine fields
   (FS-13 §2.2 rule 3). Check four of them against §1 by eye, because this is the only moment at
   which a disagreement is cheap:

   | Field | Must equal |
   |---|---|
   | `excelBuild` + `channel` | §1's "Excel build + channel" row, split at the `-` |
   | `machine` | §1's "Machine name" row |
   | `fontListHash` | §1's "Font-list hash" row |
   | `resolvedPaletteHash` | §1's "Resolved system palette hash" row |

   A disagreement on either hash is the cross-check working: the machine has changed since §1 was
   filled in, or §1 was filled in from somewhere that is not this machine. Resolve which before
   exporting anything else — a corpus exported under a drifted font list or a drifted theme is a
   corpus that has to be exported again.

   **This comparison is only meaningful because both sides come from the same reader.** §1's two
   hash rows are filled from `oracle-runner rig-state` (§3 items 6 and 7) and the sidecar's are
   written by the export path, and those two call the same code over the same directory and the same
   registry. If §1 was filled by hand, or with another tool, or by copying an earlier sidecar, this
   step tells you nothing: the first two disagree for a reason that is not drift, and the third
   agrees by construction. Re-run `rig-state` and re-fill §1 before reading anything into a
   mismatch.

5. **Re-run `export`.** It must report nothing to export: the backlog now sees a complete oracle.
   That is what makes an interrupted overnight run resumable rather than restartable, and it is one
   command to confirm.

6. **Record the result in §7.3**, including a failure. A failed first export is a finding about the
   rig and is worth more written down than repeated.

### 7.3 Result

**Not yet run.** No export has been produced on any rig; the runner has never met a licensed Excel.
Fill this in at commissioning, from the machine, in the same commit that ticks §3 item 11.

| Field | Value |
|---|---|
| Corpus id exported | |
| Baseline tree written | |
| PDF page count, and whether it matched the workbook | |
| Sidecar agreed with §1 on all four fields | |
| Re-run reported nothing to export | |
| Operator | |
| Date | |
