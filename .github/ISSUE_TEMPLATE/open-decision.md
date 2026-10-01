---
name: "OPEN decision — Excel behaviour discovery"
about: "Track an unspecified Excel behaviour: probe workbook → oracle rig → FS update → fixtures → implement. Never guess."
title: "OPEN-n: <one-line statement of the unspecified behaviour>"
labels: ["open-decision"]
---

<!--
Rule (FS-00, hard): never guess Excel behaviour — the phrase "as Excel does" is banned.
When a spec is silent, the code ships the documented fallback (report unsupported +
warning) and THIS issue tracks turning the unknown into a specified, fixtured,
implemented behaviour. Replace "n" in the title with the next free number (search
existing issues for "OPEN-" before picking one).
-->

## 1. Behaviour in question

<!-- What exactly is unspecified or ambiguous? Which FS section should cover it but is
     silent? Where did it surface — a fixture, a corpus file, a code review, a support
     report? Attach or reference the triggering workbook if there is one. -->

- FS section that should cover it: FS-__ §__
- Surfaced in:

## 2. Fallback currently shipped

<!-- The interim behaviour must already follow FS-00: report unsupported through a
     generated Features.* constant and emit a warning. If it does not yet, that fix is
     a prerequisite PR, not part of this discovery. -->

- Feature ID reporting the degradation: `Features.`
- Warning text emitted:

## 3. Probe workbook

<!-- Design the smallest workbook(s) that isolate the behaviour, including the edge
     values (empty, zero, negative, overflow, locale-sensitive, interacting features).
     Document in the README what each cell/sheet probes. -->

- [ ] Probe workbook(s) committed at `spec/fixtures/<AREA>/<name>/` (input.xlsx + README.md)

## 4. Oracle rig run

<!-- Render the probe on the Excel-oracle rig (FS-13). Record the exact Excel
     build/version — behaviour can differ between builds — and capture the print output
     (PDF and/or screenshots). Reference renders are stored with the corpus in Azure
     Blob (see .github/workflows/corpus-nightly.yml), not in this repo. -->

- Excel build/version used:
- [ ] Reference output captured and stored with the corpus
- Observed behaviour (including edge cases):

## 5. FS update

- [ ] FS section updated with the now-specified behaviour (PR: #__)
- [ ] Steward of the affected front approved the spec change

## 6. Fixtures + implementation

- [ ] Fixture(s) with expected.ir.json and/or assertions committed BEFORE the implementation
- [ ] `spec/features.yaml` updated; `dotnet run --project tools/gen-features -- --check` passes
- [ ] Implementation PR merged (PR: #__); interim fallback removed
- [ ] Compat report no longer flags this behaviour as unsupported

<!-- Done = every box ticked. Close only after the implementation PR merges. -->
