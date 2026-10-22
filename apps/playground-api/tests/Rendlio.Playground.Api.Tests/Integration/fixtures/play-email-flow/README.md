# FS-16 §13 fixture `play-email-flow`

## What FS-16 §13 says

> | done + email option (Postmark mocked) | one email enqueued/sent; no send when marketingOptIn absent beyond the single transactional message |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

A convert job submitted with `options: {"email": "..."}`, run to `done`, with the FS-16 §7 `emails`
queue read afterwards.

**Where this row stops, stated rather than implied.** FS-16 §5 step 8 puts ONE message on the §7
queue; `apps/playground-email` drains that queue and calls Postmark. This suite runs the first half
against a real queue and asserts the message; the Postmark request, its template and its idempotency
are that service's own suite (`EmailFlowTests`), which mocks Postmark exactly as §13 asks. Running
both halves in one process would need a third host and would still be two assertions — so the seam is
where the queue is, which is where production puts it.

**And why the port is supplied at all.** `WorkerHost` registers the explaining stub for `IEmailQueue`
in every configuration: the worker's Azure adapter for the §7 queue has not landed. The suite's
`RecordingEmailQueue` is that adapter's shape over the same emulator, so the row states what the
WORKER does — once, only on `done`, only when asked — rather than what a missing adapter does.

Four rows: exactly one message with the job id, the address and the `playground-report` template;
nothing at all for a job that asked for nothing; nothing at all for a job that FAILED (§5 step 8 is
on the done path, and a failure notification is a product decision nobody has taken); and — the
privacy half — that the address reaches the §7 message and NOTHING else, neither the status document
nor the body a caller can fetch with a job id and no credential.

## Where

`../../NotificationRows.cs` — `PlayEmailFlowTests`, carrying
`[Trait("Fixture", "play-email-flow")]` and `[Trait("Suite", "integration")]`.
