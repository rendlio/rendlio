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
step ahead of it is `harness run --nightly`, which refuses over any corpus with exit 2 while
`docs/RUBRIC.md` §12 carries three blank signature rows, and a workflow step after a step that exits
2 is a step nobody sees. So the wiring waits on the signature rather than on an implementation —
every verb of FS-13 §7 is implemented — and it waits on exactly the precondition below that the
first dated file in here waits on, so one act clears both.

## Nothing is in here yet, and that is a rule rather than a gap

`docs/RUBRIC.md` v1.0.0 §12 carries three blank signature rows. The rubric is signed by the steering
group **before** any fidelity result exists, precisely so that it can never be adjusted to fit one, so
no aggregate over corpus files may be produced or circulated while those rows are blank. That is
mechanical, not remembered: `export-benchmarks` checks the signature gate before it resolves the
corpus root and before it opens a single score document, and refuses with exit code 2 naming the gate
(FS-13 §3.1's rubric-signature gate, §4.2's exit codes). The first `<yyyy-MM-dd>.json` committed here
is therefore a post-signature act, and no run in this repository can produce one before then.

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

## Determinism

Two exports of one run tree write identical bytes but for `generatedAtUtc`. Key order is fixed,
`perArea` carries the thirteen feature areas of FS-00 §7 in that section's order whether or not the
run tagged a file in each, percentages are rounded once here to one decimal, and the file is UTF-8
with LF endings, no BOM and one trailing newline. `schema.md` states the rest.
