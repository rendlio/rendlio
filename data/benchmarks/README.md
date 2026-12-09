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
committed here is the exception that names itself — `2026-12-04.json`, written on the registered rig
under RE-1155, deliberately committed because the rig is the only place a population can be scored
at all and because a first measurement nobody can see is not a measurement. The section below says
what it is and what it is not.

The nightly is where it belongs and `.github/workflows/corpus-nightly.yml` does not run it yet: the
step ahead of it is `harness run --nightly`, which still exits 2, and a workflow step after a step
that exits 2 is a step nobody sees. **The reason has moved four times and is now two reasons.** It
used to be `docs/RUBRIC.md` §12's blank signature rows, and §12 was signed on 2026-11-27 (RE-1144);
then the unpinned `oracle.build` in `spec/harness-config.yaml`, and the rig was commissioned and the
build pinned the same day (RE-1143); then FS-13 §2.5's font-profile lock alone. What refuses now is:

- **`ms-fonts` is unregistered** — its committed lock records no font, so `harness score` stops at
  `FNT003` without opening a workbook and FS-13 §4.2's "both profiles" is one profile. Registering
  it needs `Aptos` on the rig, which is not installed. Still a precondition rather than an
  implementation.
- **the scoring pipeline does not survive the corpus** — a document whose page raster the allocator
  will not give raises an unhandled `Unable to allocate pixels for the bitmap` out of the
  rasteriser, and `ScoreAllAsync` walks the corpus in id order, so that document costs every
  document after it. The same shape also presents as unbounded time rather than a throw, depending
  on what else the machine is doing: a `--nightly` attempt spent 25 minutes on one document and had
  no cap to stop it. This one IS an implementation gap, it was found by running the thing, and it is
  filed with both symptoms. `docs/internal/fidelity/first-score/README.md` §4 has the trace and the
  ids.

Every verb of FS-13 §7 is still implemented; what the nightly waits on is a font on a machine and a
rasteriser that survives a document.

## What IS in here, and what it is not

`2026-12-04.json` is **the first fidelity score this project has ever taken over its own corpus**.
The full record, with the per-code counts and the ids that could not be scored, is
`docs/internal/fidelity/first-score/README.md`; this section is what a reader of the aggregate
itself needs.

**It replaced an earlier file of the same name, and both were real.** RE-1275 wrote one that morning
over the registered store's 35 confidential templates. `export-benchmarks` names the dated file
after the day it runs and excludes that stem from its own `previous` lookup, so a second run on one
day supersedes the first rather than chaining to it — which is why `run.previous` is `null` here and
why there is one file and not two. The two populations are disjoint: no file is in both.

**Its population is 349 files under one profile, all public tier, all scored by one engine build.**
`profiles.ofl-only.perFile` holds the same **349** rows and they are all `PUB-`, because FS-13 §1.6
admits a confidential file into aggregate counts and into nothing else. The counts name none of them
and the isolation guard reads the whole rendered document before a byte reaches this directory, so
that is a property of the file rather than a convention its author kept.

**The registered store's own scores are not in this document, and that is deliberate.** They were
taken under two earlier engine builds, and an aggregate reports one `engine{version}`; counting them
here would attribute one build's bands to another, which is the arm FS-13 `OPEN-32` names as wrong.
The population is one run. `docs/internal/fidelity/first-score/README.md` §9 has the whole of it,
including the guard that should have refused the first attempt and is filed separately.

**The numbers, so they are legible without opening the JSON:** bands A/B/C/D **57/96/16/180**,
acceptable **43.8 %**, G1 **110 of 217 = 50.7 %**, honest flagging **94 of 132 = 71.2 %**. It is a
low number and it was expected to be. 98.7 % of the 8,294 CRITICAL findings over the public tier are
three text-layer codes — `C-TEXT-NUM`, `C-TEXT-MISSING`, `C-TEXT-EXTRA`.

**`ms-fonts` is all zeroes and nulls, and that is the profile refusing rather than passing.** Its
lock records no font, so it is not the closed set of locked bytes FS-13 §2.5 requires and
`harness score --profile ms-fonts` stops at `FNT003` without opening a workbook. `files` is 0 and
every percentage under it is `null` — never 0 and never 100 — so a scoreboard reading this file gets
"no measurement" rather than "a measurement of zero". Registering the profile needs `Aptos` on the
rig, which is not installed; `font-profiles record` refuses with `FNT007` and says so.

**11 of the 360 public entries are not in it, and each is named rather than dropped quietly.** Ten
have no oracle because desktop Excel declined to print them (`HRN001` at export, `HRN002` at score) —
the Apache POI half of the mirror is a parser test-suite and holds files chosen to be malformed. One,
`PUB-0289`, could not be rasterised: an allocation failure in the rasteriser, filed as its own change.
No waiver was written for any of them; `spec/corpus-waivers.yaml` is still empty, because a waiver is
for a band regression and none of the eleven produced a band.

**The scoreboard's reproducibility claim is closer and not met.** FS-13 §1.7 requires the public tier
alone to satisfy the M1 coverage rule precisely so that the published scoreboard can be reproduced
from public data. The two things this file's predecessor named as missing — a public-tier oracle
export and a public-tier scored run — have both now happened, and the population is 91 % public. What
is still open is the M1 coverage rule itself, which RFC-0004 holds (FS-13 `OPEN-18`), and `ms-fonts`,
without which "both profiles" is one profile. Neither is closed by another edit here.

**Nothing here was gated.** FS-13 §4.2's band-regression gate belongs to `harness run --nightly`, and
that cannot complete over this corpus for the two reasons in "Who writes it" above. The bands in
`spec/corpus-baseline.json` are this run's, composed from the same `score.json` documents this file
aggregates; the first armed nightly is what will compare anything against them.

## Two consecutive runs

Each aggregate names the dated file that preceded it, in `run.previous` (FS-13 §5's amendment of
2026-11-22, RE-655). So a claim about consecutive nightly runs is checkable from these files alone:
open the newest, read `run.previous`, open that one, and compare the numbers a reader is judging by —
`profiles.<p>.g1.pct` and `profiles.<p>.honestFlagging.pct` are the two the M1 evidence pack quotes,
and both are copied from here rather than recomputed.

**Two runs on one day are one file, and the second one wins.** The lookup excludes the day's own
stem, so a re-run overwrites its dated file and points `previous` at the newest stem strictly before
it — never at itself. That is what makes a re-run idempotent rather than self-chaining, and it is not
hypothetical: it happened on the first day this directory held anything, 2026-12-04, when RE-1155's
corpus-wide aggregate replaced RE-1275's store-only one. The consequence to know before relying on a
history: **a day's file is that day's LAST run, not its first**, so a chain read backwards through
`previous` is one row per day and not one row per run.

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
