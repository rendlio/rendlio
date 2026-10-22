# FS-16 §13 fixture `play-timeout-file`

## What FS-16 §13 says

> | Pathological layout file | exit 4 timeout → `failed/timeout` within 90 s hard kill |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

Driven by the stub hook `PLAY_STUB_SLEEP_MS` against a shortened `--timeout`, which is the shape
CONFORMANCE.md row T9 already defines.

**Two outcomes share exit 4 and the report is what tells them apart.** FS-16 §5 step 4: "4 →
`failed/resource_limit` (or `failed/timeout` when the report says the limit was the timeout)". So
this row and `play-hostile-zipbomb` are the same exit code down two different arms, and running only
one of them would leave the discriminator — `W8109` in the report — untested.

**The 90 seconds is asserted, not waited out.** The row's "within 90 s hard kill" is a statement
about the deployed backstop, not about how long this test takes: the CLI's own `--timeout` is what
fires here, shortened to a second so the arm is exercised in about two. `WorkerSettings.CliTimeout`
has no configuration key by design — the invocation line is frozen — and is a settings property
"only so the suite can build the C1-with-`--timeout 1` shape", so the row re-registers the settings
through the worker host's own service seam rather than exporting a variable that does not exist. The
90 is then checked where it lives, as `WorkerSettings.DefaultHardKill`, together with the FS-16 §4
invariant that keeps it safe: the visibility timeout is strictly above it.

## Swap day

The pathological layout file will come from `spec/fixtures/SEC/`, read-only to this lane, once a CLI
exists that takes minutes over it. Replacing the hook with that file leaves the assertions alone —
except that the shortened `--timeout` stays, because a row that waited out the deployed sixty-second
budget would be a row nobody runs on a pull request.

## Where

`../../HostileRows.cs` — `PlayTimeoutFileTests`, carrying
`[Trait("Fixture", "play-timeout-file")]` and `[Trait("Suite", "integration")]`.
