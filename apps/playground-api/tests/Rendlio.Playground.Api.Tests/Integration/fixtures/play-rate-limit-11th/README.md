# FS-16 §13 fixture `play-rate-limit-11th`

## What FS-16 §13 says

> | 11th POST in one hour from one IP | 429 + Retry-After; counter table row hashed, no raw IP |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

Eleven real POSTs from one address, against a REAL Azure Table — which is the half no other row in
this lane reaches. `FixedWindowRateLimiterTests` drives the limiter over a substituted transport and
`TableRateLimitCounterStoreTests` drives the store over a substituted socket; a store that never
wrote a row would satisfy both. Here the eleventh POST is refused because a row in a real table says
ten came before it.

The allowance is FS-16 §8.2's own default, pinned in the row so that a revision that retuned it would
not silently change what "the 11th" means.

The second clause is the privacy one. The counter row's `PartitionKey` is
`SHA-256(clientIp + "|" + UTC-date)` in lower-case hex, and the row asserts three things about it:
that it is 64 hex characters (an address that had merely been transformed — reversed, base64'd,
prefixed — would still be an address); that neither key nor any column contains the address or even
its /24; and that the digest is the one the service computes for THIS caller, because a store that
hashed the wrong material would count every caller into one bucket and refuse the whole internet on
the eleventh request.

Ten accepted uploads is what the row costs, and they are real: ten blobs and ten queue messages, all
on this stack's own queue and all torn down with it.

## Where

`../../SurfaceRows.cs` — `PlayRateLimit11ThTests`, carrying
`[Trait("Fixture", "play-rate-limit-11th")]` and `[Trait("Suite", "integration")]`.
