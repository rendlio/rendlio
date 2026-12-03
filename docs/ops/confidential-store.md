# Confidential store — registration record

FS-13 §1.6 requires the confidential corpus to be held somewhere with stated storage, stated access
and a stated deletion route. This file is the **registration record** for the place that is actually
holding it, and the standing rules that belong with the record.

It is shaped after `docs/ops/oracle-rig.md`, deliberately: the machine registered below is the same
machine, and an operator reading one of the two records should not have to learn a second layout.

**Status: registered 2026-11-28, not hardened.** The store is the operator's own workstation,
`DEV-PC` — the rig of `docs/ops/oracle-rig.md` §1. §1 below is complete apart from one row
that could not be read without elevation and says so. **Registered is not hardened**, and §3 is the
list: there is no Azure container, no RBAC to a managed identity, no access logging, no separate
runner and no confidential band baseline. None of those is waived.

## 0. Precedence

| Document | Role |
|---|---|
| **FS-13 §1.6** | The **requirement**. Normative. |
| `docs/ops/oracle-rig.md` | The **rig** record — the same machine, registered for a different purpose (FS-13 §2.1). Where a machine fact appears in both, §1 of that file is the one the `oracle.json` sidecars cross-check against. |
| This file | The **record** — what was registered as the confidential store, plus the standing rules that belong with it. |

Where this file and FS-13 §1.6 disagree, **§1.6 wins**. Moving the store — to another directory or
another machine — is an edit to `spec/harness-config.yaml`'s `confidentialRunner` block *and* to §1
below in the same change; `ConfigTests` holds the pin, this record and the rig record equal, so a
move that touches only one of the three reddens.

## 1. Registration record (FS-13 §1.6, as amended 2026-11-28)

FS-13 §1.6 registers storage and access. What has to be written down is where the confidential files
physically are, what protects them there, who can reach them, and what was actually *read* off the
machine to establish each of those.

**The workstation ruling (2026-11-28, RE-1274, on the operator ruling recorded against RE-1156).**
FS-13 §1.6 describes an Azure Blob container with RBAC and access logging, reached by a dedicated
confidential runner. None of that exists. The operator's decision is to register the workstation as
the confidential store instead, on the same reasoning §2.1's own workstation ruling records: the
alternative had already been tried and the result was a tier that could not be onboarded at all, so
`OPEN-5` blocked the first confidential file indefinitely and `OPEN-16` had no destination to name.
A registered store that is honest about what it is beats an unregistered one that is ideal. What the
ruling does **not** do is call the container's requirements met; §3 is where they sit.

| Field | Value | Why it is registered |
|---|---|---|
| Machine name | DEV-PC | The machine that IS the store. `spec/harness-config.yaml`'s `confidentialRunner.machine` is compared to this machine's own name once per run, and a match is what admits a `CNF-` id to a verdict or to an artefact inside the store. Must equal `docs/ops/oracle-rig.md` §1's "Machine name" row — `ConfigTests` holds the three equal. |
| Store path | `C:/rendlio-store` | `confidentialRunner.store`. Rooted, and **outside every checkout**: worktrees are created and removed under automation, so a confidential mirror inside one would be deleted with it, and §1.6's KILL clause needs one known location to delete from. Outside the user profile too, so no cloud-sync root can contain it — see the row below. |
| Layout under it | `corpus/confidential/CNF-nnnn/`, `legal/`, `oracle/<build>-<channelCode>/`, `runs/<engineVersion>/<profile>/CNF-nnnn/`, `battery/` | FS-13 §1.2's amended layout block. `legal/` is THE confidential legal store of §1.3 rule 4; `oracle/` is `OPEN-16`'s answer, keyed exactly like the public tree; `battery/` is reserved and nothing reads it yet. |
| Volume | Disk 1, partition 3, `C:`, NTFS, label `Windows`, 952.6 GiB | Read 2026-11-28 with `Get-Volume -DriveLetter C` and `Get-Partition -DriveLetter C`. The store is not on a volume of its own, which is part of why §3's hardening items are open. |
| BitLocker state | **NOT READ — the reading was refused, and the refusal is recorded rather than a state being assumed.** | See the provenance note below. FS-13 §2.1 rule 5 requires BitLocker on because "the confidential corpus (FS-13 §1.6) touches this disk", and this row is where that requirement's evidence belongs. §3 item 1 carries it. |
| Cloud-sync agents | OneDrive is **installed** (`C:\Users\dev\AppData\Local\Microsoft\OneDrive`) and is **not configured and not running**: `HKCU\Software\Microsoft\OneDrive\Accounts` holds no account, `%LOCALAPPDATA%\Microsoft\OneDrive\settings` is empty, no user shell folder is redirected into it, and `OneDrive.exe` was not running. Its nominal root is `C:\Users\dev\OneDrive`, which does **not** contain the store. No Dropbox, Google Drive or Box client is installed. | FS-13 §2.1 rule 6 — "no cloud-sync client over the corpus or oracle working directories" — and the direct reason the store path is outside the user profile: a root under `C:\Users\dev\` could be brought inside a sync scope by a setting nobody re-read. Read 2026-11-28 by enumerating processes, the install directories and the registry keys above. |
| Access | The operator's own Windows profile on that machine. No service account, no share, no network path. | FS-13 §1.6 asks for RBAC restricted to a runner's managed identity plus at most three named maintainers. This is not that; it is one named human on one machine, recorded as what it is. §3 item 2. |
| Blob upload for `CNF-` | **Disabled by construction.** There is no container, no SAS token, no storage account and nothing to upload to; `spec/harness-config.yaml` carries no secret and never will. | §1.6's storage bullet, read against what exists. The absence is the control here, which is worth stating because it is the kind of control that stops being one the moment somebody adds a connection string. |
| Operator | Dimitrie Vatra | The person accountable for the store, and the person whose profile the access is. |
| Registered on | 2026-11-28 | ISO date. |

**Where each value came from, and the one that is missing.** Volume, partition, sync agents, store
path and machine name were read off this machine on 2026-11-28 with the commands named in their
rows. **BitLocker was not read**, and no value is recorded for it: three readings were attempted and
all three were refused for want of elevation —

```
> manage-bde -status C:
BitLocker Drive Encryption: Configuration Tool version 10.0.26100
Copyright (C) 2013 Microsoft Corporation. All rights reserved.

ERROR: An attempt to access a required resource was denied.

Check that you have administrative rights on the computer.

> Get-BitLockerVolume -MountPoint C:
Access denied

> Get-CimInstance -Namespace root/cimv2/security/MicrosoftVolumeEncryption -ClassName Win32_EncryptableVolume
Access denied
```

taken 2026-11-28 in a non-elevated session (`IsInRole(Administrator)` returned `False`). An
unelevated session cannot answer this question, so the row is empty rather than filled with a
plausible value: FS-13 §2.1 rule 5 is a requirement about the disk, and a record that asserted
encryption nobody read would be exactly the "half-filled record that reads as commissioned" the rig
record warns about. **The fix is one elevated command** — run `manage-bde -status C:` from an
elevated prompt, paste its output into the row above with the date, and tick §3 item 1.

## 2. The standing rules

FS-13 §1.6's bullets, restated in the order an operator meets them. They are not advice: a run that
breaks one of them produces artefacts that must be deleted rather than kept.

1. **Confidential files live in the store and are processed on the registered machine.** Nowhere
   else is the store — not a git checkout, not a worktree, not a copy under `%TEMP%`. A
   `confidential/` directory inside a checkout is refused with HRN008 on every machine, including
   this one, and that refusal is the rule rather than a nicety: a checkout is removed.
2. **They never appear in public CI logs, artefacts, or the scoreboard.** Scoreboard aggregates may
   include confidential files **only as counts inside aggregate percentages, never per-file rows**.
   `data/benchmarks/` is not inside the store under any configuration, so this holds by the same
   isolation guard rather than by a second rule.
3. **Any harness invocation that would copy a `CNF-` file outside the confidential paths aborts with
   HRN008**, and since 2026-11-28 "outside the confidential paths" means outside the store. A
   `--report` written anywhere else on this machine is refused and names the store in the refusal.
4. **KILL clause, verbatim from FS-13 §1.6:** *"if the venture is killed, every confidential file is
   deleted within 30 calendar days (blobs plus oracle PDFs plus run artefacts), with a deletion
   record (file id, deletion date, operator) written to `legal/deletions/`, unless the contributor
   re-consents in writing to continued retention."* On this registration "blobs plus oracle PDFs
   plus run artefacts" is the whole of `C:/rendlio-store` — corpus, oracle, runs and battery — which
   is the one thing having a pinned store root buys: there is a single location to delete, and it is
   written down here and in `spec/harness-config.yaml`. The deletion record path is unchanged and is
   a **repo** path: `legal/deletions/`, committed, naming ids and dates and never contents.
5. **Re-consent, verbatim from FS-13 §1.6:** *"contributors are re-contacted at each milestone gate
   that materially changes usage (first use in competitor benchmarking requires explicit consent)."*
   `harness competitors` reads no store on any machine, so that first use cannot happen by accident.
6. **Hands off the store while a run executes**, for the reason `docs/ops/oracle-rig.md` §2 rules 1
   to 3 give about the rig: it is the same machine, and a confidential scoring run holds it.
7. **No secret ever enters `spec/harness-config.yaml`.** A machine name and a directory are not
   credentials. The moment a connection string or a SAS token would be needed, this record's §3 is
   what has to move first.

## 3. What is NOT met

Nothing in this list is waived. Each item is a requirement of FS-13 §1.6 (or of §2.1 where the disk
is concerned) that the registration above does not satisfy.

- [ ] **1. BitLocker state read and recorded.** §2.1 rule 5 requires BitLocker on because the
      confidential corpus touches this disk. The reading was attempted on 2026-11-28 and refused for
      want of elevation — the three refusals are pasted in §1. Until an elevated
      `manage-bde -status C:` is run and its output recorded in §1's row, the requirement is
      **unverified on this machine**, which is a different statement from unmet and is recorded as
      the first of these for that reason.
- [ ] **2. Azure Blob container `corpus-confidential`, with encryption at rest.** Does not exist.
      FS-13 §1.6's first bullet names it; what is registered instead is a directory on one
      workstation.
- [ ] **3. RBAC restricted to a CI runner's managed identity plus at most three named maintainers.**
      Not applicable to what exists — access is one operator's Windows profile — and therefore not
      met. There is no managed identity because there is no container and no runner.
- [ ] **4. Access logging.** Nothing records who opened a confidential file, or when. §1.6 requires
      it of the container; a local directory has no equivalent in place.
- [ ] **5. A dedicated confidential runner.** §1.6 says confidential files "are processed only on
      the dedicated confidential runner and the oracle VM". There is no such runner. What the
      2026-11-28 ruling provides instead is that a run can be *told* which world it is in — the
      machine pin, compared once at dispatch — which is `OPEN-15`'s answer and not a runner.
- [ ] **6. A confidential band baseline.** `spec/corpus-baseline.json` is committed, so it cannot
      hold a `CNF-` row without becoming the per-file record §1.6 forbids. A confidential file can
      now be *scored* on this machine; it still cannot be *gated*, because `run --nightly` and
      `rebaseline` read no store. **FS-13 `OPEN-34`** carries where such a baseline would live.

### 3a. What the fidelity battery adds to this list, and what it does not

**Added 2026-12-02 (RE-1277, on the operator ruling recorded against RE-1156, item 4).** FS-13 §1.8
puts a fourth population under this store — `<store>/battery/<runId>/` — and it is neither met nor
unmet here, because it is not a requirement of §1.6: it is a new use of the store, admitted by the
same ruling that registered it. What it does to this record is add one risk, and the risk is stated
rather than listed as an outstanding item, because nothing in this repository can close it.

**Desktop Excel's own file parser is exposed to web-crawled input on this workstation, and this
workstation is also the confidential store.** §1.8 screens what reaches the rig — macro-free by
container inspection, `ParseOk` under FS-12 §5's default limits, and §2.2's pinned
`AutomationSecurity = ForceDisable` — and those three conditions reduce what the parser sees. They
do not make it safe. A malicious file that is macro-free, that this engine's guarded reader accepts,
and that then exploits Excel would be executing on the machine that holds the confidential corpus,
the oracle baselines and the operator's own data. That is the trade the ruling takes. FS-13 §2.1 and
`docs/ops/oracle-rig.md` §2 rule 10 carry the same statement, each worded for its own section, and
FS-13 §2.1 governs where they differ — this is a record and that is the requirement.

**What the battery does NOT change about the rows above.** It uploads nothing, so item 2 is
untouched; it adds no identity to any committed file, so item 6 is untouched; and its own artefacts
are inside the store by construction, so the KILL clause of §2 reaches them with no new location to
remember. Its aggregate is the one thing that leaves, and `HRN022` refuses one that names a file, a
path, a digest, this machine or this account.

## 4. Re-taking this record

A row here is re-taken the way §1 of the rig record is re-taken: read off the machine in front of
you, dated, and re-takeable by the command its own row names. A row copied from another machine, or
from an earlier version of this file, is not a reading.

The three equalities `ConfigTests` enforces, so that a move cannot be half-applied:

| This record | Must equal |
|---|---|
| §1 "Machine name" | `spec/harness-config.yaml` → `confidentialRunner.machine` |
| §1 "Machine name" | `docs/ops/oracle-rig.md` §1 → "Machine name" |
| §1 "Store path" | `spec/harness-config.yaml` → `confidentialRunner.store` |
