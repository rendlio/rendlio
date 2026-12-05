# `data/benchmarks/` — the fidelity scoreboard's data

The committed tree FS-13 §5 writes and the marketing-site build reads. One dated file per nightly
run, plus a pointer at the newest:

```
data/benchmarks/
  README.md        this file
  schema.md        the aggregate's fields, one row each
  <yyyy-MM-dd>.json  one nightly run's aggregate (FS-13 §5.1)
  latest.json      a byte-for-byte copy of the newest dated file
```

`latest.json` is a **copy**, not a symlink and not a summary: a site build that read a pointer would
have to resolve it, and a summary would be a second document nobody diffs. Writing the dated file and
then overwriting `latest.json` with the same bytes means the two can never say different things, and
a reader who wants history walks the dated files.

## Who writes it

Nothing writes here by hand. The one producer is

```bash
dotnet run --project tests/Rendlio.Harness.Cli -- export-benchmarks
```

which aggregates the `runs/<engineVersion>/<profile>/<id>/score.json` documents `harness score` wrote
(FS-13 §1.2, §5.1). A developer can run it over a local run tree, and should not commit the result:
an aggregate over whatever happened to be scored on one machine is not a nightly. The one aggregate
committed here to date is the exception that names itself — `2026-12-04.json`, written on the
registered confidential store under RE-1275, deliberately committed because the store is the only
place its population can be scored at all and because a first measurement nobody can see is not a
measurement. The section below says what it is and what it is not.

The nightly is where it belongs and `.github/workflows/corpus-nightly.yml` does not run it yet: the
step ahead of it is `harness run --nightly`, which still refuses over any corpus with exit 2, and a
workflow step after a step that exits 2 is a step nobody sees. The reason moved twice on 2026-11-27.
It used to be `docs/RUBRIC.md` §12's blank signature rows, and §12 was signed (RE-1144); then it was
the unpinned `oracle.build` in `spec/harness-config.yaml`, and the rig was commissioned and the
build pinned the same day (RE-1143). What refuses now is the gate behind both — FS-13 §2.5's
font-profile lock, with `ms-fonts` unregistered and its committed lock recording no font. So the
wiring still waits on a precondition rather than
on an implementation — every verb of FS-13 §7 is implemented.

## What IS in here, and what it is not

`2026-12-04.json` is the first aggregate this tree has ever held. It was written by the command above
on the registered confidential store (RE-1275), and every number in it is worth reading against what
the file does **not** contain.

**Its population is 35 confidential files under one profile.** `profiles.ofl-only.files` is 35 —
the third-party template batch taken into FS-13 §1.6's registered store on 2026-12-04 — and
`profiles.ofl-only.perFile` is `[]`, because §1.6 admits a confidential file into aggregate counts
and into nothing else. The counts name none of them and the isolation guard reads the whole rendered
document before a byte reaches this directory, so that is a property of the file rather than a
convention its author kept.

**`ms-fonts` is all zeroes and nulls, and that is the profile refusing rather than passing.** Its
lock records no font, so it is not the closed set of locked bytes FS-13 §2.5 requires and
`harness score --profile ms-fonts` stops at `FNT003` without opening a workbook. `files` is 0 and
every percentage under it is `null` — never 0 and never 100 — so a scoreboard reading this file gets
"no measurement" rather than "a measurement of zero". Registering the profile needs `Aptos` on the
rig, which is not installed; `font-profiles record` refuses with `FNT007` and says so.

**The public tier's oracles are still unexported.** There is no public-tier score in this aggregate
because there is no public-tier oracle: `oracle/<build>-<channelCode>/` holds this batch's 35
baselines and nothing else, and the 360-entry public mirror has never been through the rig. So
`g1.denominator` is 0 under both profiles — RUBRIC §7.1's denominator counts corpus files all of
whose tags are M1, and every file in this aggregate carries at least one tag beyond it.

**The scoreboard's reproducibility claim is NOT met by this file.** FS-13 §1.7 requires the public
tier alone to satisfy the M1 coverage rule precisely so that the published scoreboard can be
reproduced from public data; an aggregate whose whole population is confidential cannot be
reproduced by anybody outside the registered machine. This file is a measurement, and a real one,
but it is not yet the scoreboard M2 publishes. What closes the gap is a public-tier oracle export
and a public-tier scored run, not another edit here.

## Two consecutive runs

Each aggregate names the dated file that preceded it, in `run.previous` (FS-13 §5's amendment of
2026-11-22, RE-655). So a claim about consecutive nightly runs is checkable from these files alone:
open the newest, read `run.previous`, open that one, and compare the numbers a reader is judging by —
`profiles.<p>.g1.pct` and `profiles.<p>.honestFlagging.pct` are the two the M1 evidence pack quotes,
and both are copied from here rather than recomputed.

The aggregate does **not** carry a boolean saying a run was clean. The thing that decides that is
FS-13 §4.2's band-regression gate over `spec/corpus-baseline.json`, which belongs to
`harness run --nightly`; a field filled in from a gate that had not run would be an assertion this
export cannot make.

## Confidential files

FS-13 §1.6 admits a confidential corpus file into aggregate percentages and nowhere else. The
per-file rows in `profiles.<p>.perFile` are public-tier only, and every document written here is
scanned for a `CNF-` id before a byte of it reaches the disk — a match aborts the run with `HRN008`
rather than producing a file that would have to be un-published.

**That holds on the registered confidential store too, and by the same guard.** Since 2026-11-28
(RE-1274) a run on the machine `spec/harness-config.yaml`'s `confidentialRunner` pins may score the
confidential tier and `export-benchmarks` walks its run tree beside `paths.runs` — so a confidential
file reaches the counts here, which is exactly what §1.6 admits. What it cannot reach is a row: this
directory is not inside the store under any configuration, so the destination rule refuses a `CNF-`
id here on every machine. The aggregate counts them and names none of them, and no second rule was
needed to make that true.

## Determinism

Two exports of one run tree write identical bytes but for `generatedAtUtc`. Key order is fixed,
`perArea` carries the thirteen feature areas of FS-00 §7 in that section's order whether or not the
run tagged a file in each, percentages are rounded once here to one decimal, and the file is UTF-8
with LF endings, no BOM and one trailing newline. `schema.md` states the rest.
