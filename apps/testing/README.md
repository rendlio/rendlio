# `apps/testing/` — source shared between Lane B suites, by `<Compile Include>` and nothing else

One file lives here today, `ContainerEngine.cs`, and the directory exists to hold the answer to a
question that has no other good home: **what may a diagnostic that belongs to all five Azurite
helpers actually be?**

## Not a project, and that is the decision

There is no `.csproj` here and there must not be one. Each suite that needs this source links it:

```xml
<Compile Include="..\..\..\testing\ContainerEngine.cs" Link="ContainerEngine.cs" />
```

That is the repository's existing answer to the same problem one milestone up:
`tests/Rendlio.Harness/FakeTimeProvider.cs` and `ZipBuilder.cs` are compiled into four M1 suites
exactly this way. What it buys here:

- **No new `packages.lock.json`.** A project directory under `apps/` acquires one, and the licence
  gate then wants every `spec/dependency-policy.json` row that could reach it to name it.
- **No new `PackageReference` anywhere.** `ContainerEngine.cs` uses the BCL and `Azure.Core`, and
  every one of the five suites already has both — three of them transitively, through the project
  they test.
- **One copy of the source, four `internal` copies of the type.** Which is right: nothing here is
  API, and no lane can be made to depend on another lane's version of it.

## Why the five helpers are not merged instead

Because they disagree for reasons that are each correct:

| Helper | Starts a container? | Why |
| --- | --- | --- |
| `apps/converter-worker/tests/…/AzuriteFixture.cs` | yes, Testcontainers | ADR-010 re-measured the closure for Lane B |
| `apps/playground-email/tests/…/AzuriteFixture.cs` | yes, Testcontainers | same |
| `apps/playground-api/tests/…/AzuriteStorage.cs` | no | `tools/linux-gate` mounts no docker socket, and this lane's gate must stay readable |
| `apps/playground-api/jobs/…/Azurite.cs` | no | same |

Merging them means overruling one of those. What they share is a **hazard**, not a design — so the
hazard is what is shared.

## What `ContainerEngine` is for

A container engine that goes away mid-run is indistinguishable from a real storage failure: it
arrives as a provisioning error, as a container that vanished mid-readiness, or as ordinary rows in
three unrelated lanes failing their assertions on a refused port. `ContainerEngine` asks the
engine's endpoint one question — does it accept a connection — and turns any of those three into one
sentence that says the engine stopped answering.

The measured incident behind it is recorded in this project's test-results notes
(`docs/internal/test-results` — RE-550), sections "The twelve legs", "Attribution" and "The engine
went down twice". The recovery, and the verification regime that avoids meeting it at all, are in
`docs/DEVELOPMENT.md` §6, "When the container engine goes away".

## The one rule for wiring it into a sixth helper

There are two seams, and they must not be put on the same call:

- **`ContainerEngine.Note()`** goes on a helper's own failure reports, which are the paths where the
  helper is on the stack and owns the message.
- **`ContainerEnginePolicy`** goes on the clients a helper hands to **rows**, which are the paths
  where nothing but the Azure SDK is on the stack and there is no report to append to.

A helper's own reachability probe is the first kind, never the second — it has a report waiting for
it. Give a probe a watched client and the same 60-word paragraph is printed twice for one event:
once inside the failure the report quotes onto its first line, once appended below it, plus a second
engine probe to produce the copy. That regressed the whole deliverable and was caught in review; the
two Testcontainers fixtures now build their probe clients from the same options factories as their
row clients, minus the policy, which is the line `apps/playground-api/jobs/…/Azurite.cs` drew first.
`Rendlio.Playground.Worker.Tests.AzuriteFixtureReportTests` pins it.
