# FS-16 §13 fixture `play-oversized-11mb`

## What FS-16 §13 says

> | 11 MB upload | 413 `file_too_large`; stream cap also triggers on lying Content-Length |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

An eleven-megabyte body, as the row names it, against the real service over real storage: 413,
`file_too_large`, and an empty queue afterwards — the cap sits above step 10, so a refused body must
never reach the container or the queue.

The row's second clause — "stream cap also triggers on lying Content-Length" — is
`ConversionFixtureTests.Play_oversized_11mb_the_stream_cap_triggers_when_the_header_does_not_say`,
which sends the body chunked so that no `Content-Length` is declared at all. That is the strongest
form of the case a client can actually send, it needs no storage to state, and it is left where it
already is rather than duplicated here. What this row adds instead is the cap itself, pinned as the
number FS-16 §3.1 states, because a retuned constant would move the boundary without any size-based
row noticing.

## Where

`../../UploadRefusalRows.cs` — `PlayOversized11MbTests`, carrying
`[Trait("Fixture", "play-oversized-11mb")]` and `[Trait("Suite", "integration")]`.
