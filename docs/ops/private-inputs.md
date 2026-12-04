# Private acceptance inputs — the register

FS-13 §1.1 keeps the corpus out of git and §1.6 keeps the confidential tier out of every public
artefact, so a workbook a local acceptance run measures exists only on the machine that holds it.
`tools/zoo-sweep/README.md` §2 already says where such a thing lives — third-party datasets go under
`$env:USERPROFILE\datasets\`, outside every checkout, and no dataset file is ever copied into this
repository. That convention is not restated here and is not changed here.

What was missing is the **register**: one place that says which sets exist, where each one is, and
the one number that tells whether a directory found later is that set or merely looks like it. This
file is that register, and the rules that come with it.

It is shaped after `docs/ops/confidential-store.md` and `docs/ops/oracle-rig.md`, deliberately —
same machine, same operator, and an operator reading one of the three should not have to learn a
third layout.

**This file is published.** It therefore carries per-set **aggregates only** — a count, a byte total
and one set digest — and never a file name or a per-file hash. FS-13 §1.6's own wording is the rule:
confidential files may appear "only as counts inside aggregate percentages, never per-file rows".
The per-file identities live in the manifest, in the store, beside the files they identify.

## 0. Precedence

| Document | Role |
|---|---|
| **FS-13 §1.1, §1.6** | The **requirement** — what may be committed, and what a confidential file may appear in. Normative. |
| `tools/zoo-sweep/README.md` §2 | The **convention** — third-party datasets live under `$env:USERPROFILE\datasets\`, outside every checkout. |
| `docs/ops/confidential-store.md` | The **store** record: where confidential material lives on this machine, and the KILL-clause obligations that come with it. A manifest is confidential material. |
| This file | The **register** — the sets, their locations, their digests, and the standing rules below. |

Where this file and FS-13 §1.6 disagree, **§1.6 wins.**

## 1. The standing rules

1. **A private input set is registered here, at a location the convention above allows.** Moving a
   set is an edit to its row in §2, in the same change as the move.
2. **A temporary directory is never a registered location.** Not `%TEMP%`, not `$env:TEMP`, not
   `/tmp`. This rule was bought rather than assumed — RE-1206 staged a working copy of its
   acceptance battery under `%TEMP%\rtb06real\in\`, its own record named the risk in those words
   ("it is a `TEMP` directory: nothing protects it"), and by 2026-11-29 that tree was gone. §5 has
   what it cost and what it did not.
3. **A copy taken for one measurement is a copy.** It is not a location, it is not registered, and
   nothing may cite it as the home of anything. Cite the registered location and the set digest.
4. **Identity is a manifest, and the manifest is not in this repository.** One line per file —
   `<sha256>  <length>  <name>` — written and re-checked by `tools/private-inputs/private-inputs.ps1`
   and kept in the store's `legal/` tree, which FS-13 §1.3 rule 4 makes the place file identities may
   be written. What comes back here is its **set digest**: the SHA-256 of that manifest text, which
   names nothing and identifies everything.
5. **A restored copy is verified, never assumed.** A directory that reproduces the digest is the
   registered set, name for name and byte for byte. One that does not is a different set, and the
   tool names the files that disagree.

Rule 4 binds this register. It does not reach backwards: two merged records in the published tree —
an internal design note and an internal design note
— already name one workbook of the 2026-11-27 set each, the first with its size and hash and the
second with neither. They are left as they are. The first is also the reason a re-run of RE-1206's
measurement can still identify the single file it needs without opening the manifest.

## 2. Registered sets

| Set | Location | Files | Bytes | Set digest |
|---|---|---|---|---|
| templates-2026-11-27 | `C:/Users/dev/datasets/staging/templates-2026-11-27` | 36 | 3314620 | `df9ef9b60e78d60499c3ccd60effaa6b6557cb9d16dae1e6ae612112dec97aa7` |

**templates-2026-11-27** — the 35 spreadsheet-gallery templates the operator saved through desktop
Excel's New pane on 2026-11-27, plus the `PROVENANCE.md` written when they were moved out of
a repository lane that could not hold them. 36 files in all, which is why the count column says 36
where every other record of this batch says 35. Authored by Excel for Microsoft 365 build
16.0.20326 on `DEV-PC`, en-US. Not redistributable — the gallery terms permit use and not
redistribution, and one of the 35 is a third-party template under private-use terms — so none of it
may be committed, copied into a fixture, or uploaded anywhere.

Registered 2026-12-02, read off the directory on that date. Its manifest is
`C:/rendlio-store/legal/private-inputs/templates-2026-11-27.manifest.json`; the store is the one
`docs/ops/confidential-store.md` registers, and the manifest carries that tree's KILL clause with the
rest of it.

What has measured this set: RE-1206's column-fit acceptance (`tools/column-fit/`), whose reading is
recorded in an internal design note, and the pagination reading in
an internal design note. RE-1156's decomposition has more of it coming —
the set is the candidate list for its confidential-tier intake batch, and the manifest is the hashing
that batch's evidence step would otherwise do by hand.

## 3. Verifying a copy

```powershell
# Is what is on disk the registered set? Manifest and digest, both, from the store.
pwsh -File tools/private-inputs/private-inputs.ps1 -Verify `
     -Path "C:/Users/dev/datasets/staging/templates-2026-11-27" `
     -Manifest "C:/rendlio-store/legal/private-inputs/templates-2026-11-27.manifest.json" `
     -ExpectedDigest df9ef9b60e78d60499c3ccd60effaa6b6557cb9d16dae1e6ae612112dec97aa7

# A copy found somewhere else, with no manifest to hand: the digest alone settles it.
pwsh -File tools/private-inputs/private-inputs.ps1 -Digest -Path <dir>
```

Exit 0 is "this is the registered set". Exit 1 names every file that differs and why. Exit 2 is the
input being unusable — no such directory, a subdirectory inside the set, an unreadable manifest —
and is never a verdict about the bytes.

`tools/private-inputs/README.md` is the instrument's own documentation, including the digest recipe
and how to re-derive a digest without the script.

## 4. What is registered here is not protected here

Registration is a record, not a backup, and the gap is worth stating plainly:

1. **One machine, one copy.** No set below is mirrored anywhere. The register makes a loss
   *detectable and describable* — which copy went, and whether a replacement is the same bytes — and
   does nothing to prevent one. A second copy is an operator decision and is not made here.
2. **A registered location can still be emptied.** `datasets/staging/` is the operator's own staging
   area and is named as what it is. Nothing sweeps it on a schedule, which is the whole difference
   from `%TEMP%`, but it is inside the user profile — unlike the store — and it is a staging area by
   intent: the 2026-11-27 set is there because that is where the convention put it and where
   RE-1275's intake expects to find it, not because staging is a home.
3. **Nothing gates this.** No test can hash a file that is not in the repository, so no gate can tell
   you a registered set has gone. `tests/Rendlio.Harness.Cli.Tests/PrivateInputsRecordTests.cs` holds
   this record's *shape* and its redaction — one aggregate digest per set, no file name, no temporary
   location — and it runs the instrument's own control. The bytes are checked only when someone runs
   §3.

## 5. What the RE-1206 sweep actually cost

Recorded here because the next contributor to read that the battery "was swept" should get the correction
with it. On 2026-11-29 the `%TEMP%\rtb06real\` tree — a working **copy** of this set, staged for one
measurement — was gone, and the search that established it did not reach `datasets/staging/`, so the
set was reported lost. It was not. On 2026-12-02 all 36 files were read in the location registered
above, and the acceptance workbook re-hashed to exactly the size and SHA-256 that RE-1206's record
and RE-1158's independent reading of the same workbook both state.

So the loss was a copy, the measurement was never in danger, and the defect was narrower than it
looked: the location was in the tree the whole time — the second design note names it, and so does the
set's own `PROVENANCE.md` — but nothing collated it, and nothing anywhere said what the set hashed
to. A missing copy and a missing set therefore read the same. That is the hole this file closes.
