# Development Playbook

**Purpose:** Rendlio Sheets is developed spec-first and maintained by Dimitrie Vatra. This document is the working contract that keeps parallel work on the tree correct, consistent, and legally clean. It complements `CONTRIBUTING.md` (the short contributor guide) and FS-00 (architecture).

## 1. Why spec-first matters here

Rendering fidelity is thousands of small rules. A change that "fills in" an unspecified rule produces plausible-but-wrong output that survives until a user's file breaks. The system that prevents this:

- The **FS is the requirement.** Changes implement FS sections, not vibes. Anything the FS doesn't state is an `OPEN-n` item — never an inference.
- **Fixtures are the acceptance criteria.** A feature is done when its fixtures pass, not when the code "looks right".
- **The compat report is the escape hatch.** When behavior is unknown or out of scope, the correct implementation is: detect → report (`unsupported`/`approximated`) → documented fallback. This is always a legal move; guessing never is.

## 2. The work loop (per task)

1. **Slice:** one FS section (or sub-section) per task. The task description names the FS anchor (e.g., "FS-02 §5 fraction formats") and the feature IDs.
2. **Fixtures first:** create/extend `spec/fixtures/...` including the golden `expected.ir.json` where applicable. For Excel-truth questions, the fixture's `README.md` records how ground truth was obtained (oracle rig run, ECMA-376 citation). **A new workbook fixture lands with its `spec/excel-verdicts.json` row in the same PR** — read `spec/fixtures/README.md` first: fixture inputs are *not* required to open in Excel (hostile and tolerance fixtures exist to be refused), but every one's expected verdict must be declared and byte-pinned so an accidental invalidity cannot hide among the deliberate ones. Opening a `SEC/` fixture in Excel showing a repair prompt is the fixture working as designed.
3. **Implement** against FS + fixtures. Respect analyzer rules (no network/clock/random; feature-ID constants).
4. **Self-review checklist** (run before opening a PR): FS anchor covered fully? every deviation reported? warning codes from the module's table? deterministic (run twice, diff IR)? docs touched?
5. **PR:** description = FS anchor + feature IDs + fixture list + any OPEN items raised. A maintainer reviews and signs off; corpus CI must be green.

## 3. Discovery tasks (resolving OPEN items)

When Excel's exact behavior is unknown:

1. Build a minimal probe workbook exercising exactly the ambiguity.
2. Run it through the **oracle rig** (FS-13) — real Excel exporting PDF on the licensed Windows VM. Commit the driver when you build it: `tools/fixture-verdicts probe` is the committed COM driver for the open-or-refuse question, and extending it beats writing a third one.
3. Encode the observed rule into the FS module (PR to `docs/FS/`), cite the probe fixture as evidence.
4. Only then implement.

Never resolve an OPEN item by reading a competitor's source or docs (clean-room rule — see §5).

## 4. Consistency mechanics (what CI enforces)

- `.editorconfig` conformance via `dotnet format --verify-no-changes` — the file-level rules
  (charset, EOL, final newline, trailing whitespace) that `EnforceCodeStyleInBuild` does not see.
  `*.sln` is the one documented charset exception (Visual Studio always writes it BOM-first), and
  `packages.lock.json` is the documented final-newline exception — NuGet regenerates those files
  and writes no trailing newline, so `.editorconfig` sets `insert_final_newline = false` for them.
  Never hand-edit a lock file to satisfy a whitespace rule; the next `dotnet restore` reverts it.
- `spec/features.yaml` ↔ code constants ↔ report output ↔ fixtures cross-validated.
- Every committed workbook under `spec/` has exactly one `spec/excel-verdicts.json` row and its recorded SHA-256 matches the bytes (`tools/fixture-verdicts check`, run by `dotnet test`).
- Warning-code uniqueness and range ownership (FS-00 §8).
- Canonical IR serializer is the only serializer in tests.
- `cli-spec.json` snapshot (FS-10 §8) — `tests/Rendlio.Cli.Tests/CliSpecSnapshotTests.cs`
  (`Category=SpecSnapshot`, the category `build.yml`'s "CLI spec snapshot check" step re-runs
  under its own name) holds `spec/fixtures/PARSE/cli-spec-snapshot/cli-spec.json` byte for byte
  against the grammar's rendering and against the file `tools/cli-spec` wrote beside the binary.
  A drift failure quotes FS-10 §9; regenerating the snapshot is a deliberate act, and
  `tools/cli-spec/README.md` says how.
- Public API baseline (M4+), SBOM, licence-allowlist scan on every dependency change.
- Nightly corpus non-regression: any file dropping a RUBRIC band blocks release.
- **The test run itself covered the suite** — `tools/test-gate check`, run by `build.yml`
  straight after `dotnet test` and with `if: always()`. A crashed test host prints
  `Passed!  - Failed: 0, …` for the batches that reported before it died, so a run that lost a
  whole assembly reads as green; the gate reads the TRX set against `spec/test-assemblies.json`
  instead. **Never write "full suite N/0 green" from a bare `dotnet test`** — see CONTRIBUTING.md
  §"Build & test" for the two-command form.

## 5. Legal & provenance rules

These protect the provenance of the code (URS SEC-06, GOV-*):

- **Clean room:** never paste, port, or paraphrase code from Aspose, GemBox, Syncfusion, IronPDF, or any non-permissive project. Never install competitor products in the dev environment or accept their EULAs. Permissively-licensed OSS (MIT/Apache/BSD/OFL, plus CC0-1.0 for public-domain dedications and `Unicode-3.0` for Unicode Character Database data — FS-00 §5 is the list; ADR-016 argued the CC0 addition and ADR-017 the Unicode one) may be used *as dependencies* or with attribution-compliant vendoring — record it in an ADR + SBOM. Share-alike is not permissive for this purpose: `CC-BY-SA-*` is banned alongside the GPL family, and the `licence-gate` patterns enforce both. **The crate tree behind a native library is attested through the same policy file**: no NuGet graph can see a crate, so each shipped native library is declared in `spec/dependency-policy.json`'s `nativeComponents` with its upstream pin, the licence branch relied on, its `evidence`, and one row per crate — and the gate fails on an unattested crate, a copyleft one, or a `Cargo.lock` that no entry names anywhere in the tree bar the spike probes' scratch under the unpublished discovery notes, which ADR-019 decision 7 carves out because re-running a probe measures an upstream and ships nothing (FS-00 §5, FS-12 §15.1/§15.6; ADR-019 is the first instance).
- **Look-alike hygiene:** if a change contains code suspiciously identical to a known project, flag it in the PR; reviewers reject verbatim look-alikes.
- **No secrets in the repo, ever** (CI secret-scans; see MANAGER-TODO for the secrets inventory and where each lives).

## 6. Operating tips (practical)

- Load `FS-00` + your module FS + `spec/features.yaml` into context; you rarely need more.
- Prefer extending the module's warning/message tables over inventing strings inline.
- When touching layout math, always add a `--deterministic` double-run diff test.
- Big files: the corpus is not in this repo (separate storage, FS-13); unit fixtures stay small (<200 KB each).
- If two modules disagree, FS-00 governs; file the reconciliation issue rather than silently picking one. Two **peer** modules are settled by FS-00 §15's three rules — scope first, then fidelity — and the outcome has to land in every module a reader arrives from, in the same change.
- **An action's version belongs on its `uses:` line and nowhere else.** Dependabot's `actions-all` group (`.github/dependabot.yml`) rewrites `uses:` lines and nothing else, so the same version repeated in a workflow's header comment, a README or a test's expected string survives the weekly bump — and the prose around it then describes a version the file no longer uses. Name the action `owner/name` in prose and let the one `uses:` line carry the rest. `git grep -n -E '[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+@v[0-9]+' -- . ':!*.lock.json'` lists every candidate; the `uses:` lines among the hits are the ones to leave alone.

### Platform-sensitivity gate — Windows development, Linux CI

The failure this exists to prevent, named plainly: **a change that is green on every local gate and
red on the CI runner, discovered after it is on `main`.** Every workflow in `.github/workflows/`
runs on `ubuntu-latest` (`corpus-nightly` on a self-hosted Linux box); every local gate — implement,
review, test, verify — runs on Windows; merges are fast-forward pushes, so the Linux verdict arrives
once `main` has already moved. It has happened: `Uri.TryCreate("/a/t.png", UriKind.Absolute)`
returns `true` on Unix, where a rooted POSIX path parses as an implicit `file:` URI, and `false` on
Windows, so the playground's `SampleGallery.Resolve` selected a different refusal branch per OS.
`apps-ci` was red across three consecutive pushes to `main` before `b156759c` reordered the checks.

**The one non-Linux leg, and why it leaves this section standing.** `release.yml`'s `native-shim`
matrix runs on `windows-latest` and `macos-latest` as well as `ubuntu-latest`: ADR-019 §Cross-RID
build measured `x86_64-pc-windows-msvc` and `aarch64-apple-darwin` failing to LINK from Ubuntu for
want of a linker, and priced and refused both alternatives (a GNU-ABI `.dll`, and `osxcross`
redistributing the Apple SDK), so each shipping RID's `cdylib` is built by the toolchain its own
platform ships. That is not a Windows verdict on managed code and does not become one: those legs
run `cargo` over `native/` and nothing else — no .NET build, no test in `rendlio.sln`, no
`apps/**` — and they run only on a version tag, by which time `main` has long since moved. The
asymmetry this section exists for is unchanged, and so is the checklist below.
`tests/Rendlio.Cli.Tests/PlatformSensitivityGateTests.cs`'s `NonLinuxLegs` is where that argument
is recorded in a form the suite enforces: it resolves every `runs-on:` through the job's own
`strategy.matrix`, fails on any it cannot resolve to a literal, and fails on a Windows or macOS
runner that is not on the list — and equally on a list row that no longer matches any job.

The class runs both ways, and the other direction is the one CI cannot help with at all:
`File.Move(overwrite: true)` throws `UnauthorizedAccessException` on **Windows** only (RE-88, and
why `src/Rendlio.Engine/TransientLockRetry.cs` exists). No ubuntu run will ever see that; the local
gates are the only ones that can.

**The checklist.** Before handing a diff on, ask whether it touches any of these:

| # | Class | What differs between the two |
|---|---|---|
| 1 | `Uri` parsing over path-like strings — `Uri.TryCreate(…, UriKind.Absolute)`, `new Uri(string)` | a rooted POSIX path (`/a/t.png`) is an absolute `file:` URI on Unix and not a URI at all on Windows; a UNC or drive-letter path inverts it (`b156759c`) |
| 2 | Path separators, rooting, case | `Path.DirectorySeparatorChar`, `Path.IsPathRooted`, `Path.GetFullPath`: `\` separates only on Windows, and a Linux filesystem is case-sensitive — a file the runner cannot find by a differently-cased name opens fine here. `Path.PathSeparator` is the same class one level up and is worse, because it is what splits a *list*: `RENDLIO_FONTS_DIR` is `;`-separated here and `:`-separated on the runner (FS-10 OPEN-15), so one variable that parses as two directories on one platform parses as one — or, with a drive letter in it, as three — on the other |
| 3 | Culture-dependent parsing, formatting, comparison | mostly closed already (CA1304/1305/1307/1309/1310/1311 are errors, `InvariantGlobalization` is on for executables), but the ICU build differs between this box and the runner, so any comparison, sort or casing that is not `Ordinal`/invariant can still diverge |
| 4 | File locking, `File.Move`/replace/delete semantics | against a handle another process holds, Windows refuses with `UnauthorizedAccessException` or a sharing violation where Linux simply succeeds (RE-88) |
| 5 | Process and console encodings | a *published* apphost writes redirected stderr in the console OEM code page on Windows and UTF-8 on Linux, so a non-ASCII assertion passes on one and fails on the other (RE-281) |
| 6 | LF/CRLF, and lock-file churn | `.gitattributes` normalises the checkout to LF, but a tool that writes CRLF, or a restore that rewrites `packages.lock.json`, reddens the Linux format and locked-restore gates only (RE-45, RE-337) |
| 7 | An assembly that starts calling into a native library — SkiaSharp, HarfBuzzSharp — without a Linux native-asset package | their nuspecs bring the Win32 and macOS satellites and no Linux one, so a P/Invoke that resolves here throws `DllNotFoundException` on the runner. The trigger is **not an API in the diff**: RE-628 added FS-03 §11's header shaping with no `.csproj` line at all, and `Rendlio.Layout.Tests` — which had never shaped text — went 40 red on ubuntu, every one of them `libHarfBuzzSharp`. Ask what an assembly newly *calls*, not only what it names; the fix is the `*.NativeAssets.Linux*` package on the **test project**, never on the library, where it would land in every consumer's graph |
| 8 | A `.ps1` a workflow runs — an unquoted wildcard among a native command's arguments | PowerShell **glob-expands** an argument to a native command on Unix when the argument is not quoted and files match it, and never does on Windows. RE-690's `& java -cp (Join-Path $binaries '*')` was one argument here and one-per-jar on the runner, the second landing in the main-class position: `java` exited 1, the gate's version check saw a tool that would not answer, and `verapdf-gate.ps1` exited **2 on every CI run** while staying green under every local gate. Quote it — `-cp "$classpath"` — and both platforms pass one argument. The same asymmetry reaches `?` and `[…]` |

`OperatingSystem.IsWindows()` in a diff is the same signal by other means: the branch exists
because the platforms differ, and only one of the two is under a local gate.

**Row 8's remedy is not the same as the others'.** `linux-gate.ps1` builds and tests a *solution*
inside the container; it never invokes a script in `tools/`, so no scope of it can observe a repo
`.ps1` behaving differently on Linux. Run the script itself there — `-Probe`, or a container with
the tree copied in — and `Rendlio.Cli.Tests.PlatformSensitivityGateTests` holds the static half:
every `.ps1` a workflow runs is parsed, and an unquoted wildcard in a native command's arguments
fails the build here rather than the workflow there.

**The rule.** A diff that touches `apps/**` — whose only test lane, `apps-ci`, is Linux-only — or
that touches any row above anywhere in the tree, runs the Linux leg before the work item advances
past verification. Its last lines go in the PR, the way a test count does.

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 apps       # apps/apps.sln — playground + CLI conformance
pwsh -File tools/linux-gate/linux-gate.ps1 engine     # rendlio.sln, and tools/test-gate over the run
pwsh -File tools/linux-gate/linux-gate.ps1 native     # native/native.sln — needs build.ps1 -Rid linux-x64 first
pwsh -File tools/linux-gate/linux-gate.ps1 apps/playground-api/tests/Rendlio.Playground.Api.Tests
pwsh -File tools/linux-gate/linux-gate.ps1 apps -Filter 'FullyQualifiedName~SampleGalleryTests'
```

When a divergence is *suspected* rather than observed, measure it rather than reasoning about it —
the first hard rule, pointed at the platform instead of at Excel. `-Probe` runs a command in the
same container, against the same copy of the tree:

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 -Probe 'echo Console.WriteLine\(Uri.TryCreate\(\"/a/t.png\",UriKind.Absolute,out _\)\)\; > /tmp/u.cs && dotnet run /tmp/u.cs'
# -> True on Linux. False on Windows, in the same one line, is the whole of b156759c.
```

**What a pass does not say.** It is not CI: no `dotnet format` (both workflows already run it on
Linux), no locked-mode restore (`RestoreLockedMode` is on under `RENDLIO_LOCKED_RESTORE` only,
which every workflow but `dependabot-lockfiles.yml` sets and this leg does not), no Azurite,
and the image is the SDK image rather than the runner's. It says one thing, which is the thing the
Windows gates cannot: this scope builds and its tests pass on Linux.
`tools/linux-gate/README.md` carries the mechanics and the caveats.

### When the container engine goes away

Every storage-backed row under `apps/` reaches its emulator through a container engine — Rancher
Desktop's WSL engine on this project's boxes, not Docker Desktop, which is why `docker.exe` resolves
under `C:\Program Files\Rancher Desktop\`. **That engine stops under sustained load, and when it
does it takes rows in unrelated lanes with it.** Measured over twelve solution-wide legs: two
concurrent `dotnet test apps/apps.sln` runs, three pairs per round, and the engine went down twice —
about 21 minutes into round one and about 31 minutes into round two. Both times the npipe
`//./pipe/docker_engine` was simply absent and both WSL distributions (`rancher-desktop`,
`rancher-desktop-data`) reported `Stopped`. It does not self-heal: the app's own processes were up
while `rdctl list-settings` answered `Error: connection refused`.

**Cause is open and is deliberately not asserted.** Several builds share the box, so a sibling
restarting Rancher Desktop fits the evidence as well as WSL falling over under load does.

**The regime limit, which is the part to read before choosing an acceptance criterion.** An
acceptance criterion of the form *"run the solution-wide suite under a competing solution-wide run,
N times in a row"* **does not complete on this box** — both rounds above got two pairs in before
losing the engine, so eight of the twelve legs had no verdict to give. RE-550, RE-540 and RE-561 all
carry a criterion in that shape; do not spend an hour rediscovering this. What is sustainable, and
what the same evidence shows is *stronger*:

- **One solution-wide run**, plus a **targeted loop** on the scope under test — repetition where it
  is cheap, breadth once.
- **A same-process control** beats a repeat. In those twelve legs an unfixed sibling copy was red in
  12 of 12 while the fixed lane was perfect in every leg the engine survived: contention was present
  and demonstrably hitting something, which is what a repeat is trying to establish.
- **Probe the engine before and after every leg** and log it (`docker version`, container count). It
  is what makes attribution a fact instead of a guess, and it is two seconds.

**Recognising it, when a red has already happened.** One event arrives as three unrelated-looking
failures: `Failed to connect to Docker endpoint` from provisioning; a
`DockerContainerNotFoundException` out of Testcontainers' own `ResourceReaper` followed by probe
deadlines, which reads exactly like a retry that did not work; and — the expensive one —
`No connection could be made because the target machine actively refused it` on individual rows in
several lanes at once, long after provisioning succeeded, with no fixture on the stack. All three
now say so themselves: `apps/testing/ContainerEngine.cs` is compiled into all five Lane B suites and
puts one sentence on the failure naming the engine. `apps/testing/README.md` has the rest.

**Recovering it.** `rdctl shutdown`, then relaunch `Rancher Desktop.exe`; the engine answered again
in 30-50 s both times. Re-run the whole assembly afterwards — a red measured across the outage is
not a verdict, and neither is a green one.

### When the base moves under a round

The failure this exists to prevent, named plainly: **a branch that is green on every gate, replayed
onto a `main` that is green on every gate, producing a `main` that is red.** It has happened.
RE-674's final round ran the whole solution on base `3499fa64f` (2026-11-06, 12:19) and came back
clean. During that round, RE-802 landed `tests/Rendlio.Ooxml.Tests/Rfc0004M1CoverageRuleTests.cs`
(`5963c43b7`; its ten commits reached `main` in one fast-forward after 13:40, while the round's
gates were running): a test that opens `spec/features.yaml` and holds RFC-0004's Appendix A to the
set of M1 ids the registry gives no fixture. RE-674's one registry edit —
`fixtures: [PNG/pattern-naming]` on `F-PNG-naming` — took an id out of that set without clearing
the RFC's marker, which is exactly the disagreement the new test was written to catch. The branch
was replayed onto the moved base and pushed at 22:19 with no gate taken on the replayed tree, and
`main` was red in both TFMs for the next fifteen and a half hours, until RE-677's `505f5f31a`.

Every check the round *did* make was true. The ten incoming commits touched seven files, none of
them among the branch's twenty; `git merge-tree --write-tree` was clean; RE-802 touched neither
`spec/features.yaml` nor any FS document the branch's tests read. That answers one direction of the
question — **do the incoming commits change anything my tests read?** — and it was the only
direction asked. The converse is the one that fired: **do the incoming commits add or change a test
that reads anything I changed?** A test that reads a repo file by path — a census, in this repo's
vocabulary — has an input no file-overlap check can see, because the input is the file it *reads*,
not the file it lives in. Such tests are the norm here rather than the exception: a string literal
naming a `spec/` or `docs/` path sits in more than two hundred source files under `tests/` and
`tools/`, before counting `RepoPaths.*`, `Doc(…)` and directory enumerations.

**The rule.** A green branch plus a green base is not a green merge; the merge candidate is what
ships. When `origin/main` moves during a round and the branch is not replayed and re-gated in place,
the pre-measurement runs in *both* directions before the round is called finished:

1. **Incoming changed files ∩ inputs of this branch's tests** — the direction taken today.
2. **Inputs of the incoming added or changed tests ∩ this branch's changed files.**

```bash
BASE=$(git merge-base origin/main HEAD)   # the base the gates were taken on
NEW=$(git rev-parse origin/main)          # where main is now (fetch first)
# Direction 2, step 1: the test files the base move brings in — everything under tests/ (the
# directory tests/Rendlio.Harness has no Tests in its name; a *Tests* glob alone drops every one
# of its test files), the *Tests* directories under tools/ and apps/, and the helpers under
# apps/testing/ that the apps suites compile in.
INCOMING=$(git diff --name-only "$BASE..$NEW" -- \
  tests/ ':(glob)tools/*Tests*/**' ':(glob)apps/**/*Tests*/**' apps/testing/)
# Step 2: what those files READ, intersected with what this branch changed. Any line printed means
# the round is not finished; nothing printed (exit 1) means this direction is clear. The grep sees
# path literals, slash-form and bare segments such as Path.Combine(root, "spec", "features.yaml");
# a bare segment over-matches (every changed path under spec/), which is the safe direction. It
# does not see helpers: open each file for RepoPaths.*, Doc(…), Fixture(…) and directory
# enumerations, whose input is everything under the directory.
for f in $INCOMING; do git show "$NEW:$f" 2>/dev/null; done \
  | grep -o -E '"[^"]*(spec|docs|tools|src|apps|tests|[.]github)(/[^"]*)?"' | tr -d '"' \
  | grep -F -f - <(git diff --name-only "$BASE" HEAD)
```

On RE-674's round this prints `spec/features.yaml` — the file the branch changed and the incoming
test reads — where the direction-1 overlap was, correctly, empty. Either intersection non-empty
means: rebase, or materialise the merge candidate as below, and re-run at least the assembly that
owns the intersecting test — the whole solution when that test is a census, because the grep above
is only the part of its inputs a grep can see.

**Gate the tree that ships.** The fast-forward replay that merges a behind branch runs, today, no
gate on the tree it pushes, so the round before it is the last place the merge candidate can be
measured. It can be, without touching the branch:

```bash
KEY=RE-nnn   # this round's tracker key: rounds run in parallel on this box and share C:/t
TREE=$(git -c rerere.enabled=false merge-tree --write-tree --no-messages origin/main HEAD) \
  || { echo "conflict: the replay is not mechanical - rebase instead" >&2; false; } \
  && SHA=$(git commit-tree "$TREE" -p origin/main -m "scratch: merge candidate") \
  && git worktree add --detach "C:/t/cand-$KEY" "$SHA"   # short: deep TEMP paths break MAX_PATH
# build and test inside it — global.json and the repo tools resolve from the current directory
git worktree remove --force "C:/t/cand-$KEY" && git worktree prune
```

On a conflict `merge-tree --write-tree` exits non-zero and prints the conflicted stages after the
tree id — `--no-messages` drops only the informational block, so nothing in its output says
"conflict" — which is why the guard above says it and stops the chain: the replay is not mechanical
and the answer is a rebase, not a scratch tree. Run on RE-674's own round the recipe writes the tree
the round recorded (`528ed80c5`), and in that tree `Rfc0004M1CoverageRuleTests` fails, 1 of 8 in
each TFM — the verdict `main` carried for the next fifteen and a half hours, available inside the
round for the cost of one project build. As with the platform gate above, CI runs the suite on every
push to `main` — after the push. It is the after-the-fact instrument, not the gate.

## 7. Team topology

- The maintainer is the **steward** of every front (engine areas, harness, playground, site): review, OPEN-item arbitration, and gate evidence.
- Weekly: gate-metric review (URS TEAM-03) + OPEN-items triage. OPEN items older than 2 weeks get a scheduled discovery task.
