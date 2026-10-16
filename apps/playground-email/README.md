# `apps/playground-email/` — the FS-16 §7 notification job

The playground's e-mail job: it drains the `emails` queue and sends **one** transactional
`playground-report` message per conversion through Postmark. FS-16 §1 gives it its shape — "`ACA
Job, queue-triggered`" — so it is a run-to-completion process rather than a long-lived service: it
takes messages until the queue is empty and exits, and KEDA starts the next execution when there is
work again.

Contracts of record: **FS-16** (`Rendlio/ops`, private) for the job and the message, and
`apps/converter-worker/README.md` §"The `emails` message" for the value of each field on that
message — the producer wrote that down so this consumer would not have to guess. Where this README
and an FS disagree, the FS governs.

```
src/Rendlio.Playground.Email/          the job — zero NuGet packages, by design
tests/Rendlio.Playground.Email.Tests/  the FS-16 §7 contract suite
Dockerfile                             the image; build context is the REPOSITORY ROOT
```

## What FS-16 §7 asks for, and what is here

> "**Email flow (COM-21 / PLAY-20), optional:** if `options.email` was given and the job is `done`,
> the worker enqueues on queue `emails`: `{ jobId, email, template: "playground-report", context: {
> pages, resultStatus, warningCount, featureSummary } }`. The `playground-email` job sends ONE
> transactional email via Postmark: report summary inline, links to the result page (with the note
> that files expire 1 h after conversion). No marketing-list subscription unless
> `marketingOptIn == true`. The address lives only in the queue message and provider send log; job
> blobs (and thus any stored copy) are deleted within 1 h."

| §7 requirement | Here? |
|---|---|
| consume queue `emails` (`PLAY_EMAILS_QUEUE`) | **yes**, behind `Storage.IEmailQueue` — see below |
| ONE transactional email per job | **yes** — `Jobs.EmailDrain`, dedupe by `jobId` within the execution |
| Postmark, over its REST endpoint, token from Key Vault | **yes** — `Mail.PostmarkEmailSender`, `POSTMARK_SERVER_TOKEN` |
| report summary inline | **yes** — the four `context` values, and nothing else |
| link to the result page + the 1 h expiry note | **yes** — `rendlio.com/playground/r/{jobId}`; **never** a SAS file URL (OPEN-6) |
| no marketing-list subscription unless `marketingOptIn` | **yes**, and structurally — see below |
| the address never leaves the message and the provider log | **yes** — `PrivacyTests` |
| `rendlio_play_emails_sent_total{template}` (§9) | **yes**, through `Diagnostics.IMetrics` |
| poison after N deliveries, count-only logging | **yes** — `PLAY_EMAIL_POISON_DEQUEUES`, default 3 |

**One thing is missing that is not a step: the queue adapter.** `Storage.IEmailQueue` is a port, and
the only implementation registered today is `UnconfiguredEmailQueue`, which fails every call with an
explanation. The reason is the lane's dependency rule rather than anything in this service:
`apps/playground-email/` is named in no `spec/dependency-policy.json` `projects` list, so the first
`PackageReference` from this tree is `DEP008` and fails the **engine's** `build.yml` for every open
PR (apps/README.md, "Dependencies"). `spec/` is M1-owned and this lane may not edit it, so the
widening is an M1-queue item and the `Azure.Storage.Queues` adapter is the work item that consumes
it. The converter worker's own storage sat behind exactly this shape for exactly this reason. Until
it merges this job composes, starts, and drains nothing — and the whole FS-16 §7 contract above runs,
and is tested, against an injected port.

## Why this is its own lane root

The B2 work item recommended `apps/converter-worker/jobs/playground-email/`. It cannot go there, and
the reason is a gate rather than a preference.

`tools/licence-gate.Tests`'
`Every_apps_only_pin_names_every_lane_project_directory_its_group_serves` reads **every**
`packages.lock.json` in the repository, groups them by the lane roots each `apps/` `ItemGroup`
`Label` in the root `Directory.Packages.props` names, and requires every pinned id in that group to
name every project directory under those roots in `spec/dependency-policy.json`.
`RestorePackagesWithLockFile` is repo-wide, so a project under `apps/converter-worker/` acquires a
lock file the moment it exists — and the group labelled `apps/playground-api + apps/converter-worker`
pins 44 ids.

**Measured, not predicted.** Two lock files placed at
`apps/converter-worker/jobs/playground-email/{src,tests}/…` make that test report **88 unwidened
pairs** (44 ids × 2 directories) and go red:

```
Azure.Data.Tables -> apps/converter-worker/jobs/playground-email/src/Rendlio.Playground.Email
Azure.Data.Tables -> apps/converter-worker/jobs/playground-email/tests/Rendlio.Playground.Email.Tests
… 86 more
```

That test is a member of `rendlio.sln` and is declared in `spec/test-assemblies.json`, so what goes
red is the **engine's** `build.yml`, on every open PR, with a diff that contains nothing to explain
it. The fix is a `spec/dependency-policy.json` edit — M1-owned surface this lane may not touch (rule
1), and forbidden to this work item explicitly.

A new lane root is under no `apps/` pin group `Label`, so it contributes nothing to that assertion,
and the containment the assertion protects is **stronger** here rather than weaker: this directory is
in no policy row's `projects` list at all, so the first Lane B pin resolved from this tree is
`DEP008` — which is exactly the state the converter worker was in before RE-358, and exactly the
tripwire the adapter's M1-queue item exists to clear. Two smaller consequences point the same way:
`apps/.editorconfig`'s `[*/tests/**.cs]` section matches `apps/<lane>/tests/` and would **not** have
matched `apps/converter-worker/jobs/playground-email/tests/`, so the nested layout needed a fourth
`.editorconfig` section; and `.github/CODEOWNERS` is last-match-wins, so a lane root gets a line of
its own rather than inheriting the worker's.

## Dependencies — why this project has zero NuGet packages

The same rule and the same answer as the converter worker: `apps/README.md` §Dependencies is the
rule, and this directory is named in no policy row, so the generic host arrives as a
**`FrameworkReference` on `Microsoft.AspNetCore.App`** instead. The 10.0.11 shared framework carries
`Microsoft.Extensions.Hosting`, `.Hosting.Abstractions`, `.DependencyInjection`, `.Configuration.*`,
`.Logging.*` and `.Options`. Nothing here serves HTTP; the shared framework is the host library, not
a web server.

**Postmark is reached with a plain `HttpClient` and no client package.** The official client is MIT
and would restore, but it buys nothing this adapter needs — one POST, one JSON body, one response
object — and the work item's instruction is the same from the other end: a Postmark NuGet client
would need B2-03b registration first.

**One consequence reaches the Dockerfile:** the image base must be
`mcr.microsoft.com/dotnet/aspnet:10.0`, **not** `mcr.microsoft.com/dotnet/runtime:10.0`, or the job
fails at startup with a missing framework. `apps-ci.yml`'s `playground-email-image` job runs the
image and asserts it starts, so that is a failing check rather than a comment.

The test project takes only `Microsoft.NET.Test.Sdk`, `xunit`, `xunit.runner.visualstudio` and
`Shouldly`, all of which are recorded `not-in-src` and so are unrestricted outside `src/**`.

## Configuration

Three `PLAY_*` values and one secret. Read once at boot and validated there, so a malformed value
fails the execution rather than the first message it touches — an ACA Job that started, drained the
queue and failed every send would spend each message's delivery ladder on a configuration mistake.

| Variable | Default | What |
|---|---|---|
| `PLAY_EMAILS_QUEUE` | `emails` | the FS-16 §7 queue this job drains. Same key and default the producer uses, because the two have to agree |
| `PLAY_EMAIL_FROM` | `playground@mail.rendlio.com` | the envelope sender. **Must** be on `mail.rendlio.com` — the FAMILY-CONTRACTS family-shared sending domain, whose DKIM and Return-Path are verified — and must be one bare address, not the display-name form |
| `PLAY_EMAIL_POISON_DEQUEUES` | `3` | deliveries a message gets before it is retired unsent. FS-16 §4's number for `conversions`, applied here; a setting because **FS-16 OPEN-5** has not settled between 3 and 5 |
| `POSTMARK_SERVER_TOKEN` | *(required)* | the provider token. **Key Vault reference only** — the secret is `postmark-server-token`, resolved by the job's managed identity. Never a literal in this repo, in CI, or in a revision's configuration values |

The sender is refused at boot if it sits off the verified domain, because a `From` outside it is a
deliverability failure nobody can see from configuration: Postmark refuses the send and the operator
is left reading an error code. The token is refused if it is unset, or if it holds a control
character — nothing in `HttpRequestMessage.Headers.TryAddWithoutValidation` or the socket handler
beneath it looks at a header's *value*, so this is the only place a truncated credential is caught.
Neither refusal echoes the token.

**Four values are deliberately NOT configurable.** The **template** is one: FS-16 §7 names exactly
one for this queue, and FAMILY-CONTRACTS rejects per-product template parameterisation as
gold-plating, so a message naming any other template is refused rather than rendered with the one
there is. The **message stream** is `outbound`, Postmark's default transactional stream: a playground
notification on a broadcast stream would be a deliverability defect nobody could see from
configuration — and would also be the marketing-list behaviour §7 forbids, arrived at by a stream id.
The **result-page URL** is a constant: the public URL space is frozen family-wide
(FAMILY-CONTRACTS, FS-17 §9.1) and FS-16 §7 writes the result-page route out literally. And there is
**no sender-mode switch**: a revision of this job set to a no-op sender would drain the queue, delete
every message and send nothing, with a counter nobody was watching as the only difference. The seam
is a constructor parameter the suite substitutes, not a value an operator can set.

## What happens to a message

| Case | Sent? | Message deleted? | Counter | Execution |
|---|---|---|---|---|
| valid, first time this execution | yes | yes | `sent_total{template}` | ok |
| valid, `jobId` already sent this execution | no | **yes** | `dropped_total{reason=duplicate}` | ok |
| `dequeueCount` > `PLAY_EMAIL_POISON_DEQUEUES` | no | yes | `dropped_total{reason=poison}` | ok |
| not a readable FS-16 §7 notification | no | yes | `dropped_total{reason=malformed}` | ok |
| the send failed | attempted | **no** | `failed_total{transient}` | **exit 1** |
| the delete failed after a send | yes | no | `sent_total{template}` | **exit 1** |
| the queue could not be read | — | — | — | **exit 1** |
| shutdown (SIGTERM) mid-drain | no | no | — | ok |

The exit code is the whole contract with the platform: non-zero means at least one message is still
on the queue for a reason this execution could not resolve, so ACA records the execution as failed
and retries it — safe precisely because the messages are still there. **Shutdown is not a failure:**
the platform is taking the replica away, nothing was deleted, and the next execution continues where
this one stopped.

The delivery-count check runs **before** the body is read, so the retirement log line carries counts
and nothing else — the work item's "count-only logging" is a property of that ordering rather than a
rule about a log statement.

## Decisions worth knowing before you change something

**ONE email per job, and this is where that is enforced.** The producer enqueues *after* the terminal
`status.json` and *before* FS-16 §5 step 9 deletes the conversion's own queue message, so a crash in
that window redelivers the conversion and produces a second, byte-identical notification —
`apps/converter-worker/README.md` says so and says why: "Two messages with the same `jobId` are one
notification." A `HashSet` of job ids already sent in this execution is the enforcement, which is
exactly the scope the work item specifies: "dedupe by jobId within the job run".

**Send, then delete.** Deleting first would make a crash lose the notification silently, and a
submitter who was told an e-mail is coming and never hears is worse off than one who gets two. The
work item says the same: "message deleted after send".

**`marketingOptIn` is honoured structurally, not conditionally.** The flag is not on the FS-16 §7
message at all — the producer does not write it — so this job never learns whether anyone consented,
and there is no collaborator here it could subscribe anyone through. The copy carries nothing a
marketing line could be substituted into. **No list integration in M2**, and the day one is wanted it
is an FS-16 amendment plus a field on the message, not a change here. A producer that started sending
the field is *refused* rather than silently ignored — see E-OPEN-1 for what that costs.

**Strict parsing, and the one thing it is really for.** Unknown properties are refused, a template
other than `playground-report` is refused, a `resultStatus` outside the compat-report schema's six is
refused, and **a missing count is refused rather than read as zero**. That last one is the reason the
wire type's numbers are nullable: a rendered "no warnings" and a producer that renamed
`warningCount` are indistinguishable to the person reading the e-mail, and only one of them is true.

**The address and the job id are held to different rules.** The address is the one piece of user
data here and FS-16 §7 confines it to the queue message and the provider's send log — so it never
reaches a log line, a metric dimension, an exception message, or either rendered body. The job id is
what the submitter is already shown on the result page, so it *is* logged: without it a "no e-mail
arrived" question has no answer. `PrivacyTests` asserts both halves, including the one that says the
job id is present.

**Two of the message's fields leave this process, so the parser is a security surface.** `jobId`
becomes a path segment in a URL a user clicks, and is round-tripped through `Guid` so what
reaches `/playground/r/{jobId}` is 36 characters drawn from `[0-9a-f-]`. `email` becomes an outbound
recipient, and is held to one local part, one `@` and one dotted domain — because Postmark's `To`
takes a **comma-separated recipient list**, so a value that split would deliver one submitter's
report to a stranger. `MailAddress` would have accepted the display-name form; this refuses it.

**No open tracking and no link tracking.** An open record would be a third place the address existed,
and link tracking would rewrite the result-page URL through a tracking domain — putting a redirect
between a recipient and a page that expires within the hour, and changing the link FS-16 §7
specifies.

**The copy lives in one file.** `Templates/PlaygroundReportCopy.cs` holds every word the e-mail says
and the link; `PlaygroundReportTemplate` holds only the layout, for the text part and the HTML part
alike. That split is what makes the still-open OPEN-6 wording decision a one-file change, and it is
what keeps the two parts saying the same thing — they interpolate the same constants rather than two
transcriptions of them. Punctuation is deliberately plain ASCII: a plain-text part is read by
whatever the recipient uses.

**Line endings are `\n`, never `Environment.NewLine`.** The rendered body is asserted byte for byte,
and this suite runs on Windows in the local loop and on Ubuntu in `apps-ci`; a platform-dependent
separator would make one code path produce two different messages and only one leg would notice.

**An HTTP 200 with no `SubmittedAt` is not a failure here, and that is deliberate.** Nothing in
FS-16 §9 measures this send's latency — the metric is a count — so a missing timestamp here is
recorded as absent.
Failing an accepted send would leave the message on the queue and send the recipient a second copy,
which is the one outcome §7's "ONE transactional email" rules out.

**No ops alerter, and that is not an omission.** FS-16 §5 step 4 pairs an alert with exit 5 and the
hard kill; §4 gives the poison path a counter instead, and the converter worker's own README records
that "a third occasion would be adding to the contract rather than implementing it". The counters
below are this job's ops signal.

**A configuration refusal exits, it does not crash.** Measured: letting the settings
`InvalidOperationException` escape ended the container on a **signal** — `docker run` reported 139 —
and an operator reading an ACA Job execution would see a segfault where the truth is a missing
setting. So the refusal is caught, its message goes to standard error (there is no logging pipeline
yet: the host that would carry one is the thing that failed to build), and the process exits 1.

## Metrics

| Metric | Dimensions | Source |
|---|---|---|
| `rendlio_play_emails_sent_total` | `template` | **FS-16 §9, quoted** |
| `rendlio_play_emails_dropped_total` | `reason` = `duplicate` \| `poison` \| `malformed` | this lane's — E-OPEN-4 |
| `rendlio_play_emails_failed_total` | `transient` = `true` \| `false` | this lane's — E-OPEN-4 |

The two additions are here for the reason the converter worker gives for its own (W-OPEN-3): a count
of what succeeded with no count of what did not cannot be read, and an outage would look like an idle
queue. One `dropped` metric with a `reason` rather than three metrics, because all three end the same
way — the message is deleted and no e-mail is sent — and the operator's question is "how many
notifications did not go out", with the reason as the follow-up. Until the FS-16 §9 pipeline is wired
(B2-14) `LoggingMetrics` records them at debug level, because a counter nobody can find afterwards is
indistinguishable from one that was never incremented.

## `[OPEN]` — things FS-16 has not pinned

| # | What | The fallback implemented here |
|---|---|---|
| FS-16 OPEN-6 | **Email links vs the 1 h SAS expiry** — "links in email are likely dead on open. With marketing, decide wording + whether the email offers a 're-run conversion' CTA instead of direct file links". The plan: "dead-link wording — decide with marketing before copy freeze". | Link the result **page** (FS-16 §7's own route), never a SAS file URL, and state the expiry with what to do after it: run the conversion again. A dead link that looks like a download is worse than a live page that explains itself. All of it is in `PlaygroundReportCopy`, so the marketing decision is a text change in one file. |
| E-OPEN-1 | **No `schemaVersion` on the `emails` message**, and this consumer is strict. The producer's W-OPEN-5 gives the reason there is none: FS-16 §7 quotes four fields and adding a fifth to a quoted contract would be inventing it. | Strict wins, because a wrong number in a user-facing e-mail is the failure this service must not have and a renamed field is otherwise invisible. **The cost, stated so it is not discovered during a deploy:** a queue is a rolling-deployment boundary, so the day §7 gains a field this consumer must be deployed BEFORE the producer, or every notification is refused. Resolving W-OPEN-5 removes the coupling. |
| E-OPEN-2 | **The delivery threshold for `emails`.** FS-16 §4 fixes 3 for `conversions` and says nothing about this queue. | The same number, so one runbook covers both queues — as `PLAY_EMAIL_POISON_DEQUEUES`, so FS-16 OPEN-5's answer is a revision setting and not a release. |
| E-OPEN-3 | **No reply address.** FS-16 §7 names none for the playground, and inventing a mailbox would be inventing the contract. | No `Reply-To` header at all. Replies go to `PLAY_EMAIL_FROM`, which is a real address on the verified domain. If a routed alias is wanted it is one field on the request and one setting. |
| E-OPEN-4 | **The metric vocabulary beyond §9's one name.** | The three above. If §9 names a different vocabulary for the other two it is those constants that change and not their call sites. |
| E-OPEN-5 | **Cross-execution duplicates.** The dedupe scope is one job run, which is what the work item specifies; nothing closes the window between a successful send and its queue delete, because a mail provider and a queue are two systems with no shared transaction. | Accepted and written down. The residual is a second copy of a notification, never a wrong one. A durable dedupe store would need a table or blob client — a `PackageReference` this lane cannot make — so it is a decision for the same work item that lands the queue adapter. |
| E-OPEN-6 | **An unrecognised `resultStatus` is refused rather than rendered.** The six values are a closed schema enum today. | Refused, for the reason above: the alternative is an arbitrary string from a queue message rendered into a user's inbox. A seventh status in `schemas/compat-report.v1.schema.json` therefore needs one line here — `EmailJobMessage.ReportStatuses` — and one phrase in `PlaygroundReportCopy`, and the suite has a row that fails if the two sets ever differ in size. |

## Building and testing

```bash
dotnet build apps/apps.sln -warnaserror
dotnet test  apps/playground-email/tests/Rendlio.Playground.Email.Tests --no-build
dotnet format apps/apps.sln --verify-no-changes
```

The suite reaches no network and holds no real token. **The provider is mocked at the transport**
where a row is about the request shape — `Fakes/StubHttpMessageHandler` answers from a script and
keeps what it was asked, so the endpoint, the token header, the content type and every body field are
assertable. Rows about the drain rather than the provider substitute the port instead.
`Messages.ProducerExample` is copied character for character out of the converter worker's README, so
the contract-consumption claim is checked against the producer's own published output rather than
against a fixture this suite invented.

The image:

```bash
# From the repository root — the build context is the root, not this directory.
docker build -f apps/playground-email/Dockerfile -t playground-email .

# It should refuse its missing Key Vault reference, cleanly, on a read-only root filesystem.
docker run --rm --read-only playground-email   # exit 1, one line naming POSTMARK_SERVER_TOKEN
```

`apps-ci.yml`'s `playground-email-image` job does both on every trigger and pushes
`ghcr.io/<owner>/playground-email` only from `main`, with the built-in `GITHUB_TOKEN` and
`packages: write` scoped to that one job. The ACA Job resource itself (`job-email.bicep`) lives in
`Rendlio/ops`; nothing in this repo deploys anything.

## Out of this repository

The ACA Job resource, its KEDA queue scaler, its managed identity and the Key Vault reference are
`Rendlio/ops` Bicep. So is the Postmark **production approval** — sending to arbitrary recipients —
which is submitted and pending (HANDOVER-M2). Until it is granted the account is in Test mode, where
sending to an address the account has not confirmed comes back as a permanent rejection: that is
correct behaviour, it is visible as `failed_total{transient=false}`, and it is a launch pole rather
than a build one.
