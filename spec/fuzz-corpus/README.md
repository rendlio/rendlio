# `spec/fuzz-corpus/` — minimised crash regressions

FS-12 §14.2: *"New crashes are minimised and committed as regression seeds."* This tree is where
they go.

## Layout

```
spec/fuzz-corpus/<Target>/<short-descriptive-name>
```

`<Target>` is the harness target name (`OoxmlPackage`, `PackageParts`, `SheetXml`, …) — the same name `spec/fuzz-seeds/` uses and the same
one the nightly matrix passes on the command line. Without it a committed crash is un-replayable:
nothing in the bytes says which target produced it.

Give the file a name that says what it broke (`eocd-offset-overflow`, `zip64-extra-truncated`),
not the `id:000000,sig:06,…` AFL assigned it. No extension is required.

## What is committed with a crash

1. **The minimised input.** `afl-tmin` first — a 400-byte repro is a regression test, a 60 KB one
   is a liability.
2. **A line in the target's section below**: the date, the W-code or exception it produced before
   the fix, and the WI/PR that fixed it.
3. **The ledger row closed out** in `spec/fuzz-crashes.json` — `state` moves to `fixed` with the
   `fixedUtc` date and the same repro path. Until then the crash counts as open in the weekly
   `security-status.json` artifact and, per FS-12 §14.5, blocks the release.

Note the ordering that follows from this: a crash is filed in the ledger **first** (within 24
hours, per the SLA) and its bytes land here **only once the fix does**. Committing the bytes of a
crash that still reproduces turns the replay net below red on every PR, which is the correct
behaviour of the net and the wrong way to file a crash. The unpublished fuzzing-ops note is the
procedure.

## The regression net

`tests/Rendlio.Fuzz.Tests/FuzzTargetReplayTests.cs` walks every file here and replays it through
its target on every PR. A crash that comes back fails the build — which is the whole point of
committing the bytes rather than just filing the finding. FS-12 §14.5 makes an open fuzz crash a
release blocker; this is the mechanism that keeps a *closed* one closed.

Replay one by hand exactly as the nightly triage step does:

```bash
dotnet publish tests/Rendlio.Fuzz -c Release -o fuzz-bin
dotnet fuzz-bin/Rendlio.Fuzz.dll <Target> spec/fuzz-corpus/<Target>/<file>
```

An input that is *refused* by a guard is not a crash — the harness prints the W-code and exits 0.
Only an undeclared exception counts, and that is what these files pin.

## Crashes filed so far

### `SheetXml`

- `empty-cell-reference.xml`, 2026-12-30: `<c r=""/>`. Before the fix an `ArgumentException`, so exit 5;
  now the cell is skipped with W1016. RE-1912.

### `PackageParts`

- `relationship-without-target.parts`, 2026-12-30: an external relationship with `Target=""`. Before the
  fix an `ArgumentException`, so exit 5; now the link is reported under the relationship's own name.
  RE-1912.

Both were found within twenty seconds of the first run in which the targets drove the readers and not
only the guard in front of them.
