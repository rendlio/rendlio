# `apps/testing/` — source shared between Lane B suites, by `<Compile Include>` and nothing else

One file lives here today, `ContainerEngine.cs`, and the directory exists to hold the answer to a
question that has no other good home: **what may a diagnostic of the
storage helper actually be?**

## Not a project, and that is the decision

There is no `.csproj` here and there must not be one. Each suite that needs this source links it:

```xml
<Compile Include="..\..\..\testing\ContainerEngine.cs" Link="ContainerEngine.cs" />
```

That is the repository's existing answer to the same problem: `tests/Rendlio.Harness/FakeTimeProvider.cs`
and `ZipBuilder.cs` are compiled into four engine suites exactly this way. A project of its own would
need a `packages.lock.json`, and the licence gate would then want every row that could reach it to name
it. One suite links the file today (`Rendlio.Playground.Worker.Tests`); three more did until the
playground's services left the tree.

## What `ContainerEngine` is for

A container engine that goes away mid-run is indistinguishable from a real storage failure: it
arrives as a provisioning error, as a container that vanished mid-readiness, or as ordinary rows in
three unrelated lanes failing their assertions on a refused port. `ContainerEngine` asks the
engine's endpoint one question — does it accept a connection — and turns any of those three into one
sentence that says the engine stopped answering.

The measured incident behind it is recorded in the project's unpublished test-results notes
(RE-550), sections "The twelve legs", "Attribution" and "The engine
went down twice". The recovery, and the verification regime that avoids meeting it at all, are in
`docs/DEVELOPMENT.md` §6, "When the container engine goes away".

## The one rule for wiring it into another helper

There are two seams, and they must not be put on the same call:

- **`ContainerEngine.Note()`** goes on a helper's own failure reports, which are the paths where the
  helper is on the stack and owns the message.
- **`ContainerEnginePolicy`** goes on the clients a helper hands to **rows**, which are the paths
  where nothing but the Azure SDK is on the stack and there is no report to append to.

A helper's own reachability probe is the first kind, never the second — it has a report waiting for
it. Give a probe a watched client and the same 60-word paragraph is printed twice for one event:
once inside the failure the report quotes onto its first line, once appended below it, plus a second
engine probe to produce the copy. That regressed the whole deliverable and was caught in review; the
fixture now builds its probe clients from the same options factories as its row clients, minus the
policy.
`Rendlio.Playground.Worker.Tests.AzuriteFixtureReportTests` pins it.
