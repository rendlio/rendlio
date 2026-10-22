# FS-16 §13 fixture `play-killswitch-body`

## What FS-16 §13 says

> | POST with `PLAY_ENABLED=false` | 503 `temporarily_disabled` with top-level `killSwitch: true` |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

Driven at BOTH POST routes. FS-16 §3.4 runs the same ladder under a second path, and a kill switch
that covered only `/v1/conversions` would leave the diagnose route converting on a day the operator
had turned the playground off.

`killSwitch` is asserted TOP-LEVEL, beside `error` and not inside it: the island reads it to decide
whether to show the gallery instead of the uploader, and a flag nested in the envelope would make
that a string match on an error code.

The second row is the one that makes the switch operational rather than merely present: FS-16 §8.3
bounds a flip at 30 seconds, which is a statement about ONE running instance answering differently —
not about two revisions booted with two values. So the row flips the setting on a server that is
already serving and posts again.

## Where

`../../UploadRefusalRows.cs` — `PlayKillswitchBodyTests`, carrying
`[Trait("Fixture", "play-killswitch-body")]` and `[Trait("Suite", "integration")]`.
