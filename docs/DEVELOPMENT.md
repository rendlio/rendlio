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

- **Clean room:** never paste, port, or paraphrase code from Aspose, GemBox, Syncfusion, IronPDF, or any non-permissive project. Never install competitor products in the dev environment or accept their EULAs. Permissively-licensed OSS (MIT/Apache/BSD/OFL, plus CC0-1.0 for public-domain dedications — FS-00 §5 is the list, ADR-016 argued the CC0 addition) may be used *as dependencies* or with attribution-compliant vendoring — record it in an ADR + SBOM. Share-alike is not permissive for this purpose: `CC-BY-SA-*` is banned alongside the GPL family, and the `licence-gate` patterns enforce both.
- **Look-alike hygiene:** if a change contains code suspiciously identical to a known project, flag it in the PR; reviewers reject verbatim look-alikes.
- **No secrets in the repo, ever** (CI secret-scans; see MANAGER-TODO for the secrets inventory and where each lives).

## 6. Operating tips (practical)

- Load `FS-00` + your module FS + `spec/features.yaml` into context; you rarely need more.
- Prefer extending the module's warning/message tables over inventing strings inline.
- When touching layout math, always add a `--deterministic` double-run diff test.
- Big files: the corpus is not in this repo (separate storage, FS-13); unit fixtures stay small (<200 KB each).
- If two modules disagree, FS-00 governs; file the reconciliation issue rather than silently picking one. Two **peer** modules are settled by FS-00 §15's three rules — scope first, then fidelity — and the outcome has to land in every module a reader arrives from, in the same change.

### Platform-sensitivity gate — Windows development, Linux CI

The failure this exists to prevent, named plainly: **a change that is green on every local gate and
red on the CI runner, discovered after it is on `main`.** Every workflow in `.github/workflows/`
runs on `ubuntu-latest` (`corpus-nightly` on a self-hosted Linux box); every local gate — implement,
review, test, verify — runs on Windows; merges are fast-forward pushes, so the Linux verdict arrives
once `main` has already moved. It has happened: `Uri.TryCreate("/a/t.png", UriKind.Absolute)`
returns `true` on Unix, where a rooted POSIX path parses as an implicit `file:` URI, and `false` on
Windows, so the playground's `SampleGallery.Resolve` selected a different refusal branch per OS.
`apps-ci` was red across three consecutive pushes to `main` before `b156759c` reordered the checks.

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

`OperatingSystem.IsWindows()` in a diff is the same signal by other means: the branch exists
because the platforms differ, and only one of the two is under a local gate.

**The rule.** A diff that touches `apps/**` — whose only test lane, `apps-ci`, is Linux-only — or
that touches any row above anywhere in the tree, runs the Linux leg before the work item advances
past verification. Its last lines go in the PR, the way a test count does.

```bash
pwsh -File tools/linux-gate/linux-gate.ps1 apps       # apps/apps.sln — playground + CLI conformance
pwsh -File tools/linux-gate/linux-gate.ps1 engine     # rendlio.sln, and tools/test-gate over the run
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
Linux), no locked-mode restore (`RestoreLockedMode` is on under `GITHUB_ACTIONS` only), no Azurite,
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

## 7. Team topology

- The maintainer is the **steward** of every front (engine areas, harness, playground, site): review, OPEN-item arbitration, and gate evidence.
- Weekly: gate-metric review (URS TEAM-03) + OPEN-items triage. OPEN items older than 2 weeks get a scheduled discovery task.
