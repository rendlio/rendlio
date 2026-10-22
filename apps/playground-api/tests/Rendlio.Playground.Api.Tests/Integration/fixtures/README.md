# FS-16 §13 — the service integration fixture ledger

This directory is the ledger for the playground's **service integration suite**: one directory per
FS-16 §13 row, carrying the row's own text and the argument for how this suite drives it. The tests
are the files named in each row's "Where"; they live one level up, in `Integration/`.

**This suite IS the lane's fixture ledger** (the lane's fixture-debt rule). A row with no directory
here is a row nobody wrote down, and `FixtureLedgerTests` fails the build on it — in both directions,
plus on a directory that no longer matches a row, a row no test class claims, and a claiming class
that is outside the promote gate's filter or outside the collection that owns the emulator.

## Running it

The suite needs a reachable Azurite serving **blobs, queues and tables**, and the stub CLI's build
output beside this suite's (`dotnet build apps/apps.sln` puts it there).

```bash
docker run --rm -p 10000-10002:10000-10002 mcr.microsoft.com/azure-storage/azurite:3.34.0
dotnet test apps/apps.sln --filter "Suite=integration"
```

`PLAYGROUND_API_TEST_STORAGE` points the suite at an emulator on other ports;
`PLAY_CLI_CONVERT` / `PLAY_CLI_DIAGNOSE` point it at a different binary under test, which is what
swap day does. With no emulator the rows skip with the command that unskips them — except under
`GITHUB_ACTIONS`, where they never skip, because `apps-ci.yml` runs Azurite as a service container
and a job that answered a broken emulator with a skip would report green over tests that never ran.

## The promote gate

`--filter "Suite=integration"` selects exactly these rows and nothing else. That is the selection the
ops workflow uses for `play-staging` → `play-prod`: the suite is the gate, and a row that is not
inside the filter is a row the gate does not run — which `FixtureLedgerTests` is what stops happening
by accident.

## Two deviations, recorded

1. **The path.** FS-16 §13 says `playground/tests/fixtures/`, which is not a directory the FS-00 §4
   monorepo layout has. This tree is the documented fallback: inside the lane directory,
   CODEOWNERS-covered, with the fixture ids kept EXACTLY.
2. **Who starts the emulator.** The plan said "Testcontainers/Azurite"; this suite takes an
   already-running emulator instead, which is the lane's standing decision and is measured rather
   than preferred — `tools/linux-gate`'s SDK container mounts no Docker socket and runs this same
   solution, so a Testcontainers rung here would paint that mandatory gate red on every future
   change in this lane. It is the same emulator either way; only who starts it differs.

## The rows

| # | fixture id | what it exercises | driven in |
|---|---|---|---|
| 1 | `play-happy-basic` | Full happy path with a 3-page workbook | `HappyPathRows.cs` |
| 2 | `play-encrypted-cfb` | Password-protected xlsx (CFB wrapper) | `UploadRefusalRows.cs` |
| 3 | `play-oversized-11mb` | 11 MB upload | `UploadRefusalRows.cs` |
| 4 | `play-renamed-zip` | `.docx` bytes renamed `.xlsx` | `EngineOutcomeRows.cs` |
| 5 | `play-xlsm-with-vba` | .xlsm containing vbaProject.bin | `EngineOutcomeRows.cs` |
| 6 | `play-hostile-zipbomb` | FS-01 zip-bomb fixture | `HostileRows.cs` |
| 7 | `play-timeout-file` | Pathological layout file | `HostileRows.cs` |
| 8 | `play-turnstile-invalid` | Bad token (mocked siteverify) | `UploadRefusalRows.cs` |
| 9 | `play-rate-limit-11th` | 11th POST in one hour from one IP | `SurfaceRows.cs` |
| 10 | `play-poison-message` | Worker crash injection ×4 dequeues | `WorkerResilienceRows.cs` |
| 11 | `play-ttl-cleanup` | Blobs aged > 60 min | `RetentionRows.cs` |
| 12 | `play-email-flow` | done + email option (Postmark mocked) | `NotificationRows.cs` |
| 13 | `play-samples-gallery` | GET /v1/samples, incl. with `PLAY_ENABLED=false` | `SurfaceRows.cs` |
| 14 | `play-diagnose-privacy` | POST /v1/diagnose happy path | `SurfaceRows.cs` |
| 15 | `play-killswitch-body` | POST with `PLAY_ENABLED=false` | `UploadRefusalRows.cs` |
