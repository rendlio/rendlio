# SEC/timeout-1m-rows (generated)

**Exercises:** FS-12 §8 — the wall-clock deadline: cooperative enforcement at the §6 checkpoints
(item 2), the watchdog cancelling the governor's own token at the deadline (item 3), and the
process-level backstop 10 seconds later (item 4).

**Registered under:** `F-SEC-timeout` (FS-12 — "wall-clock timeout with watchdog backstop").

**Expected outcome:** **W8109** at `error` severity, `result.status = "resource-limit"`,
**exit 4**, temp files deleted — no output and no `.rendlio-partial` leftover.

## Intent

A workbook that cannot be converted in two seconds, converted with `--timeout 2`. Nothing about
it is malformed: a dense million-row sheet is a *legitimate* workbook that is simply larger than
the deadline it was given, which is the case the timeout exists for. FS-12 §5's other rows refuse
inputs for what they are; this one refuses a run for how long it took, and the distinction is why
the fixture must not be hostile in any other way.

Two seconds rather than something smaller because the deadline has to be reachable but not
instant: a run that trips the deadline before the first checkpoint would prove the constructor
works, not the cadence.

## Why this fixture is generated

FS-12's Fixtures table marks this row `(generated)`, and the arithmetic says why. A million rows
of ten inline-string cells is a worksheet part of a few hundred **megabytes** uncompressed.
Nothing hides that: the generated package is packed stored, so the file on disk is the size of its
contents. Even deflated it would not belong here — the fixture directory is not where a
several-megabyte workbook belongs, and `tests/Rendlio.Ooxml.Tests/SecFixtureTests.cs` draws that
line explicitly at 200 KB. So the directory holds `README.md` + `gen.json` instead of
`input.xlsx`, per FS-12 §Fixtures and `docs/FEATURE-REGISTRY-TOOLING.md` §6.5 — the generated
fixture kind, which `gen.json` declares by being present.

### `gen.json`

The generator's parameters, and the run options that are part of the fixture's definition rather
than of its bytes:

| Key | Meaning |
|---|---|
| `fixture` | The fixture id, so the file is self-identifying when read on its own. |
| `generator` | The type FS-12 §Fixtures names: `Rendlio.Harness.HostileFileFactory`. |
| `shape` | Which generator: `dense-rows` is a full rectangle of inline-string cells. |
| `parameters` | Arguments for that shape — here `rows`, `columns`, `cellType`. |
| `options` | Conversion options the fixture is exercised with. FS-12's table says `--timeout 2`; `timeoutSeconds` is that flag's value. |
| `expect` | The abort contract: warning code, `result.status`, exit code. |

This is the first `gen.json` in the tree, so the shape above is a proposal and not yet a
convention: recording one for all of FS-12's `(generated)` rows is its own work item, and
whichever shape that lands is the one this file should follow.

## Provenance

There is no committed input to have provenance. `HostileFileFactory.BuildDenseRows` produces the
shape at a committable size — `SEC/cancel` is built from it — but it returns a whole file as a
`byte[]`, which a million rows does not fit in. The million-row generator therefore needs the
streaming content source `HostileFileFactory`'s own remarks reserve for exactly this case, and it
lands with the child that consumes it: until FS-10's convert path exists there is nothing to feed
a generated workbook to, and a generator with no consumer is a generator with no test.

## Assertions

`tests/Rendlio.Ooxml.Tests/SecAbortFixtureTests.cs`:

- `The_timeout_fixture_is_a_generated_one_and_declares_its_parameters` — the shape FS-12's
  Fixtures table assigns this row: `gen.json` present, `input.xlsx` absent, and the parameters
  are the ones this README documents.
- `The_timeout_fixture_declares_the_abort_contract_FS_12_gives_it` — `expect` names W8109, exit 4
  and `resource-limit`, so the declaration cannot drift away from the `SecurityWarnings` table it
  claims to describe.
- `The_timeout_fixture_could_not_have_been_committed` — the declared rectangle, priced per cell
  against `SEC/cancel`, really is orders of magnitude past the commit limit. Without it "too large
  to commit" would be an assertion nobody had checked.

The §8 mechanism itself is asserted against the governor and the protocol rather than against a
workbook, in `tests/Rendlio.Ooxml.Tests/ResourceGovernorTests.cs`,
`tests/Rendlio.Engine.Tests/ConversionWatchdogTests.cs` (item 4's grace, temp-file deletion,
`resource-limit` report and exit 4) and `tests/Rendlio.Engine.Tests/OutputProtocolTests.cs`.

## Expectation once the pipeline lands

The generator arrives with FS-10's convert path, and this fixture becomes end-to-end: build the
workbook at test run, convert with `--timeout 2`, assert W8109, exit 4,
`result.status = "resource-limit"`, and an output directory holding neither the document nor a
`.rendlio-partial`.
