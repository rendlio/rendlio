## Summary

<!-- One paragraph: what this PR does and why. Link the issue if there is one. -->

## Spec anchor

Implements / changes: **FS-__ §__**

<!-- Every engine PR anchors to a spec section. If no FS section covers the change,
     the spec change comes first — in this PR or a preceding one. -->

## Definition of done

- [ ] **FS anchor implemented** — behaviour matches the cited FS section exactly; any deviation is called out below, never silently shipped
- [ ] **Feature registry** — `spec/features.yaml` entries added/updated for every feature touched; `dotnet run --project tools/gen-features -- --check` passes locally (`Features.g.cs` regenerated, never hand-edited)
- [ ] **Fixtures first** — new behaviour has fixtures at `spec/fixtures/<AREA>/<name>/` (input.xlsx + README.md + expected.ir.json and/or assertions), written before the implementation
- [ ] **Compat-report coverage** — every degradation or unsupported path reports through a generated `Features.*` constant (RENDLIO003); nothing degrades silently (FS-09)
- [ ] **Determinism double-run** — the conversion run twice with `--deterministic` produces byte-identical output (`cmp` on Linux/macOS, `fc /b` on Windows); no `DateTime.Now` / `Random` / `Guid.NewGuid` in engine paths (RENDLIO002)
- [ ] **No new analyzer suppressions** — no new `#pragma warning disable`, `[SuppressMessage]`, GlobalSuppressions entry, or `.editorconfig` severity downgrade; if one is genuinely unavoidable, justify it under Notes
- [ ] **OPEN items raised** — no guessed Excel behaviour (the phrase "as Excel does" is banned, per FS-00); every unspecified behaviour encountered here has an OPEN-n issue (open-decision template) and ships the documented fallback (report unsupported + warning)
- [ ] **Provenance** — confirmation that nothing in the change is copied from, or resembles, competitor or non-permissive code (docs/DEVELOPMENT.md §5)

## OPEN items raised by this PR

<!-- Links to OPEN-n issues, or "none". -->

## Notes for the reviewer

<!-- Anything non-obvious: trade-offs, deliberate deviations, expected.ir.json changes
     and why they are correct, follow-ups. -->
