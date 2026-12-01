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
(FS-13 §1.2, §5.1). A developer can run it over a local run tree, and should not commit the result.

The nightly is where it belongs and `.github/workflows/corpus-nightly.yml` does not run it yet: the
step ahead of it is `harness run --nightly`, which still refuses over any corpus with exit 2, and a
workflow step after a step that exits 2 is a step nobody sees. The reason moved twice on 2026-11-27.
It used to be `docs/RUBRIC.md` §12's blank signature rows, and §12 was signed (RE-1144); then it was
the unpinned `oracle.build` in `spec/harness-config.yaml`, and the rig was commissioned and the
build pinned the same day (RE-1143). What refuses now is the gate behind both — FS-13 §2.5's
font-profile lock, with `ms-fonts` unregistered and its committed lock recording no font. So the
wiring still waits on a precondition rather than
on an implementation — every verb of FS-13 §7 is implemented — and it is the same precondition the
first dated file in here waits on, so one act still clears both.

## Nothing is in here yet, because no export has run

There is no aggregate in this tree because nothing has been scored to aggregate. That is now the
whole of the reason, and it is a smaller one than it used to be.

Until 2026-11-27 the reason was a **rule**: `docs/RUBRIC.md` v1.0.0 §12 carried three blank signature
rows, and the rubric is signed **before** any fidelity result exists — precisely so that it can never
be adjusted to fit one — so no aggregate over corpus files could be produced or circulated at all.
§12 was signed on that date (RE-1144) and the rule is discharged. It was never a matter of anybody
remembering it: `export-benchmarks` checks the signature gate before it resolves the corpus root and
before it opens a single score document, that gate is still there, and setting `rubric.signedDate`
back to null in `spec/harness-config.yaml` re-arms it exactly as it was.

What stops a first file today is a **fact**: the `ms-fonts` font profile is unregistered — its
committed lock records no font, so it is not the closed set of locked bytes FS-13 §2.5 requires —
and `harness score` refuses every corpus file two gates further on (§2.5) with the same exit code
2 — and an export with no `score.json`
under `runs/` refuses for a reason of its own rather than writing an empty scoreboard. The first
`<yyyy-MM-dd>.json` committed here follows the first clean scored run, and this section is rewritten
in the same change that commits it.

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
