# FS-16 §13 fixture `play-ttl-cleanup`

## What FS-16 §13 says

> | Blobs aged > 60 min | cleanup job deletes; subsequent GET → 404 |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

**Two services and one assertion.** The retention job deletes and the API answers; each has its own
suite, and neither can state the row alone — a cleaner whose deletion left the status route answering
`done` over a missing document would pass both. So the row converts a job for real, sweeps its blobs
with the real `BlobTtlCleaner` on a clock an hour later, and then asks the running API what it
thinks.

**The sweep is aimed at this row's own blobs and not at the containers.** `BlobTtlCleaner.SweepAsync`
lists a whole container, and the two containers here are shared with every other Azurite-backed class
in the assembly — classes xUnit runs in PARALLEL with this collection. A container-wide sweep on a
clock an hour ahead would delete their fixtures mid-test and turn this row into an intermittent
failure somewhere else. `DeleteIfStillExpiredAsync` is the entry point the cleanup job's own suite
drives for the same reason, and it carries the whole of the concurrency argument: the
`If-Unmodified-Since` condition is on that method, not on the listing. The threshold is computed
through the job's own arithmetic, one-second floor included.

Three rows: the deletion and the 404; that an expired job is byte-for-byte indistinguishable from one
that never existed (§3.2: "expiry looks identical to unknown" — so the two bodies are compared, not
merely both checked for 404); and that a job younger than the TTL is left alone, because the
retention window is a promise in both directions and a cleaner that deleted on sight would satisfy
everything else.

## Where

`../../RetentionRows.cs` — `PlayTtlCleanupTests`, carrying
`[Trait("Fixture", "play-ttl-cleanup")]` and `[Trait("Suite", "integration")]`.
