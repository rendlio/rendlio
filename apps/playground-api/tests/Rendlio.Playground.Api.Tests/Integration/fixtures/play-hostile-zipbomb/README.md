# FS-16 §13 fixture `play-hostile-zipbomb`

## What FS-16 §13 says

> | FS-01 zip-bomb fixture | engine exit 4 → `failed/resource_limit`; worker survives; tmpfs cleaned |

Quoted verbatim from the FS-16 §13 table (private to the ops repo). The two columns are
"what it exercises" and "key assertions".

## How this suite drives it

Driven by the stub hook `PLAY_STUB_EXIT=4`, which produces the same exit code the real fixture
eventually will. Everything downstream of the exit code is the shipped code and is asserted in full:

* **exit 4 → `failed/resource_limit`** — the FS-16 §5 step 4 mapping, through the real status document
  and the real §3.2 resolution. Not `failed/timeout`: that is the other arm of the same exit code and
  it is `play-timeout-file`'s.
* **worker survives** — a SECOND job submitted after the first reaches a terminal state too. A
  consumer whose loop had died would leave it on the queue forever, and a row that only looked at the
  first job would not notice.
* **tmpfs cleaned** — the per-job directory is gone from the work root, and so is everything else.
  FS-16 §5 step 9's sweep runs in a `finally`, and a worker that only cleaned up after success would
  fill a 512 MiB tmpfs with exactly the inputs an attacker chooses.

**Why a hook and not the file.** The deployed `CliRunner` builds its child's environment from nothing
and admits no `PLAY_*` variable, so the hook cannot be exported into the process: the row hands the
runner an explicit environment block through the constructor parameter that exists for it. Every
layer above the child — the invocation vector, the exit mapping, the status document, the queue
disposition — stays the shipped code.

## Swap day

The FS-01 zip-bomb fixture lives under `spec/fixtures/SEC/`, which is the engine's tree and read-only
to this lane (apps/README.md rule 1, and the OPEN-B ruling); no CLI in this tree detects a bomb yet,
so today there is no file that would make the engine exit 4 on its own merits. When one exists, the
`StubHooks` line is replaced by that file's bytes as the upload and **no assertion in this row
changes** — which is the point of writing it against the exit code rather than against the hook.

## Where

`../../HostileRows.cs` — `PlayHostileZipbombTests`, carrying
`[Trait("Fixture", "play-hostile-zipbomb")]` and `[Trait("Suite", "integration")]`.
