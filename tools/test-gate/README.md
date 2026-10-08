# `tools/test-gate` — did the test run actually cover the suite?

`dotnet test rendlio.sln` cannot be read off its own summary. **A project whose test host crashes
mid-run still prints `Passed!  - Failed: 0, Passed: N, Skipped: 0`** for the batches that had
already reported, and the abort line lands dozens of lines earlier in a twenty-five-assembly log.
Every other assembly prints `Passed!` too, so a run that lost hundreds of tests reads as green to
anything — a person or a script — that greps the summary lines.

This tool reads the TRX files the run left behind instead, where the same crash is a plain
`ResultSummary/@outcome="Failed"` sitting on top of clean counters, and cross-checks the assemblies
that reported against `spec/test-assemblies.json`, which is the only place that knows what *should*
have reported. `dotnet test` says whether the tests that ran passed; this says whether they ran.

It does **not** run the tests. No `Process.Start`, no network, no clock, no randomness — the
discipline `src/Rendlio.*` is held to by RENDLIO001/002 and the other tools keep voluntarily. It
reads what a run left behind, so the same verdict can be re-derived from an archived results
directory and the suite can drive it in-process.

## Invocation

```
test-gate <check|update> [--results <dir>] [--repo-root <dir>]
```

| Option | |
|---|---|
| `--results` | Where the TRX files are, searched recursively. Defaults to `artifacts/test-results` under the repo root. |
| `--repo-root` | Otherwise the nearest ancestor of the working directory holding `rendlio.sln`. |

The two-command gate, locally and in CI:

```bash
dotnet test rendlio.sln --no-build --logger trx --results-directory artifacts/test-results
dotnet run --project tools/test-gate -- check
```

Run the second one **even when the first exits non-zero** — that is the case where it has the most
to say, because it names the assembly that went missing instead of leaving it in the log.

Two things to know locally, neither of which can arise in CI's fresh workspace:

* **Give the run an empty results directory.** `dotnet test` adds to `--results-directory`, it does
  not clear it, so a second run leaves two results per assembly and the gate refuses the directory
  (`TRN009`). Deliberately so — with two runs mixed together no count in it belongs to a single one.
  `rm -rf artifacts/test-results` first, or point each run somewhere new.
* **The manifest describes a *full* run.** Checking a project-scoped run's results against it
  reports the other twenty-four assemblies missing, correctly and uselessly. Run `check` after a
  solution-wide run; for one project, `dotnet test <project>` already tells you what you need.

| Exit | |
|---|---|
| 0 | Every declared assembly reported, none aborted, none short, none failed. |
| 1 | A finding (`TRN001`, `TRN003`–`TRN009`, `TRN011`, and an invalid `TRN010`). |
| 2 | The manifest or a results file could not be read at all (`TRN002`, an unreadable `TRN010`). |
| 3 | Usage error. |
| 4 | Unforeseen; the stack trace goes to stderr. |

## What it checks

| Code | |
|---|---|
| `TRN001` | No `.trx` under the results directory. A gate that passes on an empty directory is worse than no gate — it prints a green line saying the suite was covered. |
| `TRN002` | A results file is not readable XML, or carries no `<ResultSummary>`. |
| `TRN003` | **A run did not complete and no failing test explains it** — `ResultSummary/@outcome` is not `Completed` while `failed` is `0`. The crash detector; see below for why both halves are needed. |
| `TRN004` | A results file reported no test result, so nothing in it says which assembly it covers. What a host that dies before its first batch leaves. |
| `TRN005` | A declared assembly produced no results at all. Nothing in the results directory can say so, which is why the expected set is committed rather than inferred. |
| `TRN006` | An assembly executed fewer tests than the manifest records. |
| `TRN007` | Results for an assembly the manifest does not declare — nothing floors it, and its absence from a later run would go unnoticed. |
| `TRN008` | An assembly reported failing tests. Reported last, so one command is the whole verdict. |
| `TRN009` | Two results files claim the same assembly, so the directory holds more than one run and no count in it belongs to a single one. |
| `TRN010` | The manifest is missing, unparseable, empty, unsorted, or has a duplicate or malformed row. |
| `TRN011` | An assembly that did not run out of a target framework directory — a RID-scoped or re-rooted run. There is no row it can be matched to, so neither command may quietly skip it. |

Findings come in reading order: an abort explains a short count and a missing assembly explains
both, so the cause is met before the symptom.

## `spec/test-assemblies.json`

One row per assembly **and target framework** a full run executes:

```json
{ "assembly": "Rendlio.Ooxml.Tests", "framework": "net8.0", "minimumExecuted": 2251 }
```

Per TFM rather than per project because the reported anomaly had one project's two frameworks
disagree with each other inside a single run.

`minimumExecuted` is a **floor, not an equality**. Adding tests never needs a manifest edit — a
manifest that taxed writing tests would be deleted within a month. Removing or skipping one does,
and that is the point: a shrinking suite should be a diff a reviewer sees rather than a number
nobody was watching. Refresh it from a run that came back clean:

```bash
dotnet run --project tools/test-gate -- update
```

`update` refuses to record anything from a run that aborted, failed, read an empty directory, or
carried a file it cannot turn into a row (`TRN004`, `TRN011`). A floor taken from a run that had
already lost an assembly would bless the loss permanently, which is the one way this tool could be
worse than no tool.

The last of those was a real defect, found in review: the refusal list and the row-builder were two
filters that had to agree and did not, so a report the builder dropped but the list did not block was
recorded as nothing at all — and a directory of them wrote `"assemblies": []` over the committed file
and exited 0. `Gate.Derive` now returns the rows *and* what it could not account for, so there is no
second list to keep in sync.

The row *set* is not maintained by hand either way:
`tools/test-gate.Tests/RealRepositoryTests.cs` derives it from `rendlio.sln` on every test run — every
project referencing `Microsoft.NET.Test.Sdk`, once per TFM — and reddens on any disagreement in
either direction. A test project added without a row would never be floored, and its later
disappearance would be invisible because nothing expected it.

## How the crash was reproduced

Two throwaway projects in one solution, on this repo's own toolchain (.NET SDK 10.0.301, xunit
2.9.3, `Microsoft.NET.Test.Sdk` via the repo's central pins):

* `goodprobe` — one passing test.
* `crashprobe` — 300 trivial theory rows plus one `[Fact]` that sleeps and then calls
  `Environment.FailFast`, so the host dies after the first batches have reported.

`dotnet test probe.slnx --logger trx` produced, in this order:

```
Passed!  - Failed:     0, Passed:     1, Skipped:     0, Total:     1 - goodprobe.dll (net10.0)
The active test run was aborted. Reason: Test host process crashed : Process terminated.
        …44 lines of stack trace…
Passed!  - Failed:     0, Passed:   300, Skipped:     0, Total:   300 - crashprobe.dll (net10.0)
Test Run Aborted.
```

301 tests, 300 reported, and the line that names `crashprobe` says `Passed!  - Failed: 0`. Its TRX:

```xml
<ResultSummary outcome="Failed">
  <Counters total="300" executed="300" passed="300" failed="0" error="0" aborted="0" … />
```

Every counter is clean and the outcome is not. That attribute is `TRN003`, and it is the whole
reason this tool reads TRX rather than stdout.

Two further shapes were measured and are covered by the suite:

* **A host that dies before its first batch** (project-scoped run) writes a TRX with
  `outcome="Failed"`, `total="0"` and no `<TestDefinitions>` at all — so nothing in the file says
  which assembly it was. That is `TRN004`.
* **A project that fails to build inside a solution-wide run** writes no TRX at all. One error line
  among the output, exit 1, and an assembly silently absent from the results. That is `TRN005`, and
  it is why the expected set has to be committed.

One more thing the probe settled: **`--logger "trx;LogFileName=<fixed>"` is not usable for a
solution-wide run.** All projects write into the one `--results-directory`, so the same name is
handed to every assembly and they overwrite each other — the two-project probe left exactly one
file behind. `build.yml` pinned `test-results.trx` until this tool landed, which means its uploaded
`test-results` artifact was one assembly's results, not the suite's. The default name carries the
TFM and a timestamp and does not collide; this tool never reads the name anyway, only the
`codeBase` inside the file.

## Why `TRN003` needs both halves

`outcome="Failed"` on its own does not mean a crash. VSTest writes it for an ordinary failing run
too — measured on this repo's own suite, where six deliberately-red tests produced the same
attribute as the crash probe did. What a crashed host leaves is the *combination*: an outcome saying
the run did not finish, sitting over counters saying nothing went wrong.

So `TRN003` fires only when `failed` is `0`, and failures are `TRN008`'s business. The gap that
leaves is an assembly which both failed a test **and** crashed: it is reported as `TRN008` alone, so
the crash is not named. That run is red either way, and the gate's job is that a lost assembly can
never read *green* — not that every red run is diagnosed perfectly. Distinguishing the two by the
abort text inside `<RunInfos>` was considered and rejected: it means keying a merge-blocking gate on
an English sentence from the runner, which is exactly the kind of guess this repo does not make.

## What else this does not do

It does not say *why* a run stopped. Its subject is narrower and blunter: *something did not run,
and the summary said otherwise.* Diagnosing which of the two dozen assemblies is flaky, and why, is
`dotnet test <project>` in isolation — which this tool's output tells you to go and do, by naming
it.

The underlying flakiness is unfixed. `-m:1` reduces its frequency and does not remove it (measured
across three runs of one identical tree on 2026-10-07: a default run lost 156 Ooxml + 4 Cli + 63
Harness tests to four aborts, one `-m:1` run lost none, a second lost 89 Analyzers + 156
Ooxml `net8.0`). This gate makes those runs red instead of green; it does not stop them happening.
