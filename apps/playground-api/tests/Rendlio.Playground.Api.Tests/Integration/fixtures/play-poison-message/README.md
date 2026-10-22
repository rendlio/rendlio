# FS-16 §13 fixture `play-poison-message`

## What FS-16 §13 says

> | Worker crash injection ×4 dequeues | poison handling: `failed/internal_error`, message deleted, metric incremented |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

**The four dequeues are real and the wait is not.** FS-16 §4 sets the visibility timeout at 120 s,
so letting redelivery drive `dequeueCount` to four would cost six minutes for one row. Instead the
row takes the lease itself three times and hands it straight back — an `UpdateMessage` with a zero
visibility timeout, which is exactly what an expiring lease looks like to the service — and then
starts the consumer, which sees dequeue four. The counter the worker reads is the SERVICE's,
incremented by the service on every receive, so nothing here fakes the number the ladder turns on;
the row asserts the count it observes at each step.

**The message is a real one**, produced by a real POST through the real ladder rather than
hand-written: FS-16 §4's poison check happens AFTER parsing, so a message that did not parse would
take the `unusable` path instead and this row would silently be about something else.

Three assertions, one per clause: `failed/internal_error` through the §3.2 route (the poison path
writes a status document, so a caller polling gets an answer rather than a job that is queued
forever); the queue empty afterwards, because a retired message that was not deleted would run the
ladder forever; and the `poison` counter rather than the `internal_error` one — FS-16 §4 defines
poison by the dequeue threshold, and folding it into the failure counter would make the poison rate
unreadable.

Beside it, the row that keeps the threshold honest: a job at dequeue three — the threshold itself,
since §4 says "dequeueCount > 3" — is still converted, and records no poison. Without it the row
above would pass against a worker that poisoned everything.

## Where

`../../WorkerResilienceRows.cs` — `PlayPoisonMessageTests`, carrying
`[Trait("Fixture", "play-poison-message")]` and `[Trait("Suite", "integration")]`.
