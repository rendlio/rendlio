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
directory and the suite can drive it in-process. **One input is not the run** — free space on the
volume the results were written to, `TRN012`, added by RE-1150 — and it is named rather than
smuggled in; §"The one thing it asks the machine" is the whole of it.

## Invocation

```
test-gate <check|update|space> [--results <dir>] [--repo-root <dir>] [--min-free-mb <n>]
```

| Option | |
|---|---|
| `--results` | Where the TRX files are, searched recursively. Defaults to `artifacts/test-results` under the repo root. |
| `--repo-root` | Otherwise the nearest ancestor of the working directory holding `rendlio.sln`. |
| `--min-free-mb` | The free-space floor for the volume holding the results directory. Defaults to `1024`; `0` switches the precondition off. |

The gate, locally and in CI:

```bash
rm -rf artifacts/test-results
dotnet run --project tools/test-gate -- space
dotnet test rendlio.sln --no-build --logger trx --results-directory artifacts/test-results
dotnet run --project tools/test-gate -- check
```

Run `check` **even when `dotnet test` exits non-zero** — that is the case where it has the most
to say, because it names the assembly that went missing instead of leaving it in the log.

`space` is the same precondition `check` applies, asked before the twenty minutes rather than
after. It reads no results and needs none, so it runs against the directory the line above it has
just deleted. Skipping it costs a run, not a verdict.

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
| 0 | Every declared assembly reported, none aborted, none short, none failed — and the volume had room. |
| 1 | A finding (`TRN001`, `TRN003`–`TRN009`, `TRN011`, `TRN012`, and an invalid `TRN010`). |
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
| `TRN012` | The volume holding the results directory is below the free-space floor. The one finding about the machine rather than the run; reported first, because a full volume explains `TRN002`, `TRN005` and `TRN006` alike. |

Findings come in reading order: a full volume explains an unreadable file, an abort explains a
short count, and a missing assembly explains both — so the cause is met before the symptom.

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

It also refuses on `TRN012`, and refuses *before* the write rather than reporting it alongside the
verdict the way `check` does. `File.WriteAllBytes` truncates the manifest and then writes it, so a
write that fails partway on a full volume leaves the floors gone — the one irreversible thing this
tool can do to the tree, on the one condition most likely to cause it.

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

## The one thing it asks the machine

Everything above is a property of the run. `TRN012` is not, and it is here because of what a full
volume does to everything above.

**What was observed** (RE-1150, 2026-11-27, a development box). A 4 KB append failed with
`No space left on device`; `Get-PSDrive C` then read `Free = 0` *exactly*, against
`Used = 1022870155264`. It recovered to 4.7 GB minutes later with nothing deliberately deleted —
another process finished — so the condition is intermittent rather than a one-off, and a run can
begin on a volume with room and end on one without.

**Why that is this tool's problem.** Every symptom a full volume produces here is a code that
blames the repository:

| What the volume did | What this tool called it |
|---|---|
| truncated a TRX mid-write | `TRN002` — *"could not be read as a TRX"* |
| never wrote one at all | `TRN005` — *"declared … but produced no results"* |
| stopped a host early | `TRN006` — *"below the recorded floor … or the floor is stale"* |

None of those three is a fact about the tree, and every one of them reads as one. `TRN005` is the
worst of them: it is on the **triggering** side of the retry rule, so a full volume sends CI — and
a contributor following `CONTRIBUTING.md` — to spend a second whole suite writing a second whole results
directory to the volume that just said it has none. `TRN012` is the finding that says where to
look, and it blocks the retry for that reason.

**The floor is a chosen margin with a stated derivation, not a measured requirement.** What was
measured on this repo (2026-11-27): a solution-wide run's `artifacts/test-results` holds 29 files
and 19.98 MiB, and the largest variant any gate in this tree leaves behind is 34.54 MiB. What was
*not* measured is how much the suite writes to the volume's temp while it runs, so the default
1024 MiB is set around thirty times the largest recorded results directory to cover it rather than
derived from it. The ceiling is CI: a GitHub-hosted `ubuntu-latest` runner has room in the tens of
gigabytes after checkout, restore and build, so a gibibyte cannot false-red there.

**What it does not claim.** It is a floor on the *recording*, not a guarantee the run had room. The
RE-1150 shape — above the floor at the start, zero in the middle, recovered by the end — passes
both ends of the gate path and is invisible to a reader of files. Nothing a post-hoc tool can ask
answers that; what `space` and `check` do is make the two ends explicit rather than assumed.

**What it costs, in full.** The verdict over a results directory stops being purely a property of
that directory. Three things bound it:

* It is **one-directional** — it can only add a finding, never remove one. Nothing that read red
  reads green because of the machine, and `update` records no floor on its say-so; it refuses
  before the write rather than after, because a manifest rewrite that fails after truncating the
  file is the one irreversible thing this tool can do to the tree.
* It is **injected, not read, by the suite.** `Program.Run` takes the probe and
  `tools/test-gate.Tests` supplies a fixed one everywhere a verdict is under test, with
  `DeterminismTests` holding the class to it — a suite whose verdict moved with the free space of
  the box running it would be this defect wearing the gate's own clothes. Three tests do read the
  real volume, because the probe and the defaulting to it are what no injection can cover: they
  assert only that a volume resolved and a number came back, with the floor switched off, so a box
  genuinely short of space still cannot redden them.
* Replaying an archived results directory on a box that is itself out of space now reddens.
  Correctly — such a box cannot be trusted to have read the archive whole either — and
  `--min-free-mb 0` is how a reader says otherwise, in a line a log keeps.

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

The underlying flakiness is unfixed. This gate makes those runs red instead of green; it does not
stop them happening. What it *is*, and what to do when it reddens your run, is the next section.

## Why a host stops

Reproduced 2026-10-07 (RE-197) on this repo's own toolchain — .NET SDK 10.0.301, xunit 2.9.3,
xunit.runner.visualstudio 3.1.0, `Microsoft.NET.Test.Sdk` 17.14.1 — by looping the two-command gate
over one unchanged tree while twenty spinning processes held the box busy:

```bash
rm -rf artifacts/flake/run; dotnet test rendlio.sln --no-build --logger trx --results-directory artifacts/flake/run
dotnet run --project tools/test-gate -- check --results artifacts/flake/run
```

**Seventeen solution-wide runs, one red.** Nine loaded and eight unloaded; the red was a loaded one,
which is the same direction as the 2026-10-07 observation that `-m:1` reduces the frequency without
removing it — fewer hosts at once is less contention, not fewer chances.

Here is what the red looked like. This is a **contiguous** block of the run's console output, not an
assembled one, and the interleaving in it is the point: `Rendlio.Ooxml.Tests` runs two hosts, and
what the crash lands between is *the other one's* summary line and its own.

```
Passed!  - Failed:     0, Passed:  2301, Skipped:     0, Total:  2301, Duration: 33 s - Rendlio.Ooxml.Tests.dll (net10.0)
[xUnit.net 00:00:35.25] Rendlio.Ooxml.Tests: Catastrophic failure: System.NullReferenceException: Object reference not set to an instance of an object.
   at Microsoft.VisualStudio.TestPlatform.ObjectModel.Navigation.PortableSymbolReader.Dispose() in /_/src/Microsoft.TestPlatform.ObjectModel/Navigation/PortableSymbolReader.cs:line 48
   at Microsoft.VisualStudio.TestPlatform.ObjectModel.DiaSession.Dispose(Boolean disposing) in /_/src/Microsoft.TestPlatform.ObjectModel/Navigation/DiaSession.cs:line 80
   at Microsoft.VisualStudio.TestPlatform.ObjectModel.DiaSession.Dispose() in /_/src/Microsoft.TestPlatform.ObjectModel/Navigation/DiaSession.cs:line 69
   at Xunit.Runner.VisualStudio.DiaSessionWrapper.Dispose()
   at Xunit.Runner.VisualStudio.VisualStudioSourceInformationProvider.DisposeAsync()
   at Xunit.Runner.VisualStudio.VsTestRunner.RunTestsInAssembly(IRunContext runContext, IFrameworkHandle frameworkHandle, LoggerHelper logger, TestPlatformContext testPlatformContext, RunSettings runSettings, IMessageSink reporterMessageHandler, AssemblyRunInfo runInfo)
Results File: …\run21\<user>_DEV-PC_2026-10-07_15_47_07_net8.0.trx

Passed!  - Failed:     0, Passed:  2301, Skipped:     0, Total:  2301, Duration: 33 s - Rendlio.Ooxml.Tests.dll (net8.0)
```

**The crash is net8.0's, and nothing on the console says so.** The xunit line carries no target
framework, and the summary line directly above it belongs to the net10.0 host. The attribution comes
from the TRX: of the two files `Rendlio.Ooxml.Tests` wrote, only the net8.0 one carries
`ResultSummary/@outcome="Failed"`, and that is what the gate reported —
`TRN003: Rendlio.Ooxml.Tests (net8.0) did not complete`. Reading the framework off the neighbouring
`Passed!` line would have got it wrong, which is a fair summary of why this tool reads TRX at all.
The same block, with the surrounding lines and the gate's full verdict, is in
an internal design note.

**The host does not stop because of anything in this repository.** It stops inside the test
platform's PDB reader, on the teardown of the source-information provider the xunit adapter uses to
map a test to a file and line — a step that runs after the assembly's tests are over and whose only
consumer is an IDE's gutter. xunit reports the escape as a catastrophic failure, VSTest records the
run as not completed, and `TRN003` is that attribute. Three things follow, and each of them is
measured rather than reasoned:

* **The red says nothing about the tree.** In the reproduced run `Rendlio.Ooxml.Tests (net8.0)`
  reported all 2301 tests it has, all passing, and *then* did not complete. The gate reddened a run
  that lost nothing — correctly: the outcome attribute is the only thing that distinguishes it from
  a run that lost 156 tests, and the gate is not allowed to guess which it is looking at.
* **"Clean when re-run in isolation" is not evidence of a solution-wide-only mechanism.** Eight
  project-scoped runs of the implicated assembly under the same load were clean, but eight of those
  are ~16 host-runs against the ~442 in seventeen solution-wide ones. A per-host probability of
  about one in four hundred fits both observations with no second mechanism.
* **The obvious switch is already thrown.** `RunConfiguration/CollectSourceInformation` is the knob
  that would skip this provider, and a default `dotnet test` already hands the host
  `<DesignMode>False</DesignMode><CollectSourceInformation>False</CollectSourceInformation>`
  (read out of the platform's own `--diag` log). The adapter built the provider regardless, so
  setting it in a `.runsettings` changes nothing.

### What this is not

The standing hypothesis — carried since RE-141 — was that
`tests/Rendlio.Ooxml.Tests/CompressionRatioFloorTests.cs` enumerating `spec/**/input.*` at discovery
time races `FixtureRegeneration` writing those same paths. **It cannot.**
`FixtureRegeneration.Rewrite` returns before any write unless `RENDLIO_WRITE_FIXTURES=1`, and on the
default path it only calls `Directory.Exists`. No test-run writer exists for the paths the
enumeration walks, so there is nothing there to race.

### What is still open

Whether this is also what *loses* tests. The 2026-10-07 measurement recorded assemblies short by
156, 89, 63 and 4 tests; the run reproduced here was short by none. One component could account for
both if the same exception can be thrown while results are still being reported rather than only at
teardown — but that was not observed, so it is not written down as one fault.

Fixing it is upstream work: the defect is in `Microsoft.VisualStudio.TestPlatform.ObjectModel`, and
picking a "newer version that fixes it" with no changelog entry to point at is the kind of guess
this repo does not make.

### So what do I do when the gate reddens?

**Re-run the whole solution into a fresh results directory, once**, and gate that. Never re-run only
the assembly that died: its results would then be the only fresh ones in a directory whose other
twenty-five belong to the run that failed — and dropped into the same directory they are two runs in
one place, which is `TRN009`. `build.yml` does exactly this, automatically and once; the contract is
pinned by `tools/test-gate.Tests/CiRetryTests.cs`.

Which runs qualify is **two** conditions, not one, and the difference matters:

| | |
|---|---|
| **Triggers a retry** | `TRN003`, `TRN004`, `TRN005` — at least one has to be there. |
| **May ride along** | `TRN006`. A crash *plus* a short count is the 2026-10-07 crash-that-loses-tests signature, and it is the case most worth re-running — but a short count with no crash to explain it never triggers one. |
| **Blocks the retry** | `TRN001`, `TRN002`, `TRN007`, `TRN008`, `TRN009`, `TRN010`, `TRN011`, `TRN012` — present, and there is no retry, whatever else is in the log. |

The second condition is the one that is easy to leave out. "Contains `TRN003`" is *also* true of a
run that crashed **and** failed a test, and retrying that one puts a green tick on a job whose
failing test survives only as a line in a log. So a failing test does not merely fail to trigger a
retry — its presence cancels one.

`TRN002` sits on the blocking side because nothing has measured a truncated TRX as crash-shaped. If a
run ever shows one beside a `TRN003`, that is the measurement that moves it.

`TRN012` sits there for a stronger reason than any of the others. The rest are facts about the tree,
and re-running them is merely useless; a retry under `TRN012` writes a second whole run's results to
the volume that has just reported it has no room for the first, which is the wrong direction and not
only a wasted one. It is the single code that cancels a retry while saying nothing about the
repository at all.

### A `TRN008` that names a project your change never went near

`TRN008` blocks the retry and is right to: a failing test is a fact about the tree. But *whose*
change made it fail is a separate question from whether the run is red, and it has been answered
wrongly once, expensively.

Measured 2026-12-02 (RE-1346): a whole-solution run reported
`TRN008: Rendlio.Cli.Tests (net10.0) reported 15 failing tests.` — every row of
`ToolPackageContentTests`, which share one fixture whose constructor packs the CLI — on

```
error MSB3030: Could not copy the file
"<worktree>\artifacts\native\zz-packaging-test\librendlio_recalc_shim.dylib"
because it was not found. [src\Rendlio.Cli\Rendlio.Cli.csproj]
```

Nothing aborted and nothing was short, so it read as a clean, attributable red against a branch that
had touched neither project. It was a cross-assembly race: a test in `Rendlio.Recalc.Tests` staged a
library into a directory `src/Rendlio.Recalc/Rendlio.Recalc.csproj` globs, `dotnet test rendlio.sln`
runs assemblies in **parallel**, and a pack that evaluated the glob while the file was there and
reached its copy step after the staging test's `finally` removed it failed on a file that had ceased
to exist.

It is closed at the cause rather than papered over: that staging now happens in a temporary
directory outside the repository, with the glob's root handed to the one evaluation that needs it
(`RendlioNativeArtifactsRoot`), so there is no longer a directory in the tree that one assembly
writes while another reads.

The durable part is the shape, not the instance. **A test that stages a file where another project's
item group can see it is a test that can redden an assembly it never names**, and no gate in this
repo will attribute that red correctly — the message names the victim's project, and the directory is
empty again by the time anyone looks. If a new glob over a working directory appears, the staging
belongs in TEMP with the root passed in, for the same reason.

None of this widens the retry table above. What moved that one run was a cause **reproduced and
named** before anything was re-run; a `TRN008` you merely doubt is still a `TRN008`, and the run is
still red.

### The one host in `build.yml` this does not cover

`CLI spec snapshot check` is a second `dotnet test` in the same job, and the fault is in the
adapter's teardown, so it is exposed at the same per-host rate. It is not gated — the manifest
describes a *full* run, so `check` cannot judge a filtered one — and it is `continue-on-error`
instead. That is not a hole: the tests it filters are tests the solution-wide run above already
executed unfiltered, and `Rendlio.Cli.Tests` has a manifest row, so a real snapshot drift is a
`TRN008` in the gated run and the job is red from the gate. The step keeps its own entry in the
checks list, which is what it was for.

That argument is about the **shape** — a manifest row, and no `--filter` on the run that decides the
verdict — and not a count anybody took. As of today the filter selects nothing at all: no test in
the repo carries `Category=SpecSnapshot`, which makes the step vacuous rather than redundant and is a
separate bug with a work item of its own. Letting a vacuous step continue on error costs nothing;
the reasoning above is what holds the day those tests exist.
