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
  `*.sln` is the one documented charset exception (Visual Studio always writes it BOM-first).
- `spec/features.yaml` ↔ code constants ↔ report output ↔ fixtures cross-validated.
- Every committed workbook under `spec/` has exactly one `spec/excel-verdicts.json` row and its recorded SHA-256 matches the bytes (`tools/fixture-verdicts check`, run by `dotnet test`).
- Warning-code uniqueness and range ownership (FS-00 §8).
- Canonical IR serializer is the only serializer in tests.
- `cli-spec.json` snapshot (FS-10 §8).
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

- **Clean room:** never paste, port, or paraphrase code from Aspose, GemBox, Syncfusion, IronPDF, or any non-permissive project. Never install competitor products in the dev environment or accept their EULAs. Permissively-licensed OSS (MIT/Apache/BSD/OFL) may be used *as dependencies* or with attribution-compliant vendoring — record it in an ADR + SBOM.
- **Look-alike hygiene:** if a change contains code suspiciously identical to a known project, flag it in the PR; reviewers reject verbatim look-alikes.
- **No secrets in the repo, ever** (CI secret-scans; see MANAGER-TODO for the secrets inventory and where each lives).

## 6. Operating tips (practical)

- Load `FS-00` + your module FS + `spec/features.yaml` into context; you rarely need more.
- Prefer extending the module's warning/message tables over inventing strings inline.
- When touching layout math, always add a `--deterministic` double-run diff test.
- Big files: the corpus is not in this repo (separate storage, FS-13); unit fixtures stay small (<200 KB each).
- If two modules disagree, FS-00 governs; file the reconciliation issue rather than silently picking one.

## 7. Team topology

- The maintainer is the **steward** of every front (engine areas, harness, playground, site): review, OPEN-item arbitration, and gate evidence.
- Weekly: gate-metric review (URS TEAM-03) + OPEN-items triage. OPEN items older than 2 weeks get a scheduled discovery task.
