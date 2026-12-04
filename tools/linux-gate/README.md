# linux-gate — does this still pass on the OS that CI runs on?

Every workflow in `.github/workflows/` runs on `ubuntu-latest` (`corpus-nightly` on a self-hosted
Linux box). Every local gate — implement, review, test, verify — runs on Windows. Merges are
fast-forward pushes, so CI's Linux verdict arrives *after* `main` has moved: a change that is green
on Windows and red on Ubuntu is invisible to every pre-merge gate this project has, and the first
thing that notices is `main`.

Not a hypothetical. `Uri.TryCreate("/a/t.png", UriKind.Absolute)` returns `true` on Unix, where a
rooted POSIX path parses as an implicit `file:` URI, and `false` on Windows. The playground's
`SampleGallery.Resolve` therefore refused such a path from its absolute-URI branch on one OS and
from its relative-path branch on the other, passed every Windows-side gate, and reddened `apps-ci`
across three consecutive pushes to `main` before `b156759c` reordered the two checks. The class runs
the other way too, and there CI is the blind one: `File.Move(overwrite: true)` throws
`UnauthorizedAccessException` on Windows only (RE-88, and why
`src/Rendlio.Engine/TransientLockRetry.cs` exists).

This runs the build and the tests on Ubuntu, before the merge. **Which diffs have to come through
here, and the checklist of APIs that puts them here, is `docs/DEVELOPMENT.md` §6**; `CONTRIBUTING.md`
carries the one-line version. This file is the mechanics.

## 1. Invocation

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 apps       # apps/apps.sln — playground + CLI conformance
pwsh -File tools/linux-gate/linux-gate.ps1 engine     # rendlio.sln, plus tools/test-gate over the run
pwsh -File tools/linux-gate/linux-gate.ps1 native     # native/native.sln — the recalc shim's own lane
pwsh -File tools/linux-gate/linux-gate.ps1 apps/playground-api/tests/Rendlio.Playground.Api.Tests
```

`engine` and `apps` are the solutions CI builds; `native` is the third, pointing at
`native/native.sln` — RE-1153 phase 2a-ii's lane for the tests that P/Invoke the recalc shim, which
lives outside `rendlio.sln` because it FAILS rather than skips without the library. Its counterpart,
the `GateScopes` row in `tests/Rendlio.Cli.Tests/PlatformSensitivityGateTests.cs`, landed with the
solution file: that census asserts every scope it names resolves to an existing file and runs inside
`rendlio.sln`, so declaring a scope ahead of its solution would red the whole tree.

**The `native` scope needs one thing the others do not.** Its suite loads a `cdylib` and this image
carries no Rust toolchain, so build the linux-x64 library first:

```bash
pwsh -File tools/recalc-shim/build.ps1 -Rid linux-x64
pwsh -File tools/linux-gate/linux-gate.ps1 native
```

`artifacts/` is excluded from the copy into `/work` — it is git-ignored build output and a Windows
`bin/`-adjacent tree has no business in a Linux build — so `run-inside.sh` copies
`artifacts/native/` in **for this scope alone**, from the read-only mount. Every other scope's copy
is unchanged, deliberately: an engine-scope run that suddenly found a `runtimes/<rid>/native/`
payload would be testing a tree CI does not have, where the `native-shim` artefact reaches
`build-test` and nothing else. A missing library is not an error here either — the lane's own tests
report it by name, which is a better message than a copy failing in a shell script.

Anything else is read as a repo-relative path to a `.sln`, a `.csproj` or a project directory, so a
single test project is a scope too. The other parameters are `-Configuration` (`Release` by default, as in CI), `-Filter` (a
`dotnet test --filter` expression — it narrows the chase, never the verdict), `-Image`, and
`-Probe`:

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 apps -Filter 'FullyQualifiedName~SampleGalleryTests'
pwsh -File tools/linux-gate/linux-gate.ps1 -Probe 'echo Console.WriteLine\(Uri.TryCreate\(\"/a/t.png\",UriKind.Absolute,out _\)\)\; > /tmp/u.cs && dotnet run /tmp/u.cs'
```

`-Probe` runs a command in the same container against the same copy of the tree, instead of the
gate. It is how a *suspected* divergence gets measured rather than reasoned about — CONTRIBUTING.md's
first hard rule, pointed at the platform instead of at Excel. The example above is a whole probe:
.NET 10 runs a bare `.cs` file, so answering "what does this API do over there" costs one line and
no project. Keep it under `/tmp` rather than the copy, so the repo's `Directory.Build.props` is not
in force over a throwaway.

Requirements: PowerShell 7, and a `docker` daemon serving **Linux** containers (Rancher Desktop with
the WSL2 backend, on this box). The script fails with a named reason when either is missing. Which
form of host path that daemon will mount from is probed rather than assumed, so a daemon that
translates Windows paths and one that does not both work — §4 has the four forms and what each one
does here.

## 2. What a run does, in order

1. Resolves the scope, checks `docker version --format '{{.Server.Os}}'` reports `linux`, exports
   the machine's trusted roots to a PEM under `TEMP`, and probes which host-path form this daemon
   will actually mount those two paths from (§4).
2. `docker run --rm` on `mcr.microsoft.com/dotnet/sdk:10.0`, with this checkout mounted
   **read-only** at `/src`, a named volume for the package cache, and that PEM.
3. Inside (`run-inside.sh`): copies `/src` to `/work` minus build output and the uncommitted trees,
   appends the host roots to the image's CA bundle, then `dotnet restore`,
   `dotnet build -warnaserror`, `dotnet test --logger trx`.
4. For the `engine` scope only: `build.yml`'s two companion restores before the tests, and
   `tools/test-gate check` over the TRX set afterwards — **whether or not `dotnet test` exited 0**.
   CONTRIBUTING.md's two-command rule holds inside the container as much as outside it, and its second
   half is the part that is easy to sequence away: "run the second even when the first exits
   non-zero — that is when it has the most to say". `dotnet test`'s exit code is held and re-raised
   after the check, so a red run is classified before the verdict is printed and a red check fails
   the leg in its own right (§5, last bullet — RE-1104).

The container's exit code is the script's exit code, and the run ends with one of three verdicts,
each naming the scope: `PASS`, `FAIL`, or `DID NOT RUN`.

`DID NOT RUN` is the one to read carefully, because it is the one that is **neither**. It is printed
for docker's three "your command never ran" codes — 125, the daemon refusing `docker run` before a
container exists; 127, the container up and unable to find what it was given, which from here is an
`/src` that mounted empty; 126, found and not invocable. A run that never started measured nothing,
so it has no verdict to give in either direction, and the script says which of the three it is by
name rather than calling it a `FAIL`. It still exits non-zero: *no verdict* is not permission to hand
the diff on, and a caller checking `$LASTEXITCODE` must stay red.

That distinction is load-bearing rather than cosmetic. `FAIL` carries the line "a failure here that
Windows does not reproduce is the divergence this gate exists to find" — the gate's whole claim —
and a docker argument bug printing it underneath is that claim wearing the wrong costume. RE-569 was
every scope of this gate at exit 125 on `invalid volume specification` doing exactly that: a contributor
reading it reports a divergence that is not there, or, worse and likelier, concludes the tool is
broken and hands the diff on with no Linux verdict at all — which is the hole the gate exists to
close. So the banner is reachable only from a run docker actually started.

## 3. Nothing writes into the checkout

CONTRIBUTING.md pins the output tree to `bin/<Configuration>/<TFM>/`. A Linux build writing into the same
`obj/` would leave the next Windows `--no-build` run reporting a verdict — green as easily as red —
for assemblies it did not build. Two mechanisms, and the first is what makes the claim checkable
rather than hopeful:

- **The mount is `:ro`.** The kernel refuses the write, so a mistake here fails loudly instead of
  corrupting the tree. Measured: `touch /src/xx` → `Read-only file system`.
- **The copy is what makes a build possible at all**, because `dotnet restore` writes
  `packages.lock.json` next to each project file — redirecting `BaseOutputPath` and
  `BaseIntermediateOutputPath` would not have been enough.

The copy excludes `bin`, `obj`, `artifacts`, `publish`, `TestResults`, `node_modules`, the
`.gitignore`d scratch trees (`corpus`, `oracle-output`, `findings`, `triage`, `.scratch`, editor
state) and `.git` — which in a git worktree is a *file* pointing at a Windows path that does not
exist in the container, and which nothing in the suite reads: repo-root discovery walks up to a
marker file, and every repo sweep prunes `.git` already.

It also tolerates GNU tar's exit 1, "file changed as we read it". The worktree is live while the
gate runs — another tool writes working notes, another shell may be building — so the root
directory's own mtime changes under the read even though every one of those paths is excluded.
Measured: the first engine-scope run died on exactly that, with nothing wrong with the copy. Exit 2
and up still fails the run, and so does any failure of the extracting half.

## 4. The mount, the cache, the certificates, the audit, the runtimes

Six adjustments, each of which cost a red run to find.

**The host path is translated for the daemon, and the mount is then proved from the inside.**
`docker run --volume` hands the *host* half of the spec to the daemon, and the daemon here is
Rancher Desktop's WSL distribution: a Linux daemon reached over `npipe:////./pipe/docker_engine`,
which performs no Windows-path translation and has no `C:\` of its own. It refuses a drive-letter
spec before the container starts, so the gate was **exit 125 on every scope** — the volume spec is
built once, above, before the scope is used (RE-567). Docker Desktop translates and Rancher does
not, which is why the form is decided per run rather than written down. Measured, one `docker run
--volume <form>:/probe:ro … ls /probe/global.json` per form:

| Host-path form | Result |
|---|---|
| `C:\Users\…` | exit 125, `invalid volume specification` |
| `C:/Users/…` | exit 125, `invalid volume specification` — what the script passed until RE-567 |
| `/c/Users/…`, the MSYS form | spec **accepted**, mount **empty**: `ls: cannot access '/probe/global.json'` |
| `/mnt/c/Users/…`, WSL's automount root | exit 0, `global.json` readable |

The third row is the whole reason the form is probed for **content** instead of being read off
`docker info`'s `OperatingSystem` string, and the reason the MSYS form is not one of the candidates.
A wrong guess there does not fail — it mounts nothing, and a gate whose `/src` is empty reports a
red that says nothing about the platform, or, for a scope with nothing left to build, a pass. So:
both host paths go through the one translation, the checkout's and the certificate bundle's; the
probe asks for a **regular file** at each mount before the run starts, because a file bind mount the
daemon cannot resolve comes up as a *directory*, which `run-inside.sh`'s `[ -f /host-roots.pem ]`
would skip in silence; and `run-inside.sh` asks the same question again from the inside, so a
hand-rolled `docker run` cannot build an empty tree either. A form the daemon rejects is printed and
the next one tried; no form working is a named `throw`, not a `FAIL` line — a mount that never
happened is not a divergence, and must not be reported as one.

The probe's container says which of the three it hit, because an exit code cannot: it echoes a
sentinel and then one `missing:<path>` line per path it cannot find. So "no container at all" — an
image that will not pull, this box's DNS flake, a typo in `-Image` — reads differently from "the spec
was accepted and the mount came up EMPTY", and the second names the path. The `throw` names the
checkout *and* the bundle, because either can be the unmountable half and docker validates whichever
volume it reaches first: measured, one run's rejection names the checkout and the next names the pem.

**The cache is a named docker volume** (`rendlio-linux-gate-nuget`), not a bind mount of the host's
`~/.nuget/packages`: a Linux container writing into the cache every other run on this box restores
from is a shared-state risk taken for a speed gain, and a bind-mounted Windows directory is the
slowest filesystem the container has. It survives between runs, so only a cold volume pays for the
download.

It is deliberately a real cache rather than a NuGet **fallback folder** over the host's, which is
what this script did first. A fallback folder resolves without copying, so packages never land in
the global packages folder — and `tools/licence-gate --require-nuspec` reads its licences from
exactly that folder. Measured: the engine leg came back with two red licence-gate tests and eleven
`DEP013`s for packages that were sitting extracted on the host all along. A gate that manufactures
failures is worse than no gate.

**The container is given the host's trusted roots.** It has to reach nuget.org — the image ships
only the 10.0 targeting pack while the engine's libraries multi-target `net8.0`, so
`Microsoft.NETCore.App.Ref` 8.0.x is a download whatever the cache holds. On a box whose TLS is
intercepted it cannot: measured here with `openssl s_client`, the container is handed a nuget.org
certificate reissued by `CN = Avast Web/Mail Shield Root` — an authority in the Windows store and
nowhere else — and restore dies with `NU1301: The remote certificate is invalid … PartialChain`.
`linux-gate.ps1` exports `Cert:\LocalMachine\Root` to a PEM under `TEMP` (never into the repo,
rewritten every run) and `run-inside.sh` **appends** it to the image's own bundle via
`SSL_CERT_FILE`. The container's view of the network becomes the host's view: the same interception,
verified the same way, and no authority the host was not already trusting. If the export fails the
script says so and carries on with the image's bundle.

**`NuGetAudit` is off for the restore, and only there.** The audit downloads a vulnerability
database from the source on every restore; `TreatWarningsAsErrors` is repo-wide, so failing to fetch
it is `NU1900` promoted to a restore error before a line is compiled. Nothing is lost: the audit is a
property of the dependency graph, not of the operating system, so it says the same thing on the
Windows run and in CI, where it has the network it needs.

**The `engine` scope restores all three solutions**, exactly as `build.yml` does, before it tests —
and for `build.yml`'s reason: `licence-gate --require-nuspec` cross-checks each package's declared
licence against the copy in the local cache, and `licence-gate.Tests` runs the real repository
through it. A cache warmed by `rendlio.sln` alone is missing the lane solutions' graphs. The lane
solutions are restored, never built or tested; the scope stays the engine's.

**Every runtime the build produced output for is installed before the tests run.**
`tests/Rendlio.Report.Tests` and `tests/Rendlio.Ooxml.Tests` multi-target `net8.0` — the lower TFM
the libraries ship — and the SDK image carries the 10.0 runtime alone, while the GitHub runner image
happens to carry 8.0 as well. Measured without it: both `net8.0` hosts died with "You must install
or update .NET to run this application", both runs were **aborted**, and the summary line said
nothing — `tools/test-gate` is what failed the leg, which is exactly the crash-that-lost-tests case
CONTRIBUTING.md's two-command rule exists for. The list comes off the output tree rather than a hard-coded
TFM, and the install is the official `dotnet-install.sh` (8.7 s, measured).

## 5. What a pass does not say

It is not CI, and reading it as CI is the way to be wrong with it:

- **No `dotnet format`.** Both workflows already run it, on Linux, over their own scope.
- **No locked-mode restore.** `RestoreLockedMode` is on under `RENDLIO_LOCKED_RESTORE` only — the
  switch every workflow in `.github/workflows/` declares and all but `dependabot-lockfiles.yml` set
  true, and which this leg does not set at all, because it does not pretend to be CI — so a drifted
  lock file stays CI's finding rather than this one's.
- **No Azurite, and no docker socket either**, so the storage-backed tests behave here as they do on
  a bare developer machine — skipped or red, depending on the fixture's own guard. **Two scopes have
  fixtures that refuse to skip, so for them this is a red the gate cannot avoid and you should not
  chase:**

  | Scope | Rows | Take the verdict on the rest with |
  |---|---|---|
  | `apps` | `Rendlio.Playground.Worker.Tests`'s `Storage=azurite` rows — `AzuriteFixture` starts its own container with `Testcontainers.Azurite`, which needs a daemon | `-Filter 'Storage!=azurite'` |

  ```bash
  pwsh -File tools/linux-gate/linux-gate.ps1 apps -Filter 'Storage!=azurite'
  ```

  This matters because `CONTRIBUTING.md` §"Platform-sensitivity gate" prescribes the bare `apps`
  invocation, and every future `apps/**` work item would otherwise meet the same red and have to
  re-derive that it is by design. It is by design: a storage test that quietly does not run is worse
  than one that fails, so both fixtures refuse to skip
  (`apps/converter-worker/README.md` §"The Azurite-backed rows" has the reasoning and the
  `AZURITE_CONNECTION` escape hatch for taking a Linux verdict on them too).

  The other direction, same scope: `apps`'s `playground-cleanup` suite *does* skip — its
  `AzuriteFactAttribute` probes at discovery time — so those rows go quiet here rather than red.
  That is not coverage anyone gave up: `apps-ci.yml` supplies the emulator and sets
  `CLEANUP_REQUIRE_STORAGE`, which `StorageCoverageTests` turns back into a failure wherever it
  is set, so the coverage this leg declines is coverage CI insists on.
- **The image is the SDK image**, not the runner's. Same distribution family as `ubuntu-latest`
  today (Ubuntu 24.04), not the same machine.
- **A `FAIL` on the `engine` scope is not always a divergence, and the line under it does not
  know.** The banner reads "a failure here that Windows does not reproduce is the divergence this
  gate exists to find", and one red it is printed for is neither a divergence nor a failing test:
  the VSTest host stop, a `NullReferenceException` in the test platform's own PDB reader thrown out
  of the xunit adapter's end-of-run teardown. `tools/test-gate/README.md` §"Why a host stops" has
  the measured trace and the seventeen-run reproduction; it is load-sensitive, and the container is
  a loaded box by construction — measured 2026-11-23, **two of two** engine runs on a tree whose
  Windows suite was clean under `test-gate`.

  **What tells the two apart is the `test-gate` line, which is why the check now runs on the red
  path too** (§2 step 4; before RE-1104 `set -e` aborted the script at the failing `dotnet test`
  and both of those runs printed the banner with no finding code anywhere in the log). Read it:

  Which runs qualify is **two** conditions, not one, and this is
  `tools/test-gate/README.md` §"So what do I do when the gate reddens?" read from inside the
  container — same three rows, because it is the same classification and there must not be a
  second one:

  | | |
  |---|---|
  | **Re-run the scope** | `TRN003`, `TRN004`, `TRN005` — at least one has to be there. A host stopped, so the run has no verdict to give |
  | **May ride along** | `TRN006`. A crash *plus* a short count is the crash-that-**loses**-tests signature and the case most worth re-running; a short count with no crash to explain it never triggers one |
  | **Not the flake** | `TRN001`, `TRN002`, `TRN007`, `TRN008`, `TRN009`, `TRN010`, `TRN011` — present, and there is no re-run, whatever else is in the log. A run that crashed *and* failed a test is still a run that failed a test |

  The second row is the one that is easy to leave out, and leaving it out gets the *likely* form of
  this crash wrong rather than an exotic one. The third is the one "contains `TRN003`" alone would
  get wrong in the other direction. `tools/test-gate.Tests/CiRetryTests.cs` pins both — `(true,
  TRN003, TRN006)` against `(false, TRN003, TRN008)` and `(false, TRN006)` — so if this table and
  that theory ever disagree, the theory is right and this text is the defect.

  A clean `test-gate` line under a `FAIL` means the opposite of all three: the tests are the
  finding and the banner means what it says.

  The re-run is `pwsh -File tools/linux-gate/linux-gate.ps1 engine` again, which gets a fresh
  container, a fresh `/work` and a fresh results directory by construction — so CONTRIBUTING.md's
  "somewhere new" costs nothing here, and `TRN009` (two runs in one directory) is unreachable.
  Once, whole, and never just the assembly that died: re-running one project leaves every other
  assembly in the scope unaccounted for. If the second run reddens the same way it is not the flake.

It says one thing, and it is the thing no Windows gate can: this scope builds, and its tests pass,
on Linux.

## 6. Measured on this box

Ubuntu 24.04.4 LTS, .NET SDK 10.0.400 inside `mcr.microsoft.com/dotnet/sdk:10.0` — the feature band
`global.json` asks for (`10.0.100`, `rollForward: latestFeature`).

| Run | Result |
|---|---|
| `apps` | 425 + 81 + 119 + 63 = **688** tests, **674 passed**, 0 failed, **14 skipped**; build 0 warnings. See the paste below for the split, and read the split rather than the total: **four** assemblies move independently and a single number goes stale the moment any one of them grows. The Windows run against a live Azurite with `CLEANUP_REQUIRE_STORAGE=1` gives the same 688 and skips none — the fourteen are the `playground-cleanup` suite's storage rows, which take Azurite as given (see §5, "No Azurite"), and `CLEANUP_REQUIRE_STORAGE` in `apps-ci.yml` is what stops that skip being silent where it matters |
| `engine` | **Measured 2026-11-23 for RE-1104, on `cf5a2d9be` plus that change** (which adds one test of its own, so the base alone reports one fewer): `test-gate: 30 assemblies reported, 24221 tests executed, none aborted, none short.` — including the two `net8.0` legs, on the runtime this installs. The Windows run of the same tree gives the same two numbers, and that is what the row is for: this leg is comparable to the one every contributor takes, not a different suite. **Read the two halves differently.** The assembly count is a property of `spec/test-assemblies.json` and moves only when a project is added, so a run that reports fewer has lost one. The test count moves whenever any floor is raised or a test is added, **including by commits that arrive underneath you while you are measuring**. It read `26` / `10080` before RE-1104; a `24100` written here was already wrong by 116 before it could merge; and `24216` — measured, cross-checked on both platforms, and correct when taken — was wrong by 5 within the hour, because one rebase brought another change's tests in under it. None of those three was a careless number. So the count is an **as-of**: re-measure rather than adjusting it by the rows your own branch added, take it *after* your last rebase rather than before, and re-anchor it the way this row is anchored. **The anchor is a commit that is already on `main`, and deliberately not the measuring branch's own tip.** A branch-local SHA stops resolving the moment the branch is replayed, and this row was written that way first: its anchor took three different identities within hours, one per rebase, so the published instruction to "compare against that tree" named an object no clone outside the author's worktree could find. Anchor to `main`, and say "plus that change" if the branch's own diff moved the number |
| `apps`, with `b156759c` reverted in the working tree | `SampleGalleryTests.An_asset_path_that_escapes_the_configured_base_is_refused(path: "/a/t.png", expected: "relative path")` **failed** — the message was "…of a is absolute; asset references are pa…" |
| the same reverted tree, Windows `dotnet test` | 21 of 21 **passed** |

The last two rows are the whole argument for this directory existing, in two lines.

The `apps` row's numbers, as the gate printed them, so a later reader can tell which assembly moved
rather than only that the total did:

```
linux-gate: Ubuntu 24.04.4 LTS, .NET SDK 10.0.400
linux-gate: apps/apps.sln, Release
    0 Warning(s)
Passed!  - Failed: 0, Passed: 425, Skipped:  0, Total: 425 - Rendlio.Playground.Api.Tests.dll
Passed!  - Failed: 0, Passed:  81, Skipped:  0, Total:  81 - Rendlio.CliConformance.Tests.dll
Passed!  - Failed: 0, Passed:  49, Skipped: 14, Total:  63 - Rendlio.Playground.Cleanup.Tests.dll
Passed!  - Failed: 0, Passed: 119, Skipped:  0, Total: 119 - Rendlio.Playground.Worker.Tests.dll
linux-gate: PASS — apps/apps.sln (Release) on Linux
```

Re-measure this row end to end when you touch it. Incrementing it by the rows your own branch added
is how it went stale before: `apps/playground-api`'s suite grew from 134 to 269 in a branch that
never ran this gate, and two later branches carried the 134 forward while editing the number beside
it. It happened again, more quietly, between two rounds of one branch: `270` was measured, and then
a rebase brought `apps/playground-api`'s suite to 425 without anybody re-running the gate, so the
row was wrong by 155 tests while reading as freshly taken. **A rebase invalidates this row exactly
as an edit does** — the number describes the merged tree, not your diff.

And then a third way, which is why the paste has a fourth line now: the row read `569` across
`three` assemblies while the gate was printing **four**, having lost
`Rendlio.Playground.Worker.Tests` — 119 tests — entirely. Not from a rebase; that project was in
`apps/apps.sln` before the number was written. It is what a total summed from a *truncated view* of
the log looks like: piping a gate run through `Select-Object -Last 25` shows some of the assemblies
and reads exactly like a lost one. **Count the per-assembly summary lines in the Tee'd log and check
that count against the solution** before you write a total — they agreed at 4 here:

```bash
grep -cE '^(Passed|Failed)! ' <the gate log>          # 4  — assemblies that reported
grep -c 'Project(.*\.Tests\.csproj' apps/apps.sln     # 4  — assemblies that exist
```

Count the summary lines, not the `.dll` mentions: each assembly names its `.dll` three times in a
run, so that grep says 12 and agrees with nothing. A total short by a whole assembly still looks
freshly taken.

**Measuring the Windows comparison leg on a loaded box:** take it with `dotnet test apps/apps.sln
-c Release --no-build -m:1`. The default runs the four assemblies concurrently, and three of them
launch child processes — the conformance stub CLI, the worker's CLI, the cleanup job's entry point —
which on a developer box with real-time AV scanning turns a whole-solution run into timeouts that
say nothing about the tree: measured here, the same `Rendlio.Playground.Api.Tests` took **3 s** at
`-m:1` and **4 m 48 s** four-up, alongside a 100-second `HttpClient` timeout and a cleanup child
killed at its 120-second ceiling *after* printing every line of a correct sweep. `-m:1` is one
command, still the whole solution, and green in ~1 min. `apps-ci` keeps the default and does not have
this problem — an SDK-image runner is not scanning every process launch.

After a leg run, `git status` is unchanged, the Windows `bin/` outputs are byte- and
timestamp-identical, and a Windows `dotnet test --no-build` still runs the Windows-built assemblies.

## 7. Why two files, and why not a `rendlio.sln` project

Two files because each half is then in its own language instead of one being a quoted string inside
the other: `linux-gate.ps1` decides and launches on the Windows side, `run-inside.sh` is the
container's side, and neither has to escape the other's quoting. The shell half is invoked as
`bash /src/tools/linux-gate/run-inside.sh`, so it needs no executable bit from a read-only mount.

Not a `rendlio.sln` project, for the reason `tools/oracle-probe/README.md` §1 gives about its own
scripts: there is nothing of Rendlio's in the loop. It drives `docker` and `dotnet`, and a C# port
would shell out to exactly the same two commands. `RENDLIO001`/`RENDLIO002` (no network, no clock)
govern `src/`; a tool whose job is to pull a container image and restore from nuget.org sits outside
them by construction.
